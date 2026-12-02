"""Cosmos DB（エミュレーターまたは実環境）との疎通と一連の動作を確認するスクリプト。

状態変化判定・current_state 更新・履歴/テレメトリ記録・各クエリを、実際の
Cosmos DB に対して往復で検証する。実行には CosmosDBConnection 環境変数
（または第 1 引数）が必要。

    python scripts/smoke_cosmos.py "<connection-string>"

エミュレーターの自己署名証明書は connection_verify=False で許容する。
"""

from __future__ import annotations

import os
import sys
import uuid
from datetime import datetime, timedelta, timezone

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))

from azure.cosmos import CosmosClient  # noqa: E402

from db import CosmosStore, create_database_and_containers  # noqa: E402
from service import apply_ingest, to_iso  # noqa: E402

DATABASE_NAME = "vacancy-db"


def main() -> int:
    connection_string = os.environ.get("CosmosDBConnection") or (sys.argv[1] if len(sys.argv) > 1 else "")
    if not connection_string:
        print("接続文字列を指定してください。", file=sys.stderr)
        return 1

    room_id = f"smoke-{uuid.uuid4().hex[:8]}"
    now = datetime.now(timezone.utc)
    connection_verify = os.environ.get("COSMOS_CONNECTION_VERIFY", "true").lower() not in {
        "false",
        "0",
        "no",
    }

    # 自己署名証明書（エミュレーター）を使う場合は COSMOS_CONNECTION_VERIFY=false を指定する。
    client = CosmosClient.from_connection_string(
        connection_string,
        connection_verify=connection_verify,
    )
    create_database_and_containers(client, DATABASE_NAME)

    store = CosmosStore(connection_string, DATABASE_NAME, connection_verify=connection_verify)

    print(f"room_id: {room_id}")

    def body(state: str, battery_mv: int, sent_at: datetime) -> dict:
        return {
            "device_id": "01",
            "room_id": room_id,
            "state": state,
            "battery_mv": battery_mv,
            "lqi": 120,
            "sent_at": to_iso(sent_at),
        }

    # 1) 初回: vacant
    apply_ingest(store, body("vacant", 3050, now - timedelta(minutes=10)), now=now - timedelta(minutes=10))
    # 2) 変化: occupied
    apply_ingest(store, body("occupied", 2980, now - timedelta(minutes=5)), now=now - timedelta(minutes=5))
    # 3) 変化なし: occupied（ハートビート）
    apply_ingest(store, body("occupied", 2970, now), now=now)

    current = store.get_current_state(room_id)
    assert current is not None, "current_state が見つからない"
    assert current["state"] == "occupied", f"current_state.state={current['state']}"
    assert current["id"] == room_id
    print(f"  current_state: state={current['state']}, battery_mv={current['battery_mv']}")

    history = store.query_history(room_id, 10)
    assert [item["state"] for item in history] == ["occupied", "vacant"], f"history={history}"
    print(f"  history: {[item['state'] for item in history]}（新しい順）")

    telemetry = store.query_telemetry(room_id, to_iso(now - timedelta(hours=1)))
    assert len(telemetry) == 3, f"telemetry count={len(telemetry)}"
    assert [item["battery_mv"] for item in telemetry] == [3050, 2980, 2970], f"telemetry={telemetry}"
    print(f"  telemetry: {[item['battery_mv'] for item in telemetry]}（古い順）")

    cutoff_recent = to_iso(now - timedelta(minutes=2))
    recent = store.query_telemetry(room_id, cutoff_recent)
    assert len(recent) == 1, f"hours 絞り込みが効いていない: {recent}"
    print(f"  telemetry(直近2分): {[item['battery_mv'] for item in recent]}")

    print("\nOK: Cosmos DB との疎通および一連の動作を確認しました。")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
