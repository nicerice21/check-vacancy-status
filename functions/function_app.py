"""Azure Functions のエントリポイント。

詳細設計書 §4.2・§6 の 5 エンドポイントを実装する。
Cosmos DB アクセスは db.CosmosStore、状態変化判定などの純粋ロジックは
service モジュールに委譲する。
"""

from __future__ import annotations

import json
import logging
import os
from datetime import timedelta
from typing import Any

import azure.functions as func
from azure.cosmos import exceptions as cosmos_exceptions

from db import CosmosStore
from service import (
    DEFAULT_HISTORY_LIMIT,
    DEFAULT_TELEMETRY_HOURS,
    MAX_HISTORY_LIMIT,
    MAX_TELEMETRY_HOURS,
    IngestError,
    apply_ingest,
    is_authorized,
    state_response,
    telemetry_to_csv,
    to_iso,
    utc_now,
)

app = func.FunctionApp(http_auth_level=func.AuthLevel.ANONYMOUS)

logger = logging.getLogger(__name__)

_store: CosmosStore | None = None


def get_store() -> CosmosStore:
    global _store
    if _store is None:
        connection_string = os.environ["CosmosDBConnection"]
        database_name = os.environ.get("DB_NAME", "vacancy-db")
        # ローカルの Cosmos DB エミュレーター（自己署名証明書）では false を指定する。
        connection_verify = os.environ.get("COSMOS_CONNECTION_VERIFY", "true").lower() not in {
            "false",
            "0",
            "no",
        }
        _store = CosmosStore(
            connection_string,
            database_name,
            connection_verify=connection_verify,
        )
    return _store


def _json_response(payload: dict[str, Any], status_code: int = 200, headers: dict[str, str] | None = None) -> func.HttpResponse:
    return func.HttpResponse(
        json.dumps(payload, ensure_ascii=False),
        status_code=status_code,
        mimetype="application/json",
        headers=headers,
    )


def _error(message: str, status_code: int) -> func.HttpResponse:
    return _json_response({"error": message}, status_code)


def _required_param(req: func.HttpRequest, name: str) -> str | None:
    value = req.params.get(name)
    if not value:
        return None
    return value


def _parse_int(req: func.HttpRequest, name: str, default: int, minimum: int, maximum: int) -> int:
    raw = req.params.get(name)
    if raw is None or raw == "":
        return default

    try:
        value = int(raw)
    except ValueError:
        return default

    return min(max(value, minimum), maximum)


def _query_telemetry(store: CosmosStore, room_id: str, hours: int) -> list[dict[str, Any]]:
    cutoff = utc_now() - timedelta(hours=hours)
    return store.query_telemetry(room_id, to_iso(cutoff))


@app.route(route="ingest", methods=["POST"])
def ingest(req: func.HttpRequest) -> func.HttpResponse:
    """POST /api/ingest — ゲートウェイからの受信（FR-15〜18）。"""
    if not is_authorized(os.environ.get("GATEWAY_API_KEY", ""), req.headers.get("X-API-Key")):
        return _error("unauthorized", 401)

    try:
        body = req.get_json()
    except ValueError:
        return _error("リクエスト本文が JSON ではありません。", 400)

    if not isinstance(body, dict):
        return _error("リクエスト本文は JSON オブジェクトで指定してください。", 400)

    try:
        apply_ingest(get_store(), body, now=utc_now())
    except IngestError as exc:
        return _error(exc.message, exc.status_code)
    except cosmos_exceptions.CosmosHttpResponseError as exc:
        logger.exception("Cosmos DB への書き込みに失敗しました: %s", exc)
        return _error("内部エラーが発生しました。", 500)

    return _json_response({"status": "ok"})


@app.route(route="state", methods=["GET"])
def get_state(req: func.HttpRequest) -> func.HttpResponse:
    """GET /api/state?room_id=… — 最新状態の取得（FR-19）。"""
    room_id = _required_param(req, "room_id")
    if room_id is None:
        return _error("room_id は必須です。", 400)

    try:
        document = get_store().get_current_state(room_id)
    except cosmos_exceptions.CosmosHttpResponseError as exc:
        logger.exception("Cosmos DB の読み込みに失敗しました: %s", exc)
        return _error("内部エラーが発生しました。", 500)

    if document is None:
        return _error("指定された部屋は見つかりません。", 404)

    return _json_response(state_response(document))


@app.route(route="history", methods=["GET"])
def get_history(req: func.HttpRequest) -> func.HttpResponse:
    """GET /api/history?room_id=…&limit=… — 状態変化履歴の取得（FR-19）。"""
    room_id = _required_param(req, "room_id")
    if room_id is None:
        return _error("room_id は必須です。", 400)

    limit = _parse_int(req, "limit", DEFAULT_HISTORY_LIMIT, 1, MAX_HISTORY_LIMIT)

    try:
        items = get_store().query_history(room_id, limit)
    except cosmos_exceptions.CosmosHttpResponseError as exc:
        logger.exception("Cosmos DB の読み込みに失敗しました: %s", exc)
        return _error("内部エラーが発生しました。", 500)

    return _json_response({"items": items})


@app.route(route="telemetry", methods=["GET"])
def get_telemetry(req: func.HttpRequest) -> func.HttpResponse:
    """GET /api/telemetry?room_id=…&hours=… — テレメトリの取得（FR-19）。"""
    room_id = _required_param(req, "room_id")
    if room_id is None:
        return _error("room_id は必須です。", 400)

    hours = _parse_int(req, "hours", DEFAULT_TELEMETRY_HOURS, 1, MAX_TELEMETRY_HOURS)

    try:
        items = _query_telemetry(get_store(), room_id, hours)
    except cosmos_exceptions.CosmosHttpResponseError as exc:
        logger.exception("Cosmos DB の読み込みに失敗しました: %s", exc)
        return _error("内部エラーが発生しました。", 500)

    return _json_response({"items": items})


@app.route(route="export", methods=["GET"])
def export(req: func.HttpRequest) -> func.HttpResponse:
    """GET /api/export?room_id=…&hours=…&format=csv|json — テレメトリのエクスポート（FR-27）。"""
    room_id = _required_param(req, "room_id")
    if room_id is None:
        return _error("room_id は必須です。", 400)

    export_format = req.params.get("format", "csv")
    if export_format not in {"csv", "json"}:
        return _error("format は csv または json を指定してください。", 400)

    hours = _parse_int(req, "hours", DEFAULT_TELEMETRY_HOURS, 1, MAX_TELEMETRY_HOURS)

    try:
        items = _query_telemetry(get_store(), room_id, hours)
    except cosmos_exceptions.CosmosHttpResponseError as exc:
        logger.exception("Cosmos DB の読み込みに失敗しました: %s", exc)
        return _error("内部エラーが発生しました。", 500)

    if export_format == "csv":
        body = telemetry_to_csv(items)
        mimetype = "text/csv"
        extension = "csv"
    else:
        body = json.dumps({"items": items}, ensure_ascii=False)
        mimetype = "application/json"
        extension = "json"

    filename = f"telemetry-{room_id}.{extension}"
    return func.HttpResponse(
        body,
        status_code=200,
        mimetype=mimetype,
        headers={"Content-Disposition": f'attachment; filename="{filename}"'},
    )
