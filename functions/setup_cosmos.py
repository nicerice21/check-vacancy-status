"""Cosmos DB のデータベースと 3 コンテナを作成するセットアップスクリプト。

ローカルでは Cosmos DB エミュレーター、Azure では対象の Cosmos DB アカウントの
接続文字列を `CosmosDBConnection` 環境変数（または第 1 引数）で指定する。

    python setup_cosmos.py "<connection-string>"

コンテナの TTL（保持期間）は詳細設計書 §3.1 に合わせ、state_history と
telemetry に 30 日を設定する（current_state は TTL なし）。
"""

from __future__ import annotations

import os
import sys

from azure.cosmos import CosmosClient, PartitionKey

CONTAINERS: list[tuple[str, int | None]] = [
    ("current_state", None),
    ("state_history", 2_592_000),
    ("telemetry", 2_592_000),
]


def main() -> int:
    connection_string = os.environ.get("CosmosDBConnection") or (sys.argv[1] if len(sys.argv) > 1 else "")
    if not connection_string:
        print("接続文字列を指定してください。", file=sys.stderr)
        print("usage: python setup_cosmos.py \"<connection-string>\"", file=sys.stderr)
        return 1

    database_name = os.environ.get("DB_NAME", "vacancy-db")

    client = CosmosClient.from_connection_string(connection_string)
    database = client.create_database_if_not_exists(database_name)

    for name, ttl in CONTAINERS:
        kwargs = {}
        if ttl is not None:
            kwargs["default_ttl"] = ttl

        database.create_container_if_not_exists(
            id=name,
            partition_key=PartitionKey(path="/room_id"),
            **kwargs,
        )
        print(f"container '{name}' is ready (ttl={ttl}).")

    return 0


if __name__ == "__main__":
    raise SystemExit(main())
