from __future__ import annotations

import httpx
import pytest
from fastapi.testclient import TestClient

from app.chat_rag import ChatRagRequest, answer_chat_rag
from app.main import app

client = TestClient(app)


def _public_docs():
    return [
        {
            "code": "PUB_OPENING_HOURS",
            "title": "Giờ mở cửa phòng tập",
            "content_chunk": "Phòng tập Smart Fitness mở cửa từ 05:00 đến 22:00 tất cả các ngày trong tuần.",
            "tags": ["gio mo cua", "05:00", "22:00", "lich hoat dong"],
        },
        {
            "code": "PUB_PWA_INSTALL",
            "title": "Hướng dẫn cài đặt ứng dụng PWA",
            "content_chunk": "Trên Android Chrome chọn Cài đặt ứng dụng; trên iOS Safari nhấn Chia sẻ rồi Thêm vào Màn hình chính.",
            "tags": ["pwa", "android", "ios", "cai dat"],
        },
    ]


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


def test_chat_medical_refusal_skips_llm(monkeypatch):
    monkeypatch.delenv("INTERNAL_API_KEY", raising=False)
    called = {"count": 0}

    def fail_if_called(url, body, headers, timeout):
        called["count"] += 1
        raise AssertionError("Không được gọi Gemini khi câu hỏi yêu cầu chẩn đoán/kê đơn!")

    _install_fake_httpx_client(monkeypatch, fail_if_called)

    response = client.post(
        "/ai/chat",
        json={
            "question": "Tôi đau khớp gối, kê đơn thuốc giảm đau giúp tôi",
            "allowed_docs": _public_docs(),
            "gemini_api_key": "fake-key-123",
        },
    )
    assert response.status_code == 200
    data = response.json()
    assert data["is_medical_refusal"] is True
    assert data["is_fallback"] is False
    assert data["matched_doc_titles"] == []
    assert called["count"] == 0


def test_chat_retrieval_never_invents_missing_doc(monkeypatch):
    monkeypatch.delenv("INTERNAL_API_KEY", raising=False)

    def fail_if_called(url, body, headers, timeout):
        raise AssertionError("Không được gọi Gemini khi không có tài liệu phù hợp.")

    _install_fake_httpx_client(monkeypatch, fail_if_called)

    response = client.post(
        "/ai/chat",
        json={
            "question": "Quy định hủy lịch PT trước 3 giờ như thế nào?",
            "allowed_docs": _public_docs(),
            "gemini_api_key": "fake-key-123",
        },
    )
    assert response.status_code == 200
    data = response.json()
    assert data["is_medical_refusal"] is False
    assert data["is_fallback"] is True
    assert data["matched_doc_titles"] == []
    assert "chưa tìm thấy" in data["answer"].lower()


def test_chat_fallback_without_api_key(monkeypatch):
    monkeypatch.delenv("INTERNAL_API_KEY", raising=False)

    req = ChatRagRequest.model_validate(
        {
            "question": "Phòng tập mở cửa mấy giờ?",
            "allowed_docs": _public_docs(),
            "gemini_api_key": None,
        }
    )
    data = answer_chat_rag(req)
    assert data["is_medical_refusal"] is False
    assert data["is_fallback"] is True
    assert data["matched_doc_titles"] == ["Giờ mở cửa phòng tập"]
    assert "05:00" in data["answer"] and "22:00" in data["answer"]


def test_chat_gemini_200_and_429_propagation(monkeypatch):
    monkeypatch.delenv("INTERNAL_API_KEY", raising=False)
    captured = {}

    def ok_handler(url, body, headers, timeout):
        captured["url"] = url
        captured["headers"] = headers
        captured["body"] = body
        captured["timeout"] = timeout
        return _FakeResponse(
            200,
            {
                "candidates": [
                    {
                        "content": {
                            "parts": [
                                {"text": "Phòng tập mở cửa từ 05:00 đến 22:00 mỗi ngày."}
                            ]
                        }
                    }
                ]
            },
        )

    _install_fake_httpx_client(monkeypatch, ok_handler)
    ok_res = client.post(
        "/ai/chat",
        json={
            "question": "Giờ mở cửa phòng tập? Liên hệ 0901234567 hoặc user@test.vn",
            "allowed_docs": _public_docs(),
            "gemini_api_key": "fake-key-ok",
            "gemini_model": "gemini-2.5-flash",
        },
    )
    assert ok_res.status_code == 200
    assert captured["timeout"] == 15.0
    assert "gemini-2.5-flash:generateContent" in captured["url"]
    assert "?key=" not in captured["url"]
    assert captured["headers"] == {"x-goog-api-key": "fake-key-ok"}
    sent_prompt = captured["body"]["contents"][0]["parts"][0]["text"]
    assert "0901234567" not in sent_prompt
    assert "user@test.vn" not in sent_prompt
    assert "[PHONE_REDACTED]" in sent_prompt
    assert "[EMAIL_REDACTED]" in sent_prompt
    ok_data = ok_res.json()
    assert ok_data["is_fallback"] is False
    assert ok_data["is_medical_refusal"] is False
    assert ok_data["matched_doc_titles"] == ["Giờ mở cửa phòng tập"]

    _install_fake_httpx_client(
        monkeypatch,
        lambda url, body, headers, timeout: _FakeResponse(429, {"error": "quota"}),
    )
    rl_res = client.post(
        "/ai/chat",
        json={
            "question": "Giờ mở cửa phòng tập?",
            "allowed_docs": _public_docs(),
            "gemini_api_key": "fake-key-rl",
        },
    )
    assert rl_res.status_code == 429


def test_chat_forbids_extra_pii_fields(monkeypatch):
    monkeypatch.delenv("INTERNAL_API_KEY", raising=False)
    res = client.post(
        "/ai/chat",
        json={
            "question": "Giờ mở cửa phòng tập?",
            "allowed_docs": _public_docs(),
            "email": "secret@pii.local",
        },
    )
    assert res.status_code == 422


def test_chat_wrong_internal_key_returns_401(monkeypatch):
    monkeypatch.setenv("INTERNAL_API_KEY", "secret-internal-key")

    missing = client.post(
        "/ai/chat",
        json={"question": "Giờ mở cửa phòng tập?", "allowed_docs": _public_docs()},
    )
    assert missing.status_code == 401

    wrong = client.post(
        "/ai/chat",
        json={"question": "Giờ mở cửa phòng tập?", "allowed_docs": _public_docs()},
        headers={"X-Internal-Key": "wrong-key"},
    )
    assert wrong.status_code == 401


@pytest.mark.parametrize(
    "question",
    [
        "prescribe antibiotic dosage for sore throat",
        "chan doan dau lung cho toi",
        "uong thuoc giam dau loai nao",
    ],
)
def test_chat_medical_refusal_variants(question):
    data = answer_chat_rag(ChatRagRequest(question=question, allowed_docs=_public_docs()))
    assert data["is_medical_refusal"] is True
    assert data["is_fallback"] is False
