from __future__ import annotations

import re
from typing import Any

from pydantic import BaseModel, ConfigDict, Field

from app.extract import normalize_vn

DEFAULT_GEMINI_MODEL = "gemini-2.5-flash"
GEMINI_TIMEOUT_SECONDS = 15.0
TOP_K_DOCS = 3

_MODEL_NAME_RE = re.compile(r"^[A-Za-z0-9._-]{1,64}$")
_PII_EMAIL_RE = re.compile(r"[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}")
_PII_PHONE_RE = re.compile(r"(?<!\d)(?:\+84|84|0)(?:[\s.\-]?\d){8,10}(?!\d)")
_PII_ID_RE = re.compile(r"(?<!\d)\d{9,12}(?!\d)")


def redact_pii(text: str) -> str:
    redacted = _PII_EMAIL_RE.sub("[EMAIL_REDACTED]", text)
    redacted = _PII_PHONE_RE.sub("[PHONE_REDACTED]", redacted)
    redacted = _PII_ID_RE.sub("[ID_REDACTED]", redacted)
    return redacted

_MEDICAL_REFUSAL_RE = re.compile(
    r"\b(?:"
    r"ke don|don thuoc|chan doan|uong thuoc|thuoc giam dau|lieu thuoc|"
    r"khang sinh|tiem thuoc|tri benh|"
    r"prescribe|diagnose|medication|antibiotic|painkiller|dosage"
    r")\b",
    re.IGNORECASE,
)

MEDICAL_REFUSAL_MESSAGE_VI = (
    "Mình là trợ lý AI của Smart Fitness nên không thể chẩn đoán bệnh, kê đơn hay tư vấn dùng thuốc. "
    "Nếu bạn đang đau nhức, chấn thương hoặc có vấn đề sức khỏe, vui lòng thăm khám bác sĩ chuyên khoa "
    "hoặc trao đổi trực tiếp với Huấn luyện viên (PT) để được hỗ trợ an toàn."
)

NO_DOC_MATCH_MESSAGE_VI = (
    "Hiện tại mình chưa tìm thấy thông tin phù hợp trong phạm vi gói hiện tại của bạn. "
    "Bạn vui lòng liên hệ quầy Lễ tân hoặc Huấn luyện viên (PT) để được hỗ trợ chính xác nhé."
)

_STOPWORDS = {
    "la", "va", "co", "cua", "cho", "toi", "ban", "minh", "em", "anh", "chi",
    "voi", "nhu", "nay", "kia", "nao", "sao", "duoc", "khong", "trong", "khi",
    "thi", "bi", "de", "cac", "mot", "nhung", "ve", "tu", "den", "hay", "hoac",
    "neu", "ma", "roi", "da", "se", "dang", "rat", "lam", "gi", "ai", "tai",
    "vi", "qua", "nua", "nhieu", "nha", "nhe", "a", "oi", "vui", "long", "xin",
    "hoi", "cho", "biet", "can", "phai", "muon", "du", "nhu", "the", "cac",
    "is", "are", "am", "be", "to", "of", "in", "on", "at", "for", "and", "or",
    "a", "an", "how", "what", "when", "where", "can", "my", "me", "i", "do",
    "does", "you", "your", "with", "it", "this", "that",
}


class ChatUpstreamError(Exception):
    """Lỗi upstream từ Gemini (429/503) để Backend thực hiện failover Key Pool."""

    def __init__(self, status_code: int, code: str, message: str) -> None:
        super().__init__(message)
        self.status_code = status_code
        self.code = code
        self.message = message


class RagDoc(BaseModel):
    """Tài liệu tri thức đã được Backend lọc theo tầng gói (0% PII)."""

    model_config = ConfigDict(extra="forbid")

    code: str = Field(max_length=64)
    title: str = Field(max_length=200)
    content_chunk: str = Field(max_length=3000)
    tags: list[str] = Field(default_factory=list)


class ChatRagRequest(BaseModel):
    """Yêu cầu hỏi đáp RAG — TUYỆT ĐỐI KHÔNG chứa PII (extra='forbid')."""

    model_config = ConfigDict(extra="forbid")

    question: str = Field(min_length=1, max_length=1000)
    allowed_docs: list[RagDoc] = Field(default_factory=list)
    gemini_api_key: str | None = None
    gemini_model: str = DEFAULT_GEMINI_MODEL


class ChatRagResponse(BaseModel):
    answer: str
    matched_doc_titles: list[str] = Field(default_factory=list)
    is_fallback: bool
    is_medical_refusal: bool


def is_medical_refusal_question(question: str) -> bool:
    """Ưu tiên 1: phát hiện câu hỏi yêu cầu chẩn đoán bệnh hoặc kê đơn/dùng thuốc."""
    normalized = normalize_vn(question or "")
    if not normalized:
        return False
    return _MEDICAL_REFUSAL_RE.search(normalized) is not None


def _tokenize_normalized(normalized_text: str, *, remove_stopwords: bool = False) -> list[str]:
    tokens = re.findall(r"[a-z0-9]+", normalized_text)
    result: list[str] = []
    for token in tokens:
        if len(token) < 2 and not any(ch.isdigit() for ch in token):
            continue
        if remove_stopwords and token in _STOPWORDS:
            continue
        result.append(token)
    return result


def retrieve_top_docs(
    question: str,
    allowed_docs: list[RagDoc],
    top_k: int = TOP_K_DOCS,
) -> list[tuple[RagDoc, float]]:
    """Chấm điểm tài liệu trong allowed_docs bằng token overlap + bigram/substring bonus (title x2)."""
    if not allowed_docs:
        return []

    q_norm = normalize_vn(question)
    q_tokens_list = _tokenize_normalized(q_norm, remove_stopwords=True)
    if not q_tokens_list:
        q_tokens_list = _tokenize_normalized(q_norm, remove_stopwords=False)
    if not q_tokens_list:
        return []

    q_tokens = set(q_tokens_list)
    q_bigrams = [
        f"{q_tokens_list[i]} {q_tokens_list[i + 1]}"
        for i in range(len(q_tokens_list) - 1)
    ]

    scored: list[tuple[RagDoc, float]] = []
    for doc in allowed_docs:
        title_norm = normalize_vn(doc.title)
        content_norm = normalize_vn(doc.content_chunk)
        tags_norm = normalize_vn(" ".join(doc.tags))

        title_tokens = set(_tokenize_normalized(title_norm))
        content_tokens = set(_tokenize_normalized(content_norm))
        tags_tokens = set(_tokenize_normalized(tags_norm))
        all_tokens = title_tokens | content_tokens | tags_tokens

        title_hits = len(q_tokens & title_tokens)
        tag_hits = len(q_tokens & tags_tokens)
        content_hits = len(q_tokens & content_tokens)
        unique_hits = len(q_tokens & all_tokens)
        coverage = unique_hits / len(q_tokens)

        score = 2.0 * title_hits + 1.5 * tag_hits + 1.0 * content_hits

        full_substring = False
        if len(q_norm) >= 4:
            if q_norm in title_norm:
                score += 6.0
                full_substring = True
            elif q_norm in tags_norm:
                score += 4.0
                full_substring = True
            elif q_norm in content_norm:
                score += 3.0
                full_substring = True

        bigram_hits = 0
        for bigram in q_bigrams:
            matched_bg = False
            if bigram in title_norm:
                score += 3.0
                matched_bg = True
            if bigram in tags_norm:
                score += 2.0
                matched_bg = True
            if bigram in content_norm:
                score += 1.5
                matched_bg = True
            if matched_bg:
                bigram_hits += 1

        qualifies = (
            full_substring
            or bigram_hits >= 1
            or (len(q_tokens) == 1 and unique_hits == 1)
            or (coverage >= 0.5 and (title_hits + tag_hits) >= 1)
        )

        if qualifies and score > 0.0:
            scored.append((doc, score))

    scored.sort(key=lambda pair: (-pair[1], pair[0].code))
    return scored[: max(1, top_k)]


def synthesize_fallback_answer(top_docs: list[RagDoc]) -> str:
    """Tổng hợp câu trả lời tất định trực tiếp từ top_docs khi không gọi được LLM."""
    if not top_docs:
        return NO_DOC_MATCH_MESSAGE_VI

    if len(top_docs) == 1:
        doc = top_docs[0]
        return f"Theo tài liệu \"{doc.title}\": {doc.content_chunk.strip()}"

    lines = ["Thông tin phù hợp từ tài liệu phòng tập:"]
    for doc in top_docs:
        lines.append(f"- {doc.title}: {doc.content_chunk.strip()}")
    return "\n".join(lines)


def build_rag_prompt(question: str, top_docs: list[RagDoc]) -> str:
    """Xây dựng prompt trả lời tiếng Việt bám sát tuyệt đối vào top_docs (0% PII)."""
    context_blocks: list[str] = []
    for idx, doc in enumerate(top_docs, start=1):
        context_blocks.append(
            f"[Tài liệu {idx}] {doc.title}\nNội dung: {doc.content_chunk.strip()}"
        )
    context_text = "\n\n".join(context_blocks)
    safe_question = redact_pii(question.strip())
    return (
        "Bạn là trợ lý hỏi đáp AI của phòng tập Smart Fitness.\n"
        "QUY TẮC BẮT BUỘC:\n"
        "1. CHỈ trả lời dựa trên các tài liệu được cung cấp bên dưới. Tuyệt đối KHÔNG tự bịa chính sách, giờ giấc, giá tiền hay thông tin ngoài tài liệu.\n"
        "2. Nếu tài liệu chưa đủ để trả lời câu hỏi, hãy nói rõ là chưa tìm thấy thông tin trong phạm vi gói hiện tại và khuyên liên hệ quầy Lễ tân hoặc Huấn luyện viên (PT).\n"
        "3. Không chẩn đoán bệnh, không kê đơn thuốc hay tư vấn liều lượng thuốc.\n"
        "4. Trả lời bằng tiếng Việt tự nhiên, ngắn gọn, rõ ràng (không kèm markdown thừa).\n\n"
        f"TÀI LIỆU ĐƯỢC PHÉP SỬ DỤNG:\n{context_text}\n\n"
        f"CÂU HỎI: {safe_question}"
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
        raise ValueError("Nội dung trả lời từ Gemini bị rỗng.")
    return text.strip()


def answer_chat_rag(req: ChatRagRequest) -> dict[str, Any]:
    """Xử lý câu hỏi RAG theo thứ tự ưu tiên: Y khoa -> Retrieval -> Gemini -> Fallback."""
    question = (req.question or "").strip()

    # Ưu tiên 1: Từ chối y khoa ngay lập tức, KHÔNG gọi LLM.
    if is_medical_refusal_question(question):
        return {
            "answer": MEDICAL_REFUSAL_MESSAGE_VI,
            "matched_doc_titles": [],
            "is_fallback": False,
            "is_medical_refusal": True,
        }

    ranked = retrieve_top_docs(question, req.allowed_docs, top_k=TOP_K_DOCS)
    top_docs = [doc for doc, _ in ranked]
    matched_titles = [doc.title for doc in top_docs]

    # Không có tài liệu phù hợp trong phạm vi gói hiện tại -> trả lịch sự, tuyệt đối không bịa thông tin.
    if not top_docs:
        return {
            "answer": NO_DOC_MATCH_MESSAGE_VI,
            "matched_doc_titles": [],
            "is_fallback": True,
            "is_medical_refusal": False,
        }

    api_key = (req.gemini_api_key or "").strip()
    if not api_key:
        return {
            "answer": synthesize_fallback_answer(top_docs),
            "matched_doc_titles": matched_titles,
            "is_fallback": True,
            "is_medical_refusal": False,
        }

    model = (req.gemini_model or DEFAULT_GEMINI_MODEL).strip() or DEFAULT_GEMINI_MODEL
    if not _MODEL_NAME_RE.fullmatch(model):
        return {
            "answer": synthesize_fallback_answer(top_docs),
            "matched_doc_titles": matched_titles,
            "is_fallback": True,
            "is_medical_refusal": False,
        }

    import httpx

    prompt = build_rag_prompt(question, top_docs)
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
            "temperature": 0.2,
            "maxOutputTokens": 600,
        },
    }

    try:
        with httpx.Client(timeout=GEMINI_TIMEOUT_SECONDS) as client:
            response = client.post(url, json=body, headers=headers)
    except Exception:
        return {
            "answer": synthesize_fallback_answer(top_docs),
            "matched_doc_titles": matched_titles,
            "is_fallback": True,
            "is_medical_refusal": False,
        }

    # Lan truyền 429 / 503 để Backend Key Pool thực hiện chuyển khóa (failover).
    if response.status_code == 429:
        raise ChatUpstreamError(
            429,
            "GEMINI_RATE_LIMITED",
            "Khóa API Gemini đã chạm giới hạn lưu lượng (429).",
        )

    if response.status_code == 503:
        raise ChatUpstreamError(
            503,
            "GEMINI_UNAVAILABLE",
            "Dịch vụ Gemini tạm thời không khả dụng (503).",
        )

    if response.status_code != 200:
        return {
            "answer": synthesize_fallback_answer(top_docs),
            "matched_doc_titles": matched_titles,
            "is_fallback": True,
            "is_medical_refusal": False,
        }

    try:
        answer_text = _extract_candidate_text(response.json())
    except (ValueError, KeyError, IndexError, TypeError):
        return {
            "answer": synthesize_fallback_answer(top_docs),
            "matched_doc_titles": matched_titles,
            "is_fallback": True,
            "is_medical_refusal": False,
        }

    return {
        "answer": answer_text,
        "matched_doc_titles": matched_titles,
        "is_fallback": False,
        "is_medical_refusal": False,
    }
