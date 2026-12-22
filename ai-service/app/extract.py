from __future__ import annotations

import difflib
import io
import re
import unicodedata
from pathlib import Path
from typing import Any

from docx import Document
from docx.oxml.text.paragraph import CT_P
from docx.oxml.table import CT_Tbl
from docx.table import Table
from docx.text.paragraph import Paragraph
from pypdf import PdfReader

MAX_FILE_BYTES = 10 * 1024 * 1024
ALLOWED_EXTENSIONS = {".docx", ".pdf"}
MIN_MATCH_SCORE = 0.55
INVALID_FILE_MESSAGE = "Không thể đọc nội dung tệp. Vui lòng kiểm tra định dạng .docx hoặc .pdf."

_DAY_HEADING_RE = re.compile(r"^(?:ngay|buoi|day)\s*(\d{1,2})\b", re.IGNORECASE)
_LEADING_INDEX_RE = re.compile(r"^\d+[\.\)]?$")
_LEADING_BULLET_RE = re.compile(r"^(?:[-•*▪]+|\d+[\.\)])\s*")
_SETS_REPS_RE = re.compile(
    r"(\d{1,2})\s*(?:hiep|sets?|s)?\s*[xX×]\s*([0-9]+(?:\s*[-–~]\s*[0-9]+)?(?:\s*(?:s|giay|p|phut|m|lan|reps?))?|amrap)",
    re.IGNORECASE,
)
_MINUTES_SECONDS_RE = re.compile(r"(\d+(?:[.,]\d+)?)\s*(?:p|phut|min|m)\s*(?:(\d+)\s*(?:s|giay)?)?", re.IGNORECASE)
_SECONDS_RE = re.compile(r"(\d+)\s*(?:s|giay|sec(?:onds?)?)?\b", re.IGNORECASE)
_HEADER_KEYWORDS = {
    "bai tap",
    "ten bai tap",
    "exercise",
    "movement",
    "hiep",
    "so hiep",
    "sets",
    "set",
    "so lan",
    "reps",
    "rep",
    "nghi",
    "rest",
    "stt",
}


def normalize_vn(text: str) -> str:
    """Chuyển chữ thường, bỏ dấu tiếng Việt (bao gồm đ/Đ -> d) và gộp khoảng trắng."""
    if not text:
        return ""
    replaced = text.replace("đ", "d").replace("Đ", "D")
    decomposed = unicodedata.normalize("NFD", replaced)
    stripped = "".join(ch for ch in decomposed if unicodedata.category(ch) != "Mn")
    return re.sub(r"\s+", " ", stripped.lower()).strip()


def _tokenize(normalized_text: str) -> list[str]:
    return re.findall(r"[a-z0-9]+", normalized_text)


def _clean_for_ratio(normalized_text: str) -> str:
    return " ".join(_tokenize(normalized_text))


def _score_candidate(raw_clean: str, raw_tokens: set[str], candidate_text: str) -> float:
    cand_norm = normalize_vn(candidate_text)
    cand_clean = _clean_for_ratio(cand_norm)
    if not cand_clean:
        return 0.0

    seq_ratio = difflib.SequenceMatcher(None, raw_clean, cand_clean).ratio()
    cand_tokens = set(_tokenize(cand_norm))
    if not raw_tokens or not cand_tokens:
        return seq_ratio

    common = raw_tokens & cand_tokens
    if not common:
        return seq_ratio

    overlap = len(common) / max(len(raw_tokens), len(cand_tokens))
    containment = len(common) / min(len(raw_tokens), len(cand_tokens))
    token_score = 0.65 * overlap + 0.35 * containment
    return max(seq_ratio, 0.55 * seq_ratio + 0.45 * token_score, 0.85 * overlap)


def match_exercise(
    raw_name: str,
    catalog: list[dict[str, Any]],
) -> tuple[str | None, str | None, float]:
    """Đối chiếu gần đúng tên bài tập thô với danh mục chuẩn { id, name, code }."""
    raw_norm = normalize_vn(raw_name)
    raw_clean = _clean_for_ratio(raw_norm)
    if not raw_clean or not catalog:
        return (None, None, 0.0)

    raw_tokens = set(_tokenize(raw_norm))
    best_id: str | None = None
    best_name: str | None = None
    best_score = 0.0

    for item in catalog:
        item_id_raw = item.get("id")
        item_id = str(item_id_raw) if item_id_raw is not None else None
        item_name = str(item.get("name") or "").strip()
        item_code = str(item.get("code") or "").replace("_", " ").replace("-", " ").strip()

        score_name = _score_candidate(raw_clean, raw_tokens, item_name) if item_name else 0.0
        score_code = _score_candidate(raw_clean, raw_tokens, item_code) if item_code else 0.0
        score = max(score_name, score_code)

        if score > best_score:
            best_score = score
            best_id = item_id
            best_name = item_name or item_code or None

    rounded = round(best_score, 3)
    if rounded >= MIN_MATCH_SCORE and best_id is not None:
        return (best_id, best_name, rounded)
    return (None, None, rounded)


def _detect_day_index(text: str) -> int | None:
    norm = normalize_vn(text)
    norm = _LEADING_BULLET_RE.sub("", norm).strip()
    match = _DAY_HEADING_RE.match(norm)
    if not match:
        return None
    day_value = int(match.group(1))
    return day_value if day_value >= 1 else None


def _is_header_row(cells: list[str]) -> bool:
    if not cells:
        return False
    hits = 0
    for cell in cells:
        clean = _clean_for_ratio(normalize_vn(cell))
        if clean in _HEADER_KEYWORDS or any(clean.startswith(k + " ") for k in ("bai tap", "ten bai tap", "exercise", "so hiep", "so lan", "nghi")):
            hits += 1
    return hits >= 2 or (len(cells) == 1 and _clean_for_ratio(normalize_vn(cells[0])) in _HEADER_KEYWORDS)


def _parse_int_positive(raw: str, default: int = 3) -> int:
    match = re.search(r"\d+", raw or "")
    if not match:
        return default
    value = int(match.group(0))
    return value if 1 <= value <= 30 else default


def _clean_reps(raw: str) -> str:
    cleaned = re.sub(r"\s+", " ", (raw or "").strip())
    if not cleaned:
        return "10"
    norm = normalize_vn(cleaned)
    if norm == "amrap":
        return "AMRAP"
    cleaned = re.sub(r"(?i)\s*(?:lan|reps?)\s*$", "", cleaned).strip()
    cleaned = re.sub(r"[–—]", "-", cleaned)
    return (cleaned or "10")[:32]


def _parse_rest_seconds(raw: str, default: int = 60) -> int:
    if not raw or not raw.strip():
        return default
    norm = normalize_vn(raw)
    norm = re.sub(r"^(?:nghi|rest)\s*:?\s*", "", norm).strip()

    min_match = _MINUTES_SECONDS_RE.search(norm)
    if min_match and ("p" in norm or "phut" in norm or "min" in norm):
        minutes_raw = min_match.group(1).replace(",", ".")
        try:
            total = int(round(float(minutes_raw) * 60))
        except ValueError:
            total = default
        extra_sec = min_match.group(2)
        if extra_sec:
            total += int(extra_sec)
        return max(0, min(total, 1800))

    sec_match = _SECONDS_RE.search(norm)
    if sec_match:
        return max(0, min(int(sec_match.group(1)), 1800))
    return default


def _extract_rest_from_text(text: str) -> tuple[int, str]:
    norm = normalize_vn(text)
    rest_pattern = re.compile(
        r"(?:nghi|rest)\s*:?\s*(\d+(?:[.,]\d+)?\s*(?:phut|p|min)\s*(?:\d+\s*(?:giay|s)?)?|\d+\s*(?:giay|sec|s)?)",
        re.IGNORECASE,
    )
    match = rest_pattern.search(norm)
    if not match:
        return (60, text)
    seconds = _parse_rest_seconds(match.group(1), 60)
    # Remove matched span using same indices when length matches; fallback safely otherwise
    stripped = text
    if len(norm) == len(text):
        stripped = (text[: match.start()] + " " + text[match.end() :]).strip()
    return (seconds, re.sub(r"\s+", " ", stripped).strip(" -|;,:"))


def _clean_exercise_name(raw: str) -> str:
    cleaned = _LEADING_BULLET_RE.sub("", (raw or "").strip())
    cleaned = re.sub(r"\s+", " ", cleaned).strip(" -|;,:")
    return cleaned[:150]


def _is_valid_exercise_name(name: str) -> bool:
    if len(name) < 2:
        return False
    norm = normalize_vn(name)
    if not re.search(r"[a-z]", norm):
        return False
    if _detect_day_index(name) is not None:
        return False
    if _clean_for_ratio(norm) in _HEADER_KEYWORDS:
        return False
    return True


def _parse_table_row(cells: list[str]) -> dict[str, Any] | None:
    cleaned_cells = [re.sub(r"\s+", " ", c).strip() for c in cells if c is not None]
    while cleaned_cells and not cleaned_cells[-1]:
        cleaned_cells.pop()
    if len(cleaned_cells) < 2:
        return None
    if _is_header_row(cleaned_cells):
        return None

    if _LEADING_INDEX_RE.match(cleaned_cells[0]) and len(cleaned_cells) >= 3:
        cleaned_cells = cleaned_cells[1:]

    raw_name = _clean_exercise_name(cleaned_cells[0])
    if not _is_valid_exercise_name(raw_name):
        return None

    sets = 3
    reps = "10"
    rest_seconds = 60
    note: str | None = None

    if len(cleaned_cells) == 2:
        second = cleaned_cells[1]
        sr_match = _SETS_REPS_RE.search(normalize_vn(second))
        if sr_match:
            sets = max(1, min(int(sr_match.group(1)), 30))
            reps = _clean_reps(sr_match.group(2))
            rest_seconds, remainder = _extract_rest_from_text(second)
            leftover = _SETS_REPS_RE.sub("", normalize_vn(remainder)).strip(" -|;:,")
            if leftover:
                note = remainder[:500]
        else:
            reps = _clean_reps(second)
    else:
        col1_norm = normalize_vn(cleaned_cells[1])
        sr_match = _SETS_REPS_RE.search(col1_norm)
        if sr_match:
            sets = max(1, min(int(sr_match.group(1)), 30))
            reps = _clean_reps(sr_match.group(2))
            if len(cleaned_cells) >= 3 and cleaned_cells[2]:
                rest_seconds = _parse_rest_seconds(cleaned_cells[2], 60)
            if len(cleaned_cells) >= 4 and cleaned_cells[3]:
                note = " | ".join(c for c in cleaned_cells[3:] if c)[:500]
        else:
            sets = _parse_int_positive(cleaned_cells[1], 3)
            reps = _clean_reps(cleaned_cells[2]) if len(cleaned_cells) >= 3 else "10"
            if len(cleaned_cells) >= 4 and cleaned_cells[3]:
                rest_seconds = _parse_rest_seconds(cleaned_cells[3], 60)
            if len(cleaned_cells) >= 5 and cleaned_cells[4]:
                note = " | ".join(c for c in cleaned_cells[4:] if c)[:500]

    return {
        "raw_name": raw_name,
        "sets": sets,
        "reps": reps,
        "rest_seconds": rest_seconds,
        "note": note,
    }


def _parse_line_item(line: str) -> dict[str, Any] | None:
    stripped = re.sub(r"\s+", " ", (line or "").strip())
    if len(stripped) < 3:
        return None
    if _detect_day_index(stripped) is not None:
        return None

    # 1. Pipe / tab / semicolon delimited rows (e.g. "Squat | 4 | 8-10 | 90s")
    for sep in ("|", "\t", ";"):
        if sep in stripped:
            parts = [p.strip() for p in stripped.split(sep)]
            parsed = _parse_table_row(parts)
            if parsed is not None:
                return parsed

    # 2. Hyphen delimited rows (e.g. "Bench Press - 3x12 - nghỉ 60s")
    without_bullet = _LEADING_BULLET_RE.sub("", stripped).strip()
    if " - " in without_bullet:
        parts = [p.strip() for p in without_bullet.split(" - ") if p.strip()]
        if len(parts) >= 2:
            raw_name = _clean_exercise_name(parts[0])
            if _is_valid_exercise_name(raw_name):
                rest_seconds = 60
                sets = 3
                reps = "10"
                notes: list[str] = []
                matched_sr = False
                for part in parts[1:]:
                    part_norm = normalize_vn(part)
                    if not matched_sr:
                        sr_match = _SETS_REPS_RE.search(part_norm)
                        if sr_match:
                            sets = max(1, min(int(sr_match.group(1)), 30))
                            reps = _clean_reps(sr_match.group(2))
                            matched_sr = True
                            continue
                    if part_norm.startswith(("nghi", "rest")) or re.fullmatch(
                        r"\d+(?:[.,]\d+)?\s*(?:s|giay|sec|p|phut|min)",
                        part_norm,
                    ):
                        rest_seconds = _parse_rest_seconds(part, rest_seconds)
                        continue
                    notes.append(part)

                if matched_sr or rest_seconds != 60 or len(parts) >= 3:
                    return {
                        "raw_name": raw_name,
                        "sets": sets,
                        "reps": reps,
                        "rest_seconds": rest_seconds,
                        "note": (" - ".join(notes)[:500] if notes else None),
                    }

    # 3. Inline pattern (e.g. "Squat tạ đòn 4x8-10 nghỉ 90s")
    norm = normalize_vn(without_bullet)
    sr_match = _SETS_REPS_RE.search(norm)
    if sr_match and sr_match.start() >= 2:
        raw_name = _clean_exercise_name(without_bullet[: sr_match.start()])
        if _is_valid_exercise_name(raw_name):
            sets = max(1, min(int(sr_match.group(1)), 30))
            reps = _clean_reps(sr_match.group(2))
            rest_seconds = 60
            tail = without_bullet[sr_match.end() :].strip(" -|;:,")
            if tail:
                rest_seconds, tail = _extract_rest_from_text(tail)
            return {
                "raw_name": raw_name,
                "sets": sets,
                "reps": reps,
                "rest_seconds": rest_seconds,
                "note": (tail[:500] if tail else None),
            }

    return None


def _build_output_item(
    parsed: dict[str, Any],
    day_index: int,
    order_index: int,
    catalog: list[dict[str, Any]],
) -> dict[str, Any]:
    matched_id, matched_name, confidence = match_exercise(parsed["raw_name"], catalog)
    return {
        "day_index": day_index,
        "order_index": order_index,
        "raw_name": parsed["raw_name"],
        "sets": int(parsed["sets"]),
        "reps": str(parsed["reps"])[:32],
        "rest_seconds": int(parsed["rest_seconds"]),
        "note": parsed.get("note"),
        "matched_exercise_id": matched_id,
        "matched_exercise_name": matched_name,
        "confidence": confidence,
    }


def _iter_docx_blocks(doc: Document):
    body = doc.element.body
    for child in body.iterchildren():
        if isinstance(child, CT_P):
            yield Paragraph(child, doc)
        elif isinstance(child, CT_Tbl):
            yield Table(child, doc)


def _extract_from_docx(content: bytes, catalog: list[dict[str, Any]]) -> list[dict[str, Any]]:
    doc = Document(io.BytesIO(content))
    items: list[dict[str, Any]] = []
    current_day = 1
    order_by_day: dict[int, int] = {}

    for block in _iter_docx_blocks(doc):
        if isinstance(block, Paragraph):
            text = block.text.strip()
            if not text:
                continue
            detected_day = _detect_day_index(text)
            if detected_day is not None:
                current_day = detected_day
                continue
            parsed = _parse_line_item(text)
            if parsed is not None:
                next_order = order_by_day.get(current_day, 0) + 1
                order_by_day[current_day] = next_order
                items.append(_build_output_item(parsed, current_day, next_order, catalog))
        elif isinstance(block, Table):
            for row in block.rows:
                seen_tc: set[int] = set()
                cells: list[str] = []
                for cell in row.cells:
                    tc_id = id(cell._tc)
                    if tc_id in seen_tc:
                        continue
                    seen_tc.add(tc_id)
                    cells.append(cell.text.strip())
                if len(cells) == 1:
                    detected_day = _detect_day_index(cells[0])
                    if detected_day is not None:
                        current_day = detected_day
                        continue
                parsed = _parse_table_row(cells)
                if parsed is not None:
                    next_order = order_by_day.get(current_day, 0) + 1
                    order_by_day[current_day] = next_order
                    items.append(_build_output_item(parsed, current_day, next_order, catalog))

    return items


def _extract_from_pdf(content: bytes, catalog: list[dict[str, Any]]) -> list[dict[str, Any]]:
    reader = PdfReader(io.BytesIO(content))
    items: list[dict[str, Any]] = []
    current_day = 1
    order_by_day: dict[int, int] = {}

    for page in reader.pages:
        page_text = page.extract_text() or ""
        for raw_line in page_text.splitlines():
            line = raw_line.strip()
            if not line:
                continue
            detected_day = _detect_day_index(line)
            if detected_day is not None:
                current_day = detected_day
                continue
            parsed = _parse_line_item(line)
            if parsed is not None:
                next_order = order_by_day.get(current_day, 0) + 1
                order_by_day[current_day] = next_order
                items.append(_build_output_item(parsed, current_day, next_order, catalog))

    return items


def extract_workout_items_from_bytes(
    content: bytes,
    filename: str,
    catalog: list[dict[str, Any]],
) -> dict[str, Any]:
    """Bóc tách danh sách bài tập giáo án từ nội dung nhị phân .docx hoặc .pdf."""
    safe_name = Path((filename or "").strip()).name
    ext = Path(safe_name).suffix.lower()
    if ext not in ALLOWED_EXTENSIONS:
        raise ValueError("Chỉ hỗ trợ tệp giáo án định dạng .docx hoặc .pdf.")

    if not content:
        raise ValueError("Tệp giáo án bị rỗng. Vui lòng chọn tệp hợp lệ.")

    if len(content) > MAX_FILE_BYTES:
        raise ValueError("Dung lượng tệp vượt quá giới hạn tối đa 10 MB.")

    try:
        if ext == ".docx":
            items = _extract_from_docx(content, catalog)
        else:
            items = _extract_from_pdf(content, catalog)
    except ValueError:
        raise
    except Exception as exc:
        raise ValueError(INVALID_FILE_MESSAGE) from exc

    return {
        "filename": safe_name,
        "total_items": len(items),
        "items": items,
    }
