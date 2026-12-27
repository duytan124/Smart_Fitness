from __future__ import annotations

import json

import httpx
from fastapi.testclient import TestClient

from app.main import app
from app.roadmap import RoadmapRequest, build_prompt

client = TestClient(app)


def _sample_payload(**overrides):
    data = {
        "age_years": 26,
        "gender": "Male",
        "bmi": 22.8,
        "tdee_kcal": 2350.0,
        "is_under_18": False,
        "goal": "GainMuscle",
        "activity_level": "Moderate",
        "days_per_week": 3,
        "safe_exercises": [
            {
                "id": "11111111-1111-1111-1111-111111111111",
                "code": "BENCH_PRESS",
                "name": "Đẩy ngực ngang",
                "primary_muscle": "Chest",
                "difficulty": "Beginner",
            }
        ],
        "safe_foods": [
            {
                "id": "22222222-2222-2222-2222-222222222222",
                "code": "CHICKEN_RICE",
                "name": "Cơm ức gà",
                "serving_unit": "suất",
                "calories": 520.0,
                "protein_g": 42.0,
                "carb_g": 55.0,
                "fat_g": 12.0,
                "is_snack_allowed": False,
            }
        ],
        "gemini_api_key": "fake-gemini-key-1234",
        "gemini_model": "gemini-2.5-flash",
    }
    data.update(overrides)
    return data


class _FakeResponse:
    def __init__(self, status_code: int, payload: dict):
        self.status_code = status_code
        self._payload = payload

    def json(self):
        return self._payload


def _install_fake_httpx_client(monkeypatch, handler):
    class _FakeClient:
        def __init__(self, timeout=None):
            self.timeout = timeout

        def __enter__(self):
            return self

        def __exit__(self, exc_type, exc, tb):
            return False

        def post(self, url, json=None, headers=None):
            return handler(url, json, headers, self.timeout)

    monkeypatch.setattr(httpx, "Client", _FakeClient)


def test_roadmap_valid_gemini_json_returns_200(monkeypatch):
    monkeypatch.delenv("INTERNAL_API_KEY", raising=False)
    captured = {}

    gemini_json = {
        "summary": "Lộ trình 3 buổi/tuần tham khảo.",
        "workout_days": [
            {
                "day_index": 1,
                "focus": "Ngực",
                "exercises": [
                    {
                        "exercise_id": "11111111-1111-1111-1111-111111111111",
                        "sets": 4,
                        "reps": "8-12",
                        "rest_seconds": 75,
                        "note": "Kiểm soát nhịp độ",
                    }
                ],
            }
        ],
        "meal_suggestions": [
            {
                "meal_type": "Lunch",
                "food_id": "22222222-2222-2222-2222-222222222222",
                "servings": 1.0,
                "note": "Ăn sau tập",
            }
        ],
    }

    def fake_post(url, body, headers, timeout):
        captured["url"] = url
        captured["timeout"] = timeout
        captured["body"] = body
        captured["headers"] = headers
        return _FakeResponse(
            200,
            {"candidates": [{"content": {"parts": [{"text": json.dumps(gemini_json)}]}}]},
        )

    _install_fake_httpx_client(monkeypatch, fake_post)

    response = client.post("/ai/roadmap", json=_sample_payload())
    assert response.status_code == 200
    assert captured["timeout"] == 15.0
    assert "gemini-2.5-flash:generateContent" in captured["url"]
    assert "?key=" not in captured["url"]
    assert captured["headers"] == {"x-goog-api-key": "fake-gemini-key-1234"}
    data = response.json()
    assert data["summary"] == "Lộ trình 3 buổi/tuần tham khảo."
    assert len(data["workout_days"]) == 1
    assert data["workout_days"][0]["exercises"][0]["exercise_id"] == "11111111-1111-1111-1111-111111111111"
    assert len(data["meal_suggestions"]) == 1


def test_roadmap_propagates_429(monkeypatch):
    monkeypatch.delenv("INTERNAL_API_KEY", raising=False)
    _install_fake_httpx_client(monkeypatch, lambda url, body, headers, timeout: _FakeResponse(429, {"error": "quota"}))

    response = client.post("/ai/roadmap", json=_sample_payload())
    assert response.status_code == 429


def test_roadmap_propagates_503(monkeypatch):
    monkeypatch.delenv("INTERNAL_API_KEY", raising=False)
    _install_fake_httpx_client(monkeypatch, lambda url, body, headers, timeout: _FakeResponse(503, {"error": "overloaded"}))

    response = client.post("/ai/roadmap", json=_sample_payload())
    assert response.status_code == 503


def test_roadmap_missing_gemini_key_returns_503(monkeypatch):
    monkeypatch.delenv("INTERNAL_API_KEY", raising=False)
    response = client.post("/ai/roadmap", json=_sample_payload(gemini_api_key=""))
    assert response.status_code == 503


def test_roadmap_wrong_internal_key_returns_401(monkeypatch):
    monkeypatch.setenv("INTERNAL_API_KEY", "secret-internal-key")

    missing = client.post("/ai/roadmap", json=_sample_payload())
    assert missing.status_code == 401

    wrong = client.post("/ai/roadmap", json=_sample_payload(), headers={"X-Internal-Key": "bad"})
    assert wrong.status_code == 401


def test_roadmap_invalid_gemini_json_returns_502(monkeypatch):
    monkeypatch.delenv("INTERNAL_API_KEY", raising=False)
    _install_fake_httpx_client(
        monkeypatch,
        lambda url, body, headers, timeout: _FakeResponse(
            200,
            {"candidates": [{"content": {"parts": [{"text": "not-json"}]}}]},
        ),
    )

    response = client.post("/ai/roadmap", json=_sample_payload())
    assert response.status_code == 502


def test_roadmap_under_18_omits_tdee_in_prompt_and_forbids_pii():
    req = RoadmapRequest.model_validate(
        _sample_payload(age_years=16, is_under_18=True, tdee_kcal=2100.0)
    )
    prompt = build_prompt(req)
    assert "tdee_kcal" not in prompt
    assert "2100" not in prompt
    assert "DƯỚI 18 TUỔI" in prompt

    response = client.post(
        "/ai/roadmap",
        json=_sample_payload(email="leak@test.local"),
    )
    assert response.status_code == 422
