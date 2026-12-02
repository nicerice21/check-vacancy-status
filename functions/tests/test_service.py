"""service モジュール（純粋ロジック）の単体テスト。"""

from __future__ import annotations

from datetime import datetime, timezone

import pytest

from service import (
    IngestError,
    apply_ingest,
    build_current_state_document,
    is_authorized,
    parse_iso,
    state_changed,
    state_response,
    telemetry_to_csv,
    to_iso,
    validate_ingest_body,
)


def utc(year: int, month: int, day: int, hour: int = 0, minute: int = 0) -> datetime:
    return datetime(year, month, day, hour, minute, tzinfo=timezone.utc)


class FakeStore:
    """Store の呼び出しを記録するフェイク。"""

    def __init__(self, previous: dict | None = None) -> None:
        self.previous = previous
        self.current_state: dict | None = previous
        self.history: list[dict] = []
        self.telemetry: list[dict] = []

    def get_current_state(self, room_id: str) -> dict | None:
        return self.current_state

    def upsert_current_state(self, document: dict) -> None:
        self.current_state = document

    def create_history(self, document: dict) -> None:
        self.history.append(document)

    def create_telemetry(self, document: dict) -> None:
        self.telemetry.append(document)


def valid_body(**overrides) -> dict:
    body = {
        "device_id": "01",
        "room_id": "room-A",
        "state": "vacant",
        "battery_mv": 3050,
        "lqi": 120,
        "sent_at": "2026-12-02T09:00:00Z",
    }
    body.update(overrides)
    return body


# --- 検証 ---------------------------------------------------------------


@pytest.mark.parametrize(
    ("field", "value"),
    [
        ("device_id", ""),
        ("room_id", ""),
        ("state", ""),
        ("battery_mv", None),
    ],
)
def test_validate_ingest_body_rejects_missing(field, value):
    body = valid_body(**{field: value})
    assert validate_ingest_body(body) is not None


def test_validate_ingest_body_rejects_invalid_state():
    assert validate_ingest_body(valid_body(state="locked")) is not None


@pytest.mark.parametrize("value", [True, "3050", None])
def test_validate_ingest_body_rejects_invalid_battery(value):
    assert validate_ingest_body(valid_body(battery_mv=value)) is not None


def test_validate_ingest_body_accepts_valid():
    assert validate_ingest_body(valid_body()) is None


# --- API キー認証 -------------------------------------------------------


def test_is_authorized_requires_expected_key():
    assert is_authorized("", "anything") is False
    assert is_authorized("secret", "") is False
    assert is_authorized("secret", "secret") is True
    assert is_authorized("secret", "wrong") is False


# --- 時刻変換 -----------------------------------------------------------


def test_parse_iso_accepts_z_and_offset():
    assert parse_iso("2026-12-02T09:00:00Z") == utc(2026, 12, 2, 9, 0)
    assert parse_iso("2026-12-02T09:00:00+00:00") == utc(2026, 12, 2, 9, 0)


def test_parse_iso_rejects_invalid():
    assert parse_iso("not-a-date") is None
    assert parse_iso(None) is None


def test_to_iso_uses_z_notation():
    assert to_iso(utc(2026, 12, 2, 9, 0)) == "2026-12-02T09:00:00Z"


# --- 状態変化判定 -------------------------------------------------------


def test_state_changed_when_no_previous():
    assert state_changed(None, "vacant") is True


def test_state_changed_when_different():
    assert state_changed({"state": "occupied"}, "vacant") is True


def test_state_changed_false_when_same():
    assert state_changed({"state": "vacant"}, "vacant") is False


# --- apply_ingest（初回受信） -------------------------------------------


def test_apply_ingest_first_receipt_creates_history_and_state():
    store = FakeStore()
    now = utc(2026, 12, 2, 10, 0)

    apply_ingest(store, valid_body(state="occupied"), now=now)

    assert len(store.history) == 1
    assert store.history[0]["state"] == "occupied"
    assert store.history[0]["changed_at"] == "2026-12-02T09:00:00Z"  # sent_at

    assert store.current_state is not None
    assert store.current_state["id"] == "room-A"
    assert store.current_state["state"] == "occupied"
    assert store.current_state["updated_at"] == "2026-12-02T09:00:00Z"  # 変化時は送信時刻
    assert store.current_state["last_received_at"] == "2026-12-02T10:00:00Z"

    assert len(store.telemetry) == 1
    assert store.telemetry[0]["battery_mv"] == 3050
    assert store.telemetry[0]["received_at"] == "2026-12-02T10:00:00Z"


def test_apply_ingest_same_state_does_not_add_history():
    store = FakeStore(previous={"state": "occupied", "room_id": "room-A"})
    now = utc(2026, 12, 2, 10, 0)

    apply_ingest(store, valid_body(state="occupied", sent_at="2026-12-02T09:30:00Z"), now=now)

    assert store.history == []  # 変化なしは履歴に追記しない
    assert store.current_state is not None
    assert store.current_state["updated_at"] == "2026-12-02T10:00:00Z"  # 変化なしは最終受信時刻


def test_apply_ingest_state_change_appends_history():
    store = FakeStore(previous={"state": "vacant", "room_id": "room-A"})
    now = utc(2026, 12, 2, 10, 0)

    apply_ingest(store, valid_body(state="occupied"), now=now)

    assert [item["state"] for item in store.history] == ["occupied"]
    assert store.current_state["state"] == "occupied"


def test_apply_ingest_uses_server_time_when_sent_at_invalid():
    store = FakeStore()
    now = utc(2026, 12, 2, 10, 0)

    apply_ingest(store, valid_body(state="vacant", sent_at="invalid"), now=now)

    assert store.history[0]["changed_at"] == "2026-12-02T10:00:00Z"


def test_apply_ingest_raises_on_invalid_body():
    with pytest.raises(IngestError) as exc_info:
        apply_ingest(FakeStore(), valid_body(state="locked"), now=utc(2026, 12, 2))
    assert exc_info.value.status_code == 400


# --- ドキュメント生成・レスポンス ---------------------------------------


def test_build_current_state_document_omits_lqi_when_none():
    document = build_current_state_document(
        room_id="room-A",
        device_id="01",
        state="vacant",
        battery_mv=3050,
        lqi=None,
        updated_at=utc(2026, 12, 2),
        last_received_at=utc(2026, 12, 2, 10, 0),
    )
    assert "lqi" not in document


def test_state_response_shape():
    document = {
        "room_id": "room-A",
        "device_id": "01",
        "state": "vacant",
        "battery_mv": 3050,
        "updated_at": "2026-12-02T09:00:00Z",
        "last_received_at": "2026-12-02T09:00:00Z",
        "lqi": 120,
    }
    response = state_response(document)
    assert response == {
        "room_id": "room-A",
        "device_id": "01",
        "state": "vacant",
        "battery_mv": 3050,
        "updated_at": "2026-12-02T09:00:00Z",
        "last_received_at": "2026-12-02T09:00:00Z",
    }


def test_telemetry_to_csv():
    items = [
        {"received_at": "2026-12-02T08:00:00Z", "battery_mv": 3118, "lqi": 201},
        {"received_at": "2026-12-02T09:00:00Z", "battery_mv": 3050},
    ]
    csv_text = telemetry_to_csv(items)
    lines = csv_text.strip().splitlines()
    assert lines[0] == "received_at,battery_mv,lqi"
    assert lines[1] == "2026-12-02T08:00:00Z,3118,201"
    assert lines[2] == "2026-12-02T09:00:00Z,3050,"
