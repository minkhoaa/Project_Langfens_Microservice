#!/usr/bin/env python3
"""Audit Vietnamese KLTN/thesis drafts (.md, .txt, .tex, .docx) for:
1. Vietnamese AI-slop / LLM cliches and translationese
2. Bullet-spam & bold-lead-in clusters
3. Vietnamese punctuation & spacing errors + mixed decimal separators
4. Vague Figure/Table references & cross-reference inventory
5. Evidence-lock diff (--diff orig edited) verifying zero lost/altered numbers or citations
"""

from __future__ import annotations

import argparse
import re
import sys
import xml.etree.ElementTree as ET
import zipfile
from collections import Counter
from pathlib import Path

AI_CLICHE_PATTERNS = [
    (r"\btrong bối cảnh hiện nay\b", "Mở bài sáo kiểu AI"),
    (r"\btrong kỷ nguyên (số|công nghệ|ai|4\.0)\b", "Mở bài sáo kiểu AI"),
    (r"\bthời đại (công nghệ )?4\.0\b", "Mở bài sáo kiểu báo chí"),
    (r"\bkhông thể phủ nhận rằng\b", "Cụm đệm sáo AI"),
    (r"\bđóng vai trò (vô cùng |hết sức )?(quan trọng|then chốt|thiết yếu)\b", "Tính từ thổi phồng"),
    (r"\bmang tính cách mạng\b", "Tính từ thổi phồng"),
    (r"\bhứa hẹn (sẽ )?(mở ra|mang lại)\b", "Câu kết sáo AI"),
    (r"\bmang lại nhiều lợi ích to lớn\b", "Câu kết sáo AI"),
    (r"\btối ưu hóa tối đa\b", "Lặp nghĩa / thổi phồng"),
    (r"\bvượt trội hoàn toàn\b", "Khẳng định tuyệt đối (thiếu hedging)"),
    (r"\bchứng minh tuyệt đối\b", "Khẳng định tuyệt đối (thiếu hedging)"),
    (r"\bgiải quyết triệt để mọi\b", "Khẳng định tuyệt đối (thiếu hedging)"),
    (r"\bđiều đáng chú ý là\b", "Cụm đệm rỗng"),
    (r"\bcần lưu ý rằng\b", "Cụm đệm rỗng"),
    (r"\bmột điểm quan trọng cần nhấn mạnh\b", "Cụm đệm rỗng"),
    (r"\bkhông chỉ\b.{1,60}\bmà còn\b", "Cấu trúc 'không chỉ... mà còn' (kiểm tra tần suất)"),
    (r"\bmột cách (hiệu quả|đáng kể|tự động|chính xác|nhanh chóng|toàn diện)\b", "Lỗi dịch word-by-word ('một cách + adj')"),
    (r"\b(thực hiện|tiến hành|triển khai) việc\b", "Động từ rỗng nặng nề"),
    (r"\bđược thực hiện bởi\b", "Bị động dịch máy ('performed by')"),
    (r"\bnó là (rất )?(quan trọng|cần thiết) để\b", "Dịch word-by-word ('It is important to')"),
    (r"\bnhững cái mà\b", "Dịch word-by-word ('those that')"),
]

VAGUE_REF_PATTERNS = [
    (r"\b(bảng|hình|biểu đồ|sơ đồ)\s+(dưới đây|bên dưới|sau đây|trên đây|bên trên|ở trên|ở dưới)\b", "Dẫn chiếu Hình/Bảng mơ hồ (cần ghi rõ số hiệu)"),
]

FIRST_PERSON_PATTERNS = [
    (r"(?<![A-Za-zÀ-ỹ])(em|mình)\s+(đã|sẽ|đề xuất|thực hiện|xây dựng|sử dụng|trình bày)\b", "Ngôi thứ nhất thân mật (không phù hợp văn phong KLTN)"),
]


def load_text(path: Path) -> list[str]:
    if path.suffix.lower() == ".docx":
        with zipfile.ZipFile(path) as zf:
            xml_bytes = zf.read("word/document.xml")
        root = ET.fromstring(xml_bytes)
        ns = {"w": "http://schemas.openxmlformats.org/wordprocessingml/2006/main"}
        lines = []
        for p in root.findall(".//w:p", ns):
            texts = [t.text for t in p.findall(".//w:t", ns) if t.text]
            line = "".join(texts).strip()
            if line:
                lines.append(line)
        return lines
    return path.read_text(encoding="utf-8", errors="replace").splitlines()


def strip_code_and_math(line: str, is_tex: bool) -> str:
    cleaned = re.sub(r"`[^`]+`", " ", line)
    if is_tex:
        cleaned = re.sub(r"%.*$", "", cleaned)
        cleaned = re.sub(r"\$[^$]+\$", " ", cleaned)
        cleaned = re.sub(r"\\(label|ref|eqref|cite|includegraphics|url|texttt)\{[^}]*\}", " ", cleaned)
    return cleaned


def extract_evidence_tokens(lines: list[str]) -> dict[str, Counter]:
    full = "\n".join(lines)
    # Numbers with optional decimal/percent (exclude pure markdown heading numbers at line start? Keep all for strict lock)
    numbers = Counter(re.findall(r"(?<![A-Za-zÀ-ỹ_])\d+(?:[.,]\d+)?%?", full))
    ieee_cites = Counter(re.findall(r"\[\d+(?:\s*[-–,]\s*\d+)*\]", full))
    tex_cites = Counter(re.findall(r"\\cite[a-z]*\{[^}]+\}", full))
    apa_cites = Counter(re.findall(r"\([A-ZÀ-Ỹ][A-Za-zÀ-ỹ\s&.]+,\s*(?:19|20)\d{2}[a-z]?\)", full))
    fig_tbl = Counter(
        m.group(0).strip()
        for m in re.finditer(r"\b(?:Hình|Bảng|Công thức|Figure|Table)\s+\d+(?:\.\d+)*\b", full, re.IGNORECASE)
    )
    return {
        "numbers": numbers,
        "citations": ieee_cites + tex_cites + apa_cites,
        "fig_tbl": fig_tbl,
    }


def audit_file(path: Path) -> int:
    lines = load_text(path)
    is_tex = path.suffix.lower() == ".tex"
    cliche_hits: list[tuple[int, str, str]] = []
    vague_hits: list[tuple[int, str]] = []
    person_hits: list[tuple[int, str]] = []
    punct_hits: list[tuple[int, str]] = []
    bullet_runs: list[tuple[int, int]] = []
    bold_lead_count = 0
    emdash_count = 0

    in_code_fence = False
    cur_bullet_start = None
    cur_bullet_len = 0
    dec_dot = 0
    dec_comma = 0

    for idx, raw in enumerate(lines, start=1):
        stripped = raw.strip()
        if stripped.startswith("```"):
            in_code_fence = not in_code_fence
            continue
        if in_code_fence:
            continue

        # Bullet cluster detection
        if re.match(r"^([-*•]|\d+\.)\s+", stripped):
            if cur_bullet_start is None:
                cur_bullet_start = idx
            cur_bullet_len += 1
            if re.match(r"^[-*•]\s+\*\*[^*]{2,60}:\*\*", stripped):
                bold_lead_count += 1
        else:
            if cur_bullet_len >= 5 and cur_bullet_start is not None:
                bullet_runs.append((cur_bullet_start, cur_bullet_len))
            cur_bullet_start = None
            cur_bullet_len = 0

        text = strip_code_and_math(raw, is_tex)
        if not text.strip():
            continue

        emdash_count += text.count("—")
        # Exclude section/figure/table numbering (e.g., 1.2.3, Hình 3.1, Bảng 4.2, # 2.1) from decimal check
        no_sec = re.sub(r"(?:^#+\s*\d+(?:\.\d+)+|\b(?:Hình|Bảng|Mục|Chương|Phần)\s+\d+(?:\.\d+)*|\b\d+\.\d+\.\d+\b)", " ", text, flags=re.IGNORECASE)
        dec_dot += len(re.findall(r"(?<![.\d])\d+\.\d+(?![.\d])", no_sec))
        dec_comma += len(re.findall(r"(?<![,\d])\d+,\d+(?![,\d])", no_sec))

        for pat, label in AI_CLICHE_PATTERNS:
            for m in re.finditer(pat, text, re.IGNORECASE):
                cliche_hits.append((idx, label, m.group(0)))

        for pat, label in VAGUE_REF_PATTERNS:
            for m in re.finditer(pat, text, re.IGNORECASE):
                vague_hits.append((idx, f"{label}: '{m.group(0)}'"))

        for pat, label in FIRST_PERSON_PATTERNS:
            for m in re.finditer(pat, text, re.IGNORECASE):
                person_hits.append((idx, f"{label}: '{m.group(0)}'"))

        if re.search(r"[A-Za-zÀ-ỹ0-9]\s+[,.;:?!]", text):
            punct_hits.append((idx, "Có khoảng trắng thừa trước dấu câu (, . ; : ? !)"))
        if re.search(r"[,;?!][A-Za-zÀ-ỹ]", text):
            punct_hits.append((idx, "Thiếu khoảng trắng sau dấu câu (, ; ? !)"))
        if not stripped.startswith("|") and "  " in text.strip():
            punct_hits.append((idx, "Có nhiều khoảng trắng liên tiếp"))

    if cur_bullet_len >= 5 and cur_bullet_start is not None:
        bullet_runs.append((cur_bullet_start, cur_bullet_len))

    ev = extract_evidence_tokens(lines)

    print(f"=== AUDIT KLTN: {path.name} ({len(lines)} dòng/đoạn) ===")
    print(
        f"Tổng quan: {len(cliche_hits)} mùi AI/dịch máy | {len(vague_hits)} dẫn chiếu mơ hồ | "
        f"{len(person_hits)} lỗi ngôi kể | {len(punct_hits)} lỗi dấu câu | "
        f"{len(bullet_runs)} cụm bullet dài (>=5) | {bold_lead_count} dòng **Bold:** | {emdash_count} dấu '—'"
    )
    if dec_dot > 0 and dec_comma > 0:
        print(f"[CẢNH BÁO] Trộn lẫn dấu thập phân: {dec_dot} dạng 'x.y' và {dec_comma} dạng 'x,y' -> cần thống nhất 1 chuẩn.")

    def show_section(title: str, items: list, limit: int = 12) -> None:
        if not items:
            return
        print(f"\n-- {title} ({len(items)}) --")
        for item in items[:limit]:
            print("  " + " | ".join(str(x) for x in item))
        if len(items) > limit:
            print(f"  ... (+{len(items) - limit} mục khác)")

    show_section("Mùi AI & Lỗi dịch word-by-word", [(f"L{l}", lbl, f"'{txt}'") for l, lbl, txt in cliche_hits])
    show_section("Dẫn chiếu Hình/Bảng mơ hồ", [(f"L{l}", msg) for l, msg in vague_hits])
    show_section("Ngôi kể chưa chuẩn học thuật", [(f"L{l}", msg) for l, msg in person_hits])
    show_section("Cụm gạch đầu dòng dài (cân nhắc viết văn xuôi)", [(f"L{s}", f"{n} mục liên tiếp") for s, n in bullet_runs])
    show_section("Lỗi dấu câu / khoảng trắng", [(f"L{l}", msg) for l, msg in punct_hits])

    print(
        f"\n-- Khóa dữ liệu phát hiện --\n"
        f"  Số/phần trăm: {sum(ev['numbers'].values())} lượt ({len(ev['numbers'])} giá trị duy nhất) | "
        f"Trích dẫn: {sum(ev['citations'].values())} lượt | Hình/Bảng/CT: {sum(ev['fig_tbl'].values())} lượt"
    )
    return 0


def diff_evidence(orig_path: Path, edit_path: Path) -> int:
    orig_ev = extract_evidence_tokens(load_text(orig_path))
    edit_ev = extract_evidence_tokens(load_text(edit_path))

    print(f"=== EVIDENCE-LOCK DIFF: {orig_path.name} -> {edit_path.name} ===")
    issues = 0
    for key, label in [
        ("numbers", "Số liệu / phần trăm"),
        ("citations", "Khóa trích dẫn"),
        ("fig_tbl", "Số hiệu Hình/Bảng/Công thức"),
    ]:
        removed = orig_ev[key] - edit_ev[key]
        added = edit_ev[key] - orig_ev[key]
        if removed or added:
            issues += 1
            print(f"\n[LỆCH] {label}:")
            if removed:
                print("  Bị mất/giảm:", ", ".join(f"{k} (x{v})" for k, v in removed.most_common(15)))
            if added:
                print("  Phát sinh mới:", ", ".join(f"{k} (x{v})" for k, v in added.most_common(15)))
        else:
            print(f"[OK] {label}: khớp 100% ({sum(orig_ev[key].values())} lượt).")

    return 1 if issues else 0


def main() -> int:
    parser = argparse.ArgumentParser(description="Rà soát văn phong, dấu câu và khóa dữ liệu cho KLTN tiếng Việt.")
    parser.add_argument("files", nargs="+", type=Path, help="1 file để audit, hoặc 2 file với --diff.")
    parser.add_argument("--diff", action="store_true", help="Đối chiếu bảo toàn số liệu/trích dẫn giữa bản gốc và bản sau sửa.")
    args = parser.parse_args()

    if args.diff:
        if len(args.files) != 2:
            print("Lỗi: --diff yêu cầu đúng 2 file: <file_goc> <file_sau_sua>", file=sys.stderr)
            return 2
        return diff_evidence(args.files[0], args.files[1])

    rc = 0
    for f in args.files:
        rc |= audit_file(f)
    return rc


if __name__ == "__main__":
    raise SystemExit(main())
