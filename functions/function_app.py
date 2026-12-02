"""Azure Functions のエントリポイント（雛形）。

詳細設計書 §6 の 5 関数（ingest / state / history / telemetry / export）の
ルートだけを定義したスケルトン。Cosmos DB への読み書きは未実装で、
各エンドポイントは 501 Not Implemented を返す。

実装時は以下の構成に分割することを想定している。

    functions/
      function_app.py   # ルーティング（本ファイル）
      db.py             # Cosmos DB クライアントとリポジトリ
      models.py         # リクエスト/レスポンスのスキーマ
"""

from __future__ import annotations

import json
import os
import secrets
from typing import Any

import azure.functions as func

app = func.FunctionApp(http_auth_level=func.AuthLevel.ANONYMOUS)

_REQUIRED_INGEST_FIELDS = ("device_id", "room_id", "state", "battery_mv")
_VALID_STATES = {"vacant", "occupied"}


def _json_response(payload: dict[str, Any], status_code: int = 200) -> func.HttpResponse:
    return func.HttpResponse(
        json.dumps(payload, ensure_ascii=False),
        status_code=status_code,
        mimetype="application/json",
    )


def _error(message: str, status_code: int) -> func.HttpResponse:
    return _json_response({"error": message}, status_code)


def _not_implemented(feature: str) -> func.HttpResponse:
    # TODO: Cosmos DB 実装に置き換える。
    return _json_response(
        {"error": "not_implemented", "detail": f"{feature} は未実装です。"},
        status_code=501,
    )


def _is_authorized(req: func.HttpRequest) -> bool:
    """ingest の X-API-Key を検証する（NFR-04）。"""
    expected = os.environ.get("GATEWAY_API_KEY", "")
    provided = req.headers.get("X-API-Key", "")
    return bool(expected) and secrets.compare_digest(provided, expected)


def _validate_ingest_body(body: dict[str, Any]) -> str | None:
    """必須項目と state の値を検証し、問題があればメッセージを返す。"""
    missing = [name for name in _REQUIRED_INGEST_FIELDS if body.get(name) in (None, "")]
    if missing:
        return f"必須フィールドがありません: {', '.join(missing)}"

    if body["state"] not in _VALID_STATES:
        return "state は vacant または occupied を指定してください。"

    if not isinstance(body["battery_mv"], (int, float)):
        return "battery_mv は数値で指定してください。"

    return None


@app.route(route="ingest", methods=["POST"])
def ingest(req: func.HttpRequest) -> func.HttpResponse:
    """POST /api/ingest — ゲートウェイからの受信（FR-15〜18）。"""
    if not _is_authorized(req):
        return _error("unauthorized", 401)

    try:
        body = req.get_json()
    except ValueError:
        return _error("リクエスト本文が JSON ではありません。", 400)

    if not isinstance(body, dict):
        return _error("リクエスト本文は JSON オブジェクトで指定してください。", 400)

    validation_error = _validate_ingest_body(body)
    if validation_error:
        return _error(validation_error, 400)

    # TODO: current_state の比較 → state_history 追記 → current_state upsert → telemetry 追記
    return _not_implemented("ingest")


@app.route(route="state", methods=["GET"])
def get_state(req: func.HttpRequest) -> func.HttpResponse:
    """GET /api/state?room_id=… — 最新状態の取得（FR-19）。"""
    if not req.params.get("room_id"):
        return _error("room_id は必須です。", 400)

    # TODO: current_state を 1 件取得して返す（存在しない場合は 404）。
    return _not_implemented("state")


@app.route(route="history", methods=["GET"])
def get_history(req: func.HttpRequest) -> func.HttpResponse:
    """GET /api/history?room_id=…&limit=… — 状態変化履歴の取得（FR-19）。"""
    if not req.params.get("room_id"):
        return _error("room_id は必須です。", 400)

    # TODO: state_history を changed_at 降順で取得して返す。
    return _not_implemented("history")


@app.route(route="telemetry", methods=["GET"])
def get_telemetry(req: func.HttpRequest) -> func.HttpResponse:
    """GET /api/telemetry?room_id=…&hours=… — テレメトリの取得（FR-19）。"""
    if not req.params.get("room_id"):
        return _error("room_id は必須です。", 400)

    # TODO: telemetry を received_at 昇順で取得して返す。
    return _not_implemented("telemetry")


@app.route(route="export", methods=["GET"])
def export(req: func.HttpRequest) -> func.HttpResponse:
    """GET /api/export?room_id=…&format=csv|json — エクスポート（FR-27）。"""
    if not req.params.get("room_id"):
        return _error("room_id は必須です。", 400)

    export_format = req.params.get("format", "csv")
    if export_format not in {"csv", "json"}:
        return _error("format は csv または json を指定してください。", 400)

    # TODO: history / telemetry を取得し、Content-Disposition: attachment で返す。
    return _not_implemented("export")
