"""Cosmos DB へのアクセスを集約する。

詳細設計書 §3 の 3 コンテナ（current_state / state_history / telemetry）に対応する。
クエリはすべて room_id（パーティションキー）で絞り込むため単一パーティションになる。
"""

from __future__ import annotations

import time
from typing import Any

from azure.cosmos import CosmosClient, PartitionKey, exceptions

CONTAINER_CURRENT_STATE = "current_state"
CONTAINER_STATE_HISTORY = "state_history"
CONTAINER_TELEMETRY = "telemetry"

# 保持期間（30 日）を秒で表現（詳細設計書 §3.1 / 要件定義書 §12）。
TTL_30_DAYS_SECONDS = 2_592_000

# (コンテナ名, TTL)。current_state は死活判定のため TTL なし。
CONTAINERS: list[tuple[str, int | None]] = [
    (CONTAINER_CURRENT_STATE, None),
    (CONTAINER_STATE_HISTORY, TTL_30_DAYS_SECONDS),
    (CONTAINER_TELEMETRY, TTL_30_DAYS_SECONDS),
]


def create_database_and_containers(client: CosmosClient, database_name: str) -> None:
    """データベースと 3 コンテナを冪等に作成する（詳細設計書 §3.1）。

    Cosmos DB エミュレーターは起動直後などに ServiceUnavailable（503）を
    返すことがあるため、少し待ってリトライする。
    """
    database = client.create_database_if_not_exists(database_name)
    for name, ttl in CONTAINERS:
        kwargs = {"default_ttl": ttl} if ttl is not None else {}
        for _ in range(5):
            try:
                database.create_container_if_not_exists(
                    id=name,
                    partition_key=PartitionKey(path="/room_id"),
                    **kwargs,
                )
                break
            except exceptions.CosmosHttpResponseError:
                time.sleep(2)
        else:
            raise RuntimeError(f"container '{name}' を作成できませんでした。")


class CosmosStore:
    def __init__(
        self,
        connection_string: str,
        database_name: str,
        *,
        connection_verify: bool = True,
    ) -> None:
        client = CosmosClient.from_connection_string(
            connection_string,
            connection_verify=connection_verify,
        )
        database = client.get_database_client(database_name)
        self._current_state = database.get_container_client(CONTAINER_CURRENT_STATE)
        self._state_history = database.get_container_client(CONTAINER_STATE_HISTORY)
        self._telemetry = database.get_container_client(CONTAINER_TELEMETRY)

    def get_current_state(self, room_id: str) -> dict[str, Any] | None:
        try:
            return self._current_state.read_item(item=room_id, partition_key=room_id)
        except exceptions.CosmosResourceNotFoundError:
            return None

    def upsert_current_state(self, document: dict[str, Any]) -> None:
        self._current_state.upsert_item(document)

    def create_history(self, document: dict[str, Any]) -> None:
        self._state_history.create_item(document)

    def create_telemetry(self, document: dict[str, Any]) -> None:
        self._telemetry.create_item(document)

    def query_history(self, room_id: str, limit: int) -> list[dict[str, Any]]:
        return list(
            self._state_history.query_items(
                query=(
                    "SELECT c.state, c.changed_at FROM c "
                    "WHERE c.room_id = @room_id "
                    "ORDER BY c.changed_at DESC"
                ),
                parameters=[{"name": "@room_id", "value": room_id}],
                max_item_count=limit,
            )
        )

    def query_telemetry(self, room_id: str, cutoff_iso: str) -> list[dict[str, Any]]:
        return list(
            self._telemetry.query_items(
                query=(
                    "SELECT c.battery_mv, c.lqi, c.received_at FROM c "
                    "WHERE c.room_id = @room_id AND c.received_at >= @cutoff "
                    "ORDER BY c.received_at ASC"
                ),
                parameters=[
                    {"name": "@room_id", "value": room_id},
                    {"name": "@cutoff", "value": cutoff_iso},
                ],
            )
        )
