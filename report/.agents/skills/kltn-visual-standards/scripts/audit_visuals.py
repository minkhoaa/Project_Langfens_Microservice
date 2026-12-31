#!/usr/bin/env python3
"""Audit all non-text report elements in a KLTN Markdown file:
1. Image links, PNG resolution/DPI checks, and unused assets
2. Unrendered Mermaid/PlantUML/DOT code fences still left in report
3. Markdown tables: column consistency, width, decimal consistency, caption above table
4. Figure/Table caption-to-text cross-reference completeness (orphan detection)
"""

from __future__ import annotations

import argparse
import re
import struct
import sys
from pathlib import Path


def read_png_info(path: Path) -> tuple[int, int, int | None]:
    """Read PNG width, height, and DPI (from pHYs chunk if present) using stdlib only."""
    data = path.read_bytes()
    if data[:8] != b"\x89PNG\r\n\x1a\n":
        return (0, 0, None)
    w, h = struct.unpack(">II", data[16:24])
    dpi = None
    pos = 8
    while pos + 12 <= len(data):
        length = struct.unpack(">I", data[pos : pos + 4])[0]
        ctype = data[pos + 4 : pos + 8]
        if ctype == b"pHYs" and length == 9:
            ppux, _ppuy, unit = struct.unpack(">IIB", data[pos + 8 : pos + 17])
            if unit == 1:  # pixels per meter
                dpi = round(ppux / 39.3701)
            break
        pos += 12 + length
    return (w, h, dpi)


def audit_report(md_path: Path, assets_dir: Path | None = None) -> int:
    text = md_path.read_text(encoding="utf-8", errors="replace")
    lines = text.splitlines()
    base_dir = md_path.parent
    assets = assets_dir or (base_dir / "assets")

    missing_imgs: list[tuple[int, str]] = []
    lowres_imgs: list[tuple[int, str, str]] = []
    referenced_assets: set[str] = set()
    unrendered_fences: list[tuple[int, str]] = []
    table_issues: list[tuple[int, str]] = []
    fig_captions: dict[str, int] = {}
    tbl_captions: dict[str, int] = {}
    fig_mentions: set[str] = set()
    tbl_mentions: set[str] = set()

    in_code = False
    i = 0
    table_count = 0
    img_count = 0

    while i < len(lines):
        raw = lines[i]
        stripped = raw.strip()
        lineno = i + 1

        if stripped.startswith("```"):
            lang = stripped[3:].strip().lower()
            if not in_code and lang in ("mermaid", "plantuml", "dot", "graphviz", "d2"):
                unrendered_fences.append((lineno, lang))
            in_code = not in_code
            i += 1
            continue
        if in_code:
            i += 1
            continue

        # Image references
        for m in re.finditer(r"!\[([^\]]*)\]\(([^)]+)\)", raw):
            img_count += 1
            rel = m.group(2).strip().split()[0]
            img_path = (base_dir / rel).resolve()
            referenced_assets.add(Path(rel).name)
            if not img_path.exists():
                missing_imgs.append((lineno, rel))
            elif img_path.suffix.lower() == ".png":
                w, h, dpi = read_png_info(img_path)
                if w < 1000:
                    lowres_imgs.append((lineno, rel, f"{w}x{h}px (nên >= 1200px cho in ấn)"))
                elif dpi is not None and dpi < 150:
                    lowres_imgs.append((lineno, rel, f"{w}x{h}px, {dpi} DPI (khuyến nghị 300 DPI)"))

        # Captions (Hình X.Y / Bảng X.Y at start of line, optionally bold/italic)
        m_fig = re.match(r"^(?:[*_]{1,2})?(Hình\s+[A-Z0-9]+(?:\.\d+)+)\b", stripped)
        if m_fig:
            fig_captions[m_fig.group(1)] = lineno
        m_tbl = re.match(r"^(?:[*_]{1,2})?(Bảng\s+[A-Z0-9]+(?:\.\d+)+)\b", stripped)
        if m_tbl:
            tbl_captions[m_tbl.group(1)] = lineno

        # In-text mentions (outside caption line itself and outside TOC/List of Figures)
        if lineno > 315:
            if not m_fig:
                for fm in re.finditer(r"\b(Hình\s+[A-Z0-9]+(?:\.\d+)+)\b", raw):
                    fig_mentions.add(fm.group(1))
            if not m_tbl:
                for tm in re.finditer(r"\b(Bảng\s+[A-Z0-9]+(?:\.\d+)+)\b", raw):
                    tbl_mentions.add(tm.group(1))

        # Markdown table block detection
        if stripped.startswith("|") and i + 1 < len(lines) and re.match(r"^\|[\s:|-]+\|$", lines[i + 1].strip()):
            table_count += 1
            start_ln = lineno
            block: list[str] = []
            while i < len(lines) and lines[i].strip().startswith("|"):
                block.append(lines[i].strip())
                i += 1
            col_counts = [len([c for c in row.strip("|").split("|")]) for row in block]
            if len(set(col_counts)) > 1:
                table_issues.append((start_ln, f"Lệch số cột giữa các hàng: {sorted(set(col_counts))}"))
            if col_counts and col_counts[0] > 8:
                table_issues.append((start_ln, f"Bảng quá rộng ({col_counts[0]} cột > 8) -> khó đọc trên A4"))

            # Check caption above table (within 3 preceding non-empty lines)
            prev_lines = [lines[k].strip() for k in range(max(0, start_ln - 5), start_ln - 1) if lines[k].strip()]
            if start_ln > 400 and not any(re.search(r"\bBảng\s+[A-Z0-9]+(?:\.\d+)+", pl) for pl in prev_lines):
                table_issues.append((start_ln, "Thiếu tiêu đề 'Bảng X.Y' ngay phía trên bảng"))

            # Check mixed decimal separators inside table body
            body_text = "\n".join(block[2:])
            no_ver = re.sub(r"\b\d+\.\d+\.\d+\b", " ", body_text)
            dots = len(re.findall(r"(?<![.\d])\d+\.\d+(?![.\d])", no_ver))
            commas = len(re.findall(r"(?<![,\d])\d+,\d+(?![,\d])", no_ver))
            if dots > 0 and commas > 0:
                table_issues.append((start_ln, f"Trộn dấu thập phân trong bảng ({dots} 'x.y' vs {commas} 'x,y')"))
            continue

        i += 1

    # Check unused PNG files in assets/
    unused_assets: list[str] = []
    if assets.exists():
        for p in sorted(assets.glob("*.png")):
            if p.name not in referenced_assets:
                unused_assets.append(p.name)

    orphan_figs = sorted(set(fig_captions) - fig_mentions)
    orphan_tbls = sorted(set(tbl_captions) - tbl_mentions)

    print(f"=== AUDIT VISUALS: {md_path.name} ===")
    print(
        f"Tổng quan: {img_count} ảnh nhúng | {table_count} bảng Markdown | "
        f"{len(unrendered_fences)} khối sơ đồ chưa render | {len(missing_imgs)} ảnh lỗi link | "
        f"{len(lowres_imgs)} ảnh độ phân giải thấp | {len(table_issues)} lỗi bảng"
    )

    def show(title: str, rows: list[str], limit: int = 12) -> None:
        if not rows:
            return
        print(f"\n-- {title} ({len(rows)}) --")
        for r in rows[:limit]:
            print("  " + r)
        if len(rows) > limit:
            print(f"  ... (+{len(rows) - limit} mục khác)")

    show("Ảnh bị lỗi đường dẫn", [f"L{l} | {p}" for l, p in missing_imgs])
    show("Ảnh độ phân giải / DPI thấp", [f"L{l} | {p} | {msg}" for l, p, msg in lowres_imgs])
    show("Khối code sơ đồ chưa xuất ảnh PNG (Mermaid/DOT/PlantUML)", [f"L{l} | ```{lang}" for l, lang in unrendered_fences])
    show("Lỗi bảng biểu Markdown", [f"L{l} | {msg}" for l, msg in table_issues])
    show("Ảnh có trong assets/ nhưng chưa nhúng vào báo cáo", unused_assets)
    show("Caption Hình chưa thấy nhắc tên trong văn bản", [f"{k} (L{fig_captions[k]})" for k in orphan_figs])
    show("Caption Bảng chưa thấy nhắc tên trong văn bản", [f"{k} (L{tbl_captions[k]})" for k in orphan_tbls])

    return 1 if missing_imgs else 0


def main() -> int:
    parser = argparse.ArgumentParser(description="Kiểm định hình ảnh, sơ đồ và bảng biểu trong báo cáo KLTN.")
    parser.add_argument("markdown_file", type=Path, help="Đường dẫn file .md báo cáo.")
    parser.add_argument("--assets", type=Path, default=None, help="Thư mục assets (mặc định: <dir>/assets).")
    args = parser.parse_args()
    return audit_report(args.markdown_file, args.assets)


if __name__ == "__main__":
    raise SystemExit(main())
