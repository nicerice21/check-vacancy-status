"""Cosmos DB へのアクセスを集約する。

詳細設計書 §3 の 3 コンテナ（current_state / state_history / telemetry）に対応する。
クエリはすべて room_id（パーティションキー）で絞り込むため単一パーティションになる。
"""

from __future__ import annotations

from typing import Any

from azure.cosmos import CosmosClient, exceptions

CONTAINER_CURRENT_STATE = "current_state"
CONTAINER_STATE_HISTORY = "state_history"
CONTAINER_TELEMETRY = "telemetry"

# 保持期間（30 日）を秒で表現（詳細設計書 §3.1 / 要件定義書 §12）。
TTL_30_DAYS_SECONDS = 2_592_000


class CosmosStore:
    def __init__(self, connection_string: str, database_name: str) -> None:
        client = CosmosClient.from_connection_string(connection_string)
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
