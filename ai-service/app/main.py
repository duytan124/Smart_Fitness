from __future__ import annotations

import base64
import binascii
import hmac
import os
from pathlib import Path

from dotenv import load_dotenv
from fastapi import FastAPI, Header

load_dotenv()
from fastapi.responses import JSONResponse
from pydantic import BaseModel, Field

from app.chat_rag import (
    ChatRagRequest,
    ChatRagResponse,
    ChatUpstreamError,
    answer_chat_rag,
)
from app.extract import (
    ALLOWED_EXTENSIONS,
    MAX_FILE_BYTES,
    extract_workout_items_from_bytes,
)
from app.roadmap import (
    RoadmapRequest,
    RoadmapResponse,
    RoadmapUpstreamError,
    generate_roadmap_with_gemini,
)

MAX_BASE64_LENGTH = ((MAX_FILE_BYTES + 2) // 3) * 4 + 1024

app = FastAPI(title="Smart Fitness AI Service", version="1.0.0")


class CatalogExercise(BaseModel):
    id: str
    name: str
    code: str = ""


class ExtractRequest(BaseModel):
    filename: str
    content_base64: str
    catalog: list[CatalogExercise] = Field(default_factory=list)


class ExtractedWorkoutItem(BaseModel):
    day_index: int
    order_index: int
    raw_name: str
    sets: int
    reps: str
    rest_seconds: int
    note: str | None = None
    matched_exercise_id: str | None = None
    matched_exercise_name: str | None = None
    confidence: float


class ExtractResponse(BaseModel):
    filename: str
    total_items: int
    items: list[ExtractedWorkoutItem]


def _verify_internal_key(x_internal_key: str | None) -> JSONResponse | None:
    expected = os.getenv("INTERNAL_API_KEY", "").strip()
    is_prod = os.getenv("APP_ENV", "").strip().lower() == "production"
    if not expected or expected == "CHANGE_ME":
        if is_prod:
            return JSONResponse(
                status_code=503,
                content={
                    "code": "INTERNAL_KEY_NOT_CONFIGURED",
                    "message": "Dịch vụ AI chưa cấu hình khóa xác thực nội bộ.",
                },
            )
        return None
    if not x_internal_key or not hmac.compare_digest(x_internal_key, expected):
        return JSONResponse(
            status_code=401,
            content={
                "code": "INVALID_INTERNAL_KEY",
                "message": "Khóa xác thực nội bộ không hợp lệ.",
            },
        )
    return None


@app.get("/health")
def health_check():
    return {"status": "ok", "service": "ai-service"}


@app.post("/extract", response_model=ExtractResponse)
def extract_workout_plan(
    payload: ExtractRequest,
    x_internal_key: str | None = Header(default=None, alias="X-Internal-Key"),
):
    auth_error = _verify_internal_key(x_internal_key)
    if auth_error is not None:
        return auth_error

    safe_name = Path((payload.filename or "").strip()).name
    ext = Path(safe_name).suffix.lower()
    if ext not in ALLOWED_EXTENSIONS:
        return JSONResponse(
            status_code=400,
            content={
                "code": "INVALID_EXTRACT_FILE",
                "message": "Chỉ hỗ trợ tệp giáo án định dạng .docx hoặc .pdf.",
            },
        )

    compact_b64 = "".join(payload.content_base64.split())
    if not compact_b64:
        return JSONResponse(
            status_code=400,
            content={
                "code": "INVALID_EXTRACT_FILE",
                "message": "Tệp giáo án bị rỗng. Vui lòng chọn tệp hợp lệ.",
            },
        )

    if len(compact_b64) > MAX_BASE64_LENGTH:
        return JSONResponse(
            status_code=400,
            content={
                "code": "INVALID_EXTRACT_FILE",
                "message": "Dung lượng tệp vượt quá giới hạn tối đa 10 MB.",
            },
        )

    try:
        raw_bytes = base64.b64decode(compact_b64, validate=True)
    except (binascii.Error, ValueError):
        return JSONResponse(
            status_code=400,
            content={
                "code": "INVALID_EXTRACT_FILE",
                "message": "Không thể đọc nội dung tệp. Vui lòng kiểm tra định dạng .docx hoặc .pdf.",
            },
        )

    try:
        catalog_dicts = [item.model_dump() for item in payload.catalog]
        result = extract_workout_items_from_bytes(raw_bytes, safe_name, catalog_dicts)
    except ValueError as exc:
        return JSONResponse(
            status_code=400,
            content={
                "code": "INVALID_EXTRACT_FILE",
                "message": str(exc),
            },
        )

    return result


@app.post("/ai/roadmap", response_model=RoadmapResponse)
def generate_ai_roadmap(
    payload: RoadmapRequest,
    x_internal_key: str | None = Header(default=None, alias="X-Internal-Key"),
):
    auth_error = _verify_internal_key(x_internal_key)
    if auth_error is not None:
        return auth_error

    try:
        return generate_roadmap_with_gemini(payload)
    except RoadmapUpstreamError as exc:
        return JSONResponse(
            status_code=exc.status_code,
            content={
                "code": exc.code,
                "message": exc.message,
            },
        )


@app.post("/ai/chat", response_model=ChatRagResponse)
def chat_rag(
    payload: ChatRagRequest,
    x_internal_key: str | None = Header(default=None, alias="X-Internal-Key"),
):
    auth_error = _verify_internal_key(x_internal_key)
    if auth_error is not None:
        return auth_error

    try:
        return answer_chat_rag(payload)
    except ChatUpstreamError as exc:
        return JSONResponse(
            status_code=exc.status_code,
            content={
                "code": exc.code,
                "message": exc.message,
            },
        )
