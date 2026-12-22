from __future__ import annotations

import base64
import io

from docx import Document
from fastapi.testclient import TestClient

from app.extract import match_exercise, normalize_vn
from app.main import app

client = TestClient(app)


def _build_sample_docx_bytes() -> bytes:
    doc = Document()
    doc.add_heading("Ngày 1 - Chân", level=1)
    table = doc.add_table(rows=3, cols=4)
    rows_data = [
        ("Bài tập", "Hiệp", "Số lần", "Nghỉ"),
        ("Squat tạ đòn", "4", "8-10", "90s"),
        ("Đẩy ngực tạ đơn", "3", "12", "60s"),
    ]
    for r_idx, row in enumerate(rows_data):
        for c_idx, value in enumerate(row):
            table.cell(r_idx, c_idx).text = value

    buf = io.BytesIO()
    doc.save(buf)
    return buf.getvalue()


SAMPLE_CATALOG = [
    {"id": "11111111-1111-1111-1111-111111111111", "name": "Squat tạ đòn", "code": "BARBELL_SQUAT"},
    {"id": "22222222-2222-2222-2222-222222222222", "name": "Đẩy ngực tạ đơn", "code": "DUMBBELL_BENCH_PRESS"},
]


def test_normalize_vn_and_match_exercise():
    assert normalize_vn("  Đẩy  ngực   TẠ   ĐƠN ") == "day nguc ta don"
    matched_id, matched_name, score = match_exercise("Squat ta don", SAMPLE_CATALOG)
    assert matched_id == "11111111-1111-1111-1111-111111111111"
    assert matched_name == "Squat tạ đòn"
    assert score >= 0.9

    unmatched_id, unmatched_name, unmatched_score = match_exercise("Bơi bướm 200m", SAMPLE_CATALOG)
    assert unmatched_id is None
    assert unmatched_name is None
    assert unmatched_score < 0.55


def test_extract_docx_table_and_heading_success(monkeypatch):
    monkeypatch.delenv("INTERNAL_API_KEY", raising=False)
    docx_bytes = _build_sample_docx_bytes()
    response = client.post(
        "/extract",
        json={
            "filename": "giao-an-tuan-1.docx",
            "content_base64": base64.b64encode(docx_bytes).decode("ascii"),
            "catalog": SAMPLE_CATALOG,
        },
    )
    assert response.status_code == 200
    body = response.json()
    assert body["filename"] == "giao-an-tuan-1.docx"
    assert body["total_items"] == 2

    first, second = body["items"]
    assert first["day_index"] == 1
    assert first["order_index"] == 1
    assert first["raw_name"] == "Squat tạ đòn"
    assert first["sets"] == 4
    assert first["reps"] == "8-10"
    assert first["rest_seconds"] == 90
    assert first["matched_exercise_id"] == "11111111-1111-1111-1111-111111111111"
    assert first["confidence"] >= 0.9

    assert second["day_index"] == 1
    assert second["order_index"] == 2
    assert second["raw_name"] == "Đẩy ngực tạ đơn"
    assert second["sets"] == 3
    assert second["reps"] == "12"
    assert second["rest_seconds"] == 60
    assert second["matched_exercise_id"] == "22222222-2222-2222-2222-222222222222"
    assert second["confidence"] >= 0.9


def test_extract_rejects_txt_extension(monkeypatch):
    monkeypatch.delenv("INTERNAL_API_KEY", raising=False)
    response = client.post(
        "/extract",
        json={
            "filename": "plan.txt",
            "content_base64": base64.b64encode(b"Squat 4x10").decode("ascii"),
            "catalog": SAMPLE_CATALOG,
        },
    )
    assert response.status_code == 400


def test_extract_rejects_invalid_base64_and_corrupt_docx(monkeypatch):
    monkeypatch.delenv("INTERNAL_API_KEY", raising=False)
    bad_b64 = client.post(
        "/extract",
        json={
            "filename": "plan.docx",
            "content_base64": "%%%not-valid-base64%%%",
            "catalog": SAMPLE_CATALOG,
        },
    )
    assert bad_b64.status_code == 400

    corrupt = client.post(
        "/extract",
        json={
            "filename": "corrupt.docx",
            "content_base64": base64.b64encode(b"not a real docx zip archive").decode("ascii"),
            "catalog": SAMPLE_CATALOG,
        },
    )
    assert corrupt.status_code == 400


def test_extract_requires_matching_internal_key(monkeypatch):
    monkeypatch.setenv("INTERNAL_API_KEY", "test-secret")
    docx_bytes = _build_sample_docx_bytes()
    payload = {
        "filename": "plan.docx",
        "content_base64": base64.b64encode(docx_bytes).decode("ascii"),
        "catalog": SAMPLE_CATALOG,
    }

    missing_key = client.post("/extract", json=payload)
    assert missing_key.status_code == 401

    wrong_key = client.post("/extract", json=payload, headers={"X-Internal-Key": "wrong"})
    assert wrong_key.status_code == 401

    ok_resp = client.post("/extract", json=payload, headers={"X-Internal-Key": "test-secret"})
    assert ok_resp.status_code == 200
    assert ok_resp.json()["total_items"] == 2
