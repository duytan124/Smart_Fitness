from __future__ import annotations

import json
import re
from typing import Any

from pydantic import BaseModel, ConfigDict, Field, ValidationError

DEFAULT_GEMINI_MODEL = "gemini-2.5-flash"
GEMINI_TIMEOUT_SECONDS = 15.0
_MODEL_NAME_RE = re.compile(r"^[A-Za-z0-9._-]{1,64}$")
_CODE_FENCE_RE = re.compile(r"^\s*```(?:json)?\s*(.*?)\s*```\s*$", re.DOTALL | re.IGNORECASE)
_ALLOWED_MEAL_TYPES = {"Breakfast", "Lunch", "Dinner", "Snack"}


class RoadmapUpstreamError(Exception):
    """Lỗi khi gọi dịch vụ Gemini để Backend thực hiện cơ chế Key Pool failover / fallback."""

    def __init__(self, status_code: int, code: str, message: str) -> None:
        super().__init__(message)
        self.status_code = status_code
        self.code = code
        self.message = message


class SafeExercise(BaseModel):
    model_config = ConfigDict(extra="forbid")

    id: str
    code: str = ""
    name: str
    primary_muscle: str
    difficulty: str = "Beginner"


class SafeFood(BaseModel):
    model_config = ConfigDict(extra="forbid")

    id: str
    code: str = ""
    name: str
    serving_unit: str
    calories: float = 0.0
    protein_g: float = 0.0
    carb_g: float = 0.0
    fat_g: float = 0.0
    is_snack_allowed: bool = False


class RoadmapRequest(BaseModel):
    """Yêu cầu sinh lộ trình AI — TUYỆT ĐỐI KHÔNG chứa PII (extra='forbid')."""

    model_config = ConfigDict(extra="forbid")

    age_years: int | None = Field(default=None, ge=1, le=120)
    gender: str | None = Field(default=None, max_length=16)
    bmi: float | None = Field(default=None, ge=5.0, le=100.0)
    tdee_kcal: float | None = Field(default=None, ge=500.0, le=10000.0)
    is_under_18: bool = False
    goal: str = Field(default="Maintain", max_length=32)
    activity_level: str = Field(default="Sedentary", max_length=32)
    days_per_week: int = Field(default=3, ge=3, le=5)
    safe_exercises: list[SafeExercise] = Field(default_factory=list)
    safe_foods: list[SafeFood] = Field(default_factory=list)
    gemini_api_key: str | None = None
    gemini_model: str = DEFAULT_GEMINI_MODEL


class RoadmapExerciseItem(BaseModel):
    exercise_id: str
    sets: int = Field(default=3, ge=1, le=20)
    reps: str = Field(default="10-12", max_length=32)
    rest_seconds: int = Field(default=60, ge=0, le=600)
    note: str | None = Field(default=None, max_length=300)


class RoadmapWorkoutDay(BaseModel):
    day_index: int = Field(ge=1, le=7)
    focus: str = Field(default="Toàn thân", max_length=120)
    exercises: list[RoadmapExerciseItem] = Field(default_factory=list)


class RoadmapMealSuggestion(BaseModel):
    meal_type: str
    food_id: str
    servings: float = Field(default=1.0, gt=0.0, le=20.0)
    note: str | None = Field(default=None, max_length=300)


class RoadmapResponse(BaseModel):
    summary: str = Field(default="", max_length=1200)
    workout_days: list[RoadmapWorkoutDay] = Field(default_factory=list)
    meal_suggestions: list[RoadmapMealSuggestion] = Field(default_factory=list)


def _strip_markdown_fences(raw_text: str) -> str:
    match = _CODE_FENCE_RE.match(raw_text or "")
    if match:
        return match.group(1).strip()
    return (raw_text or "").strip()


def build_prompt(req: RoadmapRequest) -> str:
    """Xây dựng prompt chỉ dùng dữ liệu số ẩn danh và danh mục an toàn (0% PII)."""
    profile_info: dict[str, Any] = {
        "age_years": req.age_years,
        "gender": req.gender,
        "bmi": req.bmi,
        "is_under_18": req.is_under_18,
        "goal": req.goal,
        "activity_level": req.activity_level,
        "days_per_week": req.days_per_week,
    }
    if req.is_under_18:
        youth_rule = (
            "RÀNG BUỘC AN TOÀN (BR-06): Người tập DƯỚI 18 TUỔI. "
            "TUYỆT ĐỐI KHÔNG nêu bất kỳ con số Calo, kcal, hay gram Protein/Carb/Fat mục tiêu nào trong summary hoặc note."
        )
    else:
        profile_info["tdee_kcal"] = req.tdee_kcal
        youth_rule = (
            "Có thể đề cập định hướng năng lượng phù hợp với TDEE tham khảo nhưng luôn nhấn mạnh tính tham khảo."
        )

    exercises_payload = [
        {
            "id": ex.id,
            "name": ex.name,
            "primary_muscle": ex.primary_muscle,
            "difficulty": ex.difficulty,
        }
        for ex in req.safe_exercises
    ]
    foods_payload = [
        {
            "id": f.id,
            "name": f.name,
            "serving_unit": f.serving_unit,
            "is_snack_allowed": f.is_snack_allowed,
        }
        if req.is_under_18
        else {
            "id": f.id,
            "name": f.name,
            "serving_unit": f.serving_unit,
            "calories": f.calories,
            "protein_g": f.protein_g,
            "carb_g": f.carb_g,
            "fat_g": f.fat_g,
            "is_snack_allowed": f.is_snack_allowed,
        }
        for f in req.safe_foods
    ]

    return (
        "Bạn là trợ lý lập kế hoạch tập luyện và dinh dưỡng tham khảo bằng tiếng Việt cho Smart Fitness.\n"
        f"Chỉ tạo lộ trình đúng {req.days_per_week} ngày/tuần.\n"
        "CHỈ được phép sử dụng các exercise_id có trong SAFE_EXERCISES và food_id có trong SAFE_FOODS. "
        "Tuyệt đối không tự bịa thêm ID mới. Với meal_type='Snack', chỉ chọn món có is_snack_allowed=true.\n"
        f"{youth_rule}\n"
        "Trả về DUY NHẤT JSON hợp lệ (không kèm markdown hay giải thích ngoài JSON) theo đúng cấu trúc:\n"
        "{\n"
        '  "summary": "Tóm tắt ngắn bằng tiếng Việt",\n'
        '  "workout_days": [\n'
        "    {\n"
        '      "day_index": 1,\n'
        '      "focus": "Nhóm cơ chính",\n'
        '      "exercises": [\n'
        '        { "exercise_id": "...", "sets": 3, "reps": "10-12", "rest_seconds": 60, "note": "..." }\n'
        "      ]\n"
        "    }\n"
        "  ],\n"
        '  "meal_suggestions": [\n'
        '    { "meal_type": "Breakfast|Lunch|Dinner|Snack", "food_id": "...", "servings": 1.0, "note": "..." }\n'
        "  ]\n"
        "}\n\n"
        f"PROFILE_ANONYMIZED: {json.dumps(profile_info, ensure_ascii=False)}\n"
        f"SAFE_EXERCISES: {json.dumps(exercises_payload, ensure_ascii=False)}\n"
        f"SAFE_FOODS: {json.dumps(foods_payload, ensure_ascii=False)}"
    )


def _extract_candidate_text(response_json: dict[str, Any]) -> str:
    candidates = response_json.get("candidates")
    if not isinstance(candidates, list) or not candidates:
        raise ValueError("Thiếu danh sách candidates từ Gemini.")
    content = candidates[0].get("content") or {}
    parts = content.get("parts")
    if not isinstance(parts, list) or not parts:
        raise ValueError("Thiếu nội dung parts từ Gemini.")
    text = parts[0].get("text")
    if not isinstance(text, str) or not text.strip():
        raise ValueError("Nội dung văn bản từ Gemini bị rỗng.")
    return text


def generate_roadmap_with_gemini(req: RoadmapRequest) -> dict[str, Any]:
    api_key = (req.gemini_api_key or "").strip()
    if not api_key:
        raise RoadmapUpstreamError(
            503,
            "GEMINI_KEY_MISSING",
            "Chưa cấu hình khóa API Gemini.",
        )

    model = (req.gemini_model or DEFAULT_GEMINI_MODEL).strip() or DEFAULT_GEMINI_MODEL
    if not _MODEL_NAME_RE.fullmatch(model):
        raise RoadmapUpstreamError(
            400,
            "INVALID_GEMINI_MODEL",
            "Tên mô hình Gemini không hợp lệ.",
        )

    import httpx

    prompt = build_prompt(req)
    url = f"https://generativelanguage.googleapis.com/v1beta/models/{model}:generateContent"
    headers = {"x-goog-api-key": api_key}
    body = {
        "contents": [
            {
                "role": "user",
                "parts": [{"text": prompt}],
            }
        ],
        "generationConfig": {
            "responseMimeType": "application/json",
            "temperature": 0.4,
        },
    }

    try:
        with httpx.Client(timeout=GEMINI_TIMEOUT_SECONDS) as client:
            response = client.post(url, json=body, headers=headers)
    except Exception as exc:
        if isinstance(exc, (httpx.TimeoutException, httpx.RequestError)):
            raise RoadmapUpstreamError(
                503,
                "GEMINI_UNAVAILABLE",
                "Không thể kết nối hoặc quá thời gian phản hồi từ dịch vụ Gemini.",
            ) from None
        raise RoadmapUpstreamError(
            502,
            "GEMINI_UPSTREAM_ERROR",
            "Đã xảy ra lỗi khi gọi dịch vụ Gemini.",
        ) from None

    if response.status_code == 429:
        raise RoadmapUpstreamError(
            429,
            "GEMINI_RATE_LIMITED",
            "Khóa API Gemini đã chạm giới hạn lưu lượng (429).",
        )

    if response.status_code == 503:
        raise RoadmapUpstreamError(
            503,
            "GEMINI_UNAVAILABLE",
            "Dịch vụ Gemini tạm thời không khả dụng (503).",
        )

    if response.status_code != 200:
        raise RoadmapUpstreamError(
            502,
            "GEMINI_UPSTREAM_ERROR",
            f"Dịch vụ Gemini trả về mã lỗi HTTP {response.status_code}.",
        )

    try:
        upstream_json = response.json()
        raw_text = _extract_candidate_text(upstream_json)
        cleaned_text = _strip_markdown_fences(raw_text)
        parsed = json.loads(cleaned_text)
        validated = RoadmapResponse.model_validate(parsed)
    except (ValueError, KeyError, IndexError, TypeError, ValidationError):
        raise RoadmapUpstreamError(
            502,
            "GEMINI_INVALID_JSON",
            "Phản hồi từ dịch vụ Gemini không đúng định dạng JSON yêu cầu.",
        ) from None

    sanitized_meals = [
        meal
        for meal in validated.meal_suggestions
        if meal.meal_type in _ALLOWED_MEAL_TYPES
    ]
    return {
        "summary": validated.summary.strip(),
        "workout_days": [day.model_dump() for day in validated.workout_days],
        "meal_suggestions": [meal.model_dump() for meal in sanitized_meals],
    }
