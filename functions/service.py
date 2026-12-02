"""入力検証・状態変化判定・ドキュメント生成・CSV 整形など、副作用のない純粋ロジック。

Azure Functions（function_app.py）と Cosmos DB（db.py）から呼び出され、
Cosmos に依存しないため単体テストが可能。
"""

from __future__ import annotations

import csv
import io
import secrets
import uuid
from datetime import datetime, timedelta, timezone
from typing import Any, Protocol

REQUIRED_INGEST_FIELDS = ("device_id", "room_id", "state", "battery_mv")
VALID_STATES = ("vacant", "occupied")

DEFAULT_HISTORY_LIMIT = 50
DEFAULT_TELEMETRY_HOURS = 24

MAX_HISTORY_LIMIT = 200
MAX_TELEMETRY_HOURS = 24 * 30  # 保持期間（30 日）に合わせる


class IngestError(Exception):
    """ingest の入力・認証エラー。HTTP ステータスを保持する。"""

    def __init__(self, message: str, status_code: int) -> None:
        super().__init__(message)
        self.message = message
        self.status_code = status_code


class Store(Protocol):
    """function_app から見たデータストアのインターフェース。テストでは差し替える。"""

    def get_current_state(self, room_id: str) -> dict[str, Any] | None: ...

    def upsert_current_state(self, document: dict[str, Any]) -> None: ...

    def create_history(self, document: dict[str, Any]) -> None: ...

    def create_telemetry(self, document: dict[str, Any]) -> None: ...


def utc_now() -> datetime:
    return datetime.now(timezone.utc)


def to_iso(value: datetime) -> str:
    """Cosmos DB の文字列比較が安定するよう、UTC の ISO 8601（Z 表記）へ変換する。"""
    return value.astimezone(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")


def parse_iso(value: Any) -> datetime | None:
    """ISO 8601 文字列を UTC の aware datetime へ変換する。不正なら None。"""
    if not isinstance(value, str) or not value:
        return None

    try:
        parsed = datetime.fromisoformat(value.replace("Z", "+00:00"))
    except ValueError:
        return None

    if parsed.tzinfo is None:
        parsed = parsed.replace(tzinfo=timezone.utc)

    return parsed.astimezone(timezone.utc)


def is_authorized(expected_key: str, provided: str | None) -> bool:
    """ingest の X-API-Key を定数時間比較で検証する（NFR-04）。"""
    return bool(expected_key) and secrets.compare_digest(provided or "", expected_key)


def validate_ingest_body(body: dict[str, Any]) -> str | None:
    """必須項目と値の型を検証し、問題があればメッセージを返す（問題なければ None）。"""
    missing = [name for name in REQUIRED_INGEST_FIELDS if body.get(name) in (None, "")]
    if missing:
        return f"必須フィールドがありません: {', '.join(missing)}"

    if body["state"] not in VALID_STATES:
        return "state は vacant または occupied を指定してください。"

    battery_mv = body["battery_mv"]
    if isinstance(battery_mv, bool) or not isinstance(battery_mv, (int, float)):
        return "battery_mv は数値で指定してください。"

    return None


def state_changed(previous: dict[str, Any] | None, new_state: str) -> bool:
    """既存の current_state と比較して状態が変化したかを判定する（詳細設計書 §1.1）。"""
    return previous is None or previous.get("state") != new_state


def build_history_item(room_id: str, state: str, changed_at: datetime) -> dict[str, Any]:
    return {
        "id": str(uuid.uuid4()),
        "room_id": room_id,
        "state": state,
        "changed_at": to_iso(changed_at),
    }


def build_telemetry_item(
    room_id: str,
    device_id: str,
    battery_mv: int | float,
    lqi: int | None,
    received_at: datetime,
) -> dict[str, Any]:
    item: dict[str, Any] = {
        "id": str(uuid.uuid4()),
        "room_id": room_id,
        "device_id": device_id,
        "battery_mv": battery_mv,
        "received_at": to_iso(received_at),
    }
    if lqi is not None:
        item["lqi"] = lqi
    return item


def build_current_state_document(
    room_id: str,
    device_id: str,
    state: str,
    battery_mv: int | float,
    lqi: int | None,
    updated_at: datetime,
    last_received_at: datetime,
) -> dict[str, Any]:
    document: dict[str, Any] = {
        "id": room_id,
        "room_id": room_id,
        "device_id": device_id,
        "state": state,
        "battery_mv": battery_mv,
        "updated_at": to_iso(updated_at),
        "last_received_at": to_iso(last_received_at),
    }
    if lqi is not None:
        document["lqi"] = lqi
    return document


def apply_ingest(store: Store, body: dict[str, Any], *, now: datetime) -> None:
    """ingest の一連の処理（詳細設計書 §6.3）。

    状態が変化した場合のみ state_history へ追記し、current_state と telemetry は
    常に更新する。
    """
    error = validate_ingest_body(body)
    if error:
        raise IngestError(error, 400)

    room_id = body["room_id"]
    device_id = body["device_id"]
    state = body["state"]
    battery_mv = body["battery_mv"]
    lqi = body.get("lqi")
    sent_at = parse_iso(body.get("sent_at")) or now

    previous = store.get_current_state(room_id)
    changed = state_changed(previous, state)

    # updated_at: 変化時は送信時刻、変化なしでも最終受信時刻で更新（詳細設計書 §6.3）。
    updated_at = sent_at if changed else now

    if changed:
        store.create_history(build_history_item(room_id, state, sent_at))

    store.upsert_current_state(
        build_current_state_document(
            room_id=room_id,
            device_id=device_id,
            state=state,
            battery_mv=battery_mv,
            lqi=lqi,
            updated_at=updated_at,
            last_received_at=now,
        )
    )

    store.create_telemetry(
        build_telemetry_item(
            room_id=room_id,
            device_id=device_id,
            battery_mv=battery_mv,
            lqi=lqi,
            received_at=now,
        )
    )


def state_response(document: dict[str, Any]) -> dict[str, Any]:
    """current_state から GET /api/state のレスポンスを作る（詳細設計書 §4.2.4）。"""
    return {
        "room_id": document.get("room_id"),
        "device_id": document.get("device_id"),
        "state": document.get("state"),
        "battery_mv": document.get("battery_mv"),
        "updated_at": document.get("updated_at"),
        "last_received_at": document.get("last_received_at"),
    }


def telemetry_to_csv(items: list[dict[str, Any]]) -> str:
    buffer = io.StringIO()
    writer = csv.DictWriter(
        buffer,
        fieldnames=["received_at", "battery_mv", "lqi"],
        extrasaction="ignore",
    )
    writer.writeheader()
    for item in items:
        writer.writerow(
            {
                "received_at": item.get("received_at", ""),
                "battery_mv": item.get("battery_mv", ""),
                "lqi": item.get("lqi", ""),
            }
        )
    return buffer.getvalue()
