#!/usr/bin/env python3
"""Shared academic visual styling & deterministic SVG/PNG diagram builder.

Reads Single Source of Truth from ../references/design-tokens.json so every
Matplotlib chart and every SVG flowchart/architecture/UML/ERD diagram shares
identical typography, semantic colors, strokes, radii, and 300 DPI output.
"""

from __future__ import annotations

import html
import json
import math
import subprocess
from dataclasses import dataclass
from pathlib import Path
from typing import Iterable

TOKENS_PATH = Path(__file__).resolve().parent.parent / "references" / "design-tokens.json"
TOKENS = json.loads(TOKENS_PATH.read_text(encoding="utf-8"))
COLORS = TOKENS["colors"]
SEMANTIC = COLORS["semantic"]
TYPO = TOKENS["typography"]
GEOM = TOKENS["geometry"]


# ---------------------------------------------------------------------------
# 1. Matplotlib Chart Styling Helpers
# ---------------------------------------------------------------------------

def fmt_vi_num(value: float, decimals: int = 1, suffix: str = "") -> str:
    """Format number using Vietnamese decimal comma and dot thousands separator."""
    formatted = f"{value:,.{decimals}f}"
    formatted = formatted.replace(",", "_").replace(".", ",").replace("_", ".")
    return f"{formatted}{suffix}"


def apply_matplotlib_style(use_sans: bool = False) -> None:
    """Apply unified academic publication styling to Matplotlib."""
    import matplotlib as mpl

    family = [TYPO["secondary_sans"], *TYPO["fallback_sans"]] if use_sans else [TYPO["primary_family"], *TYPO["fallback_serif"]]
    sizes = TYPO["sizes_pt"]
    mpl.rcParams.update({
        "figure.facecolor": COLORS["background"],
        "axes.facecolor": COLORS["background"],
        "savefig.facecolor": COLORS["background"],
        "savefig.dpi": GEOM["dpi"],
        "font.family": "sans-serif" if use_sans else "serif",
        "font.serif": [TYPO["primary_family"], *TYPO["fallback_serif"]],
        "font.sans-serif": [TYPO["secondary_sans"], *TYPO["fallback_sans"]],
        "font.size": sizes["tick_label"],
        "axes.titlesize": sizes["panel_title"],
        "axes.titleweight": "bold",
        "axes.titlepad": 10,
        "axes.labelsize": sizes["axis_label"],
        "axes.edgecolor": COLORS["text_secondary"],
        "axes.linewidth": 0.9,
        "axes.spines.top": False,
        "axes.spines.right": False,
        "axes.grid": True,
        "axes.axisbelow": True,
        "grid.color": COLORS["grid"],
        "grid.linestyle": "--",
        "grid.linewidth": 0.8,
        "grid.alpha": 0.85,
        "xtick.color": COLORS["text_primary"],
        "ytick.color": COLORS["text_primary"],
        "xtick.labelsize": sizes["tick_label"],
        "ytick.labelsize": sizes["tick_label"],
        "legend.fontsize": sizes["legend"],
        "legend.frameon": True,
        "legend.facecolor": COLORS["background"],
        "legend.edgecolor": COLORS["border_subtle"],
        "legend.framealpha": 0.94,
        "text.color": COLORS["text_primary"],
        "axes.prop_cycle": mpl.cycler(color=COLORS["chart_cycle"]),
        "mathtext.fontset": "dejavuserif" if not use_sans else "dejavusans",
    })


def apply_vi_decimal_axis(ax, axis: str = "y", decimals: int = 1, suffix: str = "") -> None:
    """Format Matplotlib tick labels with Vietnamese decimal comma."""
    from matplotlib.ticker import FuncFormatter

    def _fmt(val, _pos):
        if decimals == 0 or (abs(val - round(val)) < 1e-9 and decimals > 0 and suffix == "%"):
            return fmt_vi_num(val, 0, suffix)
        return fmt_vi_num(val, decimals, suffix)

    formatter = FuncFormatter(_fmt)
    if axis in ("x", "both"):
        ax.xaxis.set_major_formatter(formatter)
    if axis in ("y", "both"):
        ax.yaxis.set_major_formatter(formatter)


def save_chart(fig, out_path: str | Path, dpi: int | None = None) -> Path:
    """Save chart at 300 DPI with crisp tight bounding box and white background."""
    out = Path(out_path)
    out.parent.mkdir(parents=True, exist_ok=True)
    fig.savefig(
        out,
        dpi=dpi or GEOM["dpi"],
        bbox_inches="tight",
        pad_inches=0.14,
        facecolor=COLORS["background"],
    )
    return out


# ---------------------------------------------------------------------------
# 2. Deterministic SVG Diagram Builder (Flowchart / Architecture / UML / ERD)
# ---------------------------------------------------------------------------

@dataclass
class BoxAnchor:
    x: float
    y: float
    w: float
    h: float

    def left(self, offset_y: float = 0.0) -> tuple[float, float]:
        return (self.x, self.y + self.h / 2 + offset_y)

    def right(self, offset_y: float = 0.0) -> tuple[float, float]:
        return (self.x + self.w, self.y + self.h / 2 + offset_y)

    def top(self, offset_x: float = 0.0) -> tuple[float, float]:
        return (self.x + self.w / 2 + offset_x, self.y)

    def bottom(self, offset_x: float = 0.0) -> tuple[float, float]:
        return (self.x + self.w / 2 + offset_x, self.y + self.h)


class SvgCanvas:
    """Publication-grade SVG builder using design-tokens.json + rsvg-convert."""

    def __init__(
        self,
        width: int,
        height: int,
        title: str | None = None,
        use_sans: bool = False,
    ) -> None:
        self.width = width
        self.height = height
        self.font = TYPO["secondary_sans"] if use_sans else TYPO["primary_family"]
        self.mono = TYPO["mono_family"]
        self.elements: list[str] = []
        self._arrow_colors: set[str] = {COLORS["text_secondary"], SEMANTIC["success"]["stroke"], SEMANTIC["danger"]["stroke"]}
        if title:
            self.elements.append(
                f'<text x="{width / 2:.1f}" y="30" text-anchor="middle" '
                f'font-family="{self.font}, serif" font-size="17" font-weight="700" '
                f'fill="{COLORS["text_primary"]}">{html.escape(title)}</text>'
            )

    def _marker_id(self, color: str) -> str:
        clean = color.lstrip("#").lower()
        self._arrow_colors.add(color)
        return f"arrow-{clean}"

    def container(
        self,
        x: float,
        y: float,
        w: float,
        h: float,
        label: str = "",
        dashed: bool = True,
    ) -> BoxAnchor:
        dash = ' stroke-dasharray="6,4"' if dashed else ""
        self.elements.append(
            f'<rect x="{x}" y="{y}" width="{w}" height="{h}" rx="{GEOM["border_radius_px"]}" '
            f'fill="{COLORS["container_fill"]}" stroke="{COLORS["container_stroke"]}" '
            f'stroke-width="{GEOM["stroke_container_px"]}"{dash}/>'
        )
        if label:
            self.elements.append(
                f'<text x="{x + w / 2:.1f}" y="{y + 24:.1f}" text-anchor="middle" '
                f'font-family="{self.font}, serif" font-size="13.5" font-weight="700" '
                f'fill="{COLORS["text_primary"]}">{html.escape(label)}</text>'
            )
        return BoxAnchor(x, y, w, h)

    def box(
        self,
        x: float,
        y: float,
        w: float,
        h: float,
        title: str,
        lines: Iterable[str] = (),
        tone: str = "primary",
        rx: float | None = None,
        align: str = "center",
    ) -> BoxAnchor:
        pal = SEMANTIC.get(tone, SEMANTIC["neutral"])
        radius = GEOM["border_radius_px"] if rx is None else rx
        body = list(lines)
        self.elements.append(
            f'<rect x="{x}" y="{y}" width="{w}" height="{h}" rx="{radius}" '
            f'fill="{pal["fill"]}" stroke="{pal["stroke"]}" '
            f'stroke-width="{GEOM["stroke_node_px"]}"/>'
        )
        line_h = 18.5
        total_lines = 1 + len(body)
        start_y = y + (h - total_lines * line_h) / 2 + 13.5
        tx = x + w / 2 if align == "center" else x + 14
        anchor = "middle" if align == "center" else "start"
        self.elements.append(
            f'<text x="{tx:.1f}" y="{start_y:.1f}" text-anchor="{anchor}" '
            f'font-family="{self.font}, serif" font-size="13.5" font-weight="700" '
            f'fill="{COLORS["text_primary"]}">{html.escape(title)}</text>'
        )
        for i, ln in enumerate(body, start=1):
            self.elements.append(
                f'<text x="{tx:.1f}" y="{start_y + i * line_h:.1f}" text-anchor="{anchor}" '
                f'font-family="{self.font}, serif" font-size="12.2" '
                f'fill="{COLORS["text_secondary"]}">{html.escape(ln)}</text>'
            )
        return BoxAnchor(x, y, w, h)

    def uml_card(
        self,
        x: float,
        y: float,
        w: float,
        title: str,
        sections: list[list[str]],
        tone: str = "primary",
        stereotype: str | None = None,
    ) -> BoxAnchor:
        """Draw a Class / ERD / Component UML card with header and compartment dividers."""
        pal = SEMANTIC.get(tone, SEMANTIC["neutral"])
        header_h = 44 if stereotype else 32
        line_h = 17
        sec_heights = [max(24, len(sec) * line_h + 12) for sec in sections]
        total_h = header_h + sum(sec_heights)
        rx = GEOM["border_radius_px"]

        # Outer card + header tint
        self.elements.append(
            f'<rect x="{x}" y="{y}" width="{w}" height="{total_h}" rx="{rx}" '
            f'fill="#FFFFFF" stroke="{pal["stroke"]}" stroke-width="{GEOM["stroke_node_px"]}"/>'
        )
        self.elements.append(
            f'<path d="M {x + rx},{y} H {x + w - rx} Q {x + w},{y} {x + w},{y + rx} '
            f'V {y + header_h} H {x} V {y + rx} Q {x},{y} {x + rx},{y} Z" '
            f'fill="{pal["fill"]}" stroke="{pal["stroke"]}" stroke-width="{GEOM["stroke_node_px"]}"/>'
        )
        if stereotype:
            self.elements.append(
                f'<text x="{x + w / 2:.1f}" y="{y + 15:.1f}" text-anchor="middle" '
                f'font-family="{self.mono}, monospace" font-size="10.5" fill="{pal["stroke"]}">'
                f'{html.escape(stereotype)}</text>'
            )
            title_y = y + 34
        else:
            title_y = y + 21
        self.elements.append(
            f'<text x="{x + w / 2:.1f}" y="{title_y:.1f}" text-anchor="middle" '
            f'font-family="{self.font}, serif" font-size="13" font-weight="700" '
            f'fill="{COLORS["text_primary"]}">{html.escape(title)}</text>'
        )

        cur_y = y + header_h
        for sec_idx, sec in enumerate(sections):
            if sec_idx > 0:
                self.elements.append(
                    f'<line x1="{x}" y1="{cur_y}" x2="{x + w}" y2="{cur_y}" '
                    f'stroke="{COLORS["border_subtle"]}" stroke-width="1"/>'
                )
            for j, item in enumerate(sec):
                self.elements.append(
                    f'<text x="{x + 12:.1f}" y="{cur_y + 16 + j * line_h:.1f}" text-anchor="start" '
                    f'font-family="{self.mono}, monospace" font-size="11" '
                    f'fill="{COLORS["text_secondary"]}">{html.escape(item)}</text>'
                )
            cur_y += sec_heights[sec_idx]

        return BoxAnchor(x, y, w, total_h)

    def arrow(
        self,
        start: tuple[float, float],
        end: tuple[float, float],
        label: str = "",
        via: list[tuple[float, float]] | None = None,
        tone: str = "neutral",
        dashed: bool = False,
        label_pos: float = 0.5,
        label_offset: tuple[float, float] = (0.0, 0.0),
    ) -> None:
        """Draw arrow with automatic white-halo label pill to prevent edge/head overlap."""
        color = COLORS["text_secondary"] if tone == "neutral" else SEMANTIC.get(tone, SEMANTIC["neutral"])["stroke"]
        marker = self._marker_id(color)
        pts = [start, *(via or []), end]
        # Shorten final segment slightly so arrowhead sits cleanly on border
        x1, y1 = pts[-2]
        x2, y2 = pts[-1]
        dx, dy = x2 - x1, y2 - y1
        dist = math.hypot(dx, dy)
        if dist > 6:
            pts[-1] = (x2 - dx / dist * 4.5, y2 - dy / dist * 4.5)

        d_str = "M " + " L ".join(f"{px:.1f},{py:.1f}" for px, py in pts)
        dash = ' stroke-dasharray="6,4"' if dashed else ""
        self.elements.append(
            f'<path d="{d_str}" fill="none" stroke="{color}" '
            f'stroke-width="{GEOM["stroke_edge_px"]}"{dash} marker-end="url(#{marker})"/>'
        )

        if label:
            # Interpolate along polyline at label_pos
            segs = [(pts[i], pts[i + 1], math.hypot(pts[i + 1][0] - pts[i][0], pts[i + 1][1] - pts[i][1])) for i in range(len(pts) - 1)]
            total = sum(s[2] for s in segs) or 1.0
            target = total * max(0.18, min(0.82, label_pos))
            acc = 0.0
            lx, ly = pts[0]
            for p0, p1, seg_len in segs:
                if acc + seg_len >= target:
                    t = (target - acc) / (seg_len or 1.0)
                    lx = p0[0] + (p1[0] - p0[0]) * t
                    ly = p0[1] + (p1[1] - p0[1]) * t
                    break
                acc += seg_len
            lx += label_offset[0]
            ly += label_offset[1]
            pill_w = max(36, len(label) * 7.2 + 14)
            pill_h = 20
            self.elements.append(
                f'<rect x="{lx - pill_w / 2:.1f}" y="{ly - pill_h / 2:.1f}" width="{pill_w:.1f}" '
                f'height="{pill_h}" rx="4" fill="#FFFFFF" fill-opacity="0.96"/>'
            )
            self.elements.append(
                f'<text x="{lx:.1f}" y="{ly + 4:.1f}" text-anchor="middle" '
                f'font-family="{self.font}, serif" font-size="11.5" '
                f'fill="{color}">{html.escape(label)}</text>'
            )

    def to_svg(self) -> str:
        defs = []
        for color in sorted(self._arrow_colors):
            mid = f"arrow-{color.lstrip('#').lower()}"
            defs.append(
                f'<marker id="{mid}" viewBox="0 0 10 10" refX="8" refY="5" '
                f'markerWidth="7" markerHeight="7" orient="auto-start-reverse">'
                f'<path d="M 0 1 L 9 5 L 0 9 z" fill="{color}"/></marker>'
            )
        return (
            f'<svg xmlns="http://www.w3.org/2000/svg" width="{self.width}" height="{self.height}" '
            f'viewBox="0 0 {self.width} {self.height}">\n'
            f'  <defs>{"".join(defs)}</defs>\n'
            f'  <rect width="100%" height="100%" fill="{COLORS["background"]}"/>\n  '
            + "\n  ".join(self.elements)
            + "\n</svg>\n"
        )

    def save_svg(self, out_path: str | Path) -> Path:
        out = Path(out_path)
        out.parent.mkdir(parents=True, exist_ok=True)
        out.write_text(self.to_svg(), encoding="utf-8")
        return out

    def render_png(self, out_png: str | Path, dpi: int | None = None, keep_svg: bool = False) -> Path:
        """Render SVG to crisp 300 DPI PNG via rsvg-convert (no headless browser needed)."""
        out = Path(out_png)
        out.parent.mkdir(parents=True, exist_ok=True)
        svg_path = out.with_suffix(".svg") if keep_svg else Path("/tmp") / f"{out.stem}.svg"
        self.save_svg(svg_path)
        scale = (dpi or GEOM["dpi"]) / 96.0
        subprocess.run(
            ["rsvg-convert", "-z", f"{scale:.3f}", "-o", str(out), str(svg_path)],
            check=True,
        )
        if not keep_svg and svg_path.exists():
            svg_path.unlink()
        return out
