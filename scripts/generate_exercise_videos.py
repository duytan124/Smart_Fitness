from __future__ import annotations

import argparse
import math
import subprocess
import sys
from dataclasses import dataclass
from pathlib import Path
from typing import Callable

import imageio_ffmpeg
from PIL import Image, ImageChops, ImageDraw, ImageFilter, ImageFont

# Final output specs (iOS/Android PWA safe, faststart H.264, muted)
OUT_W, OUT_H = 480, 360
SCALE = 2  # Supersample 960x720 -> 480x360 LANCZOS
W, H = OUT_W * SCALE, OUT_H * SCALE
FPS = 24
DURATION_S = 4.0
FRAMES = int(FPS * DURATION_S)  # 96 frames seamless loop

# Palette matching Smart Fitness Dark Neon-Lime PWA UI
BG_TOP = (11, 14, 17)
BG_BOT = (18, 25, 20)
LIME = (200, 241, 53)
LIME_BRIGHT = (228, 255, 110)
LIME_DIM = (118, 152, 24)
CARD_DARK = (22, 28, 36)
METAL_DARK = (58, 66, 78)
METAL_MID = (94, 106, 122)
METAL_LIGHT = (146, 158, 174)
PLATE_DARK = (30, 35, 42)
PLATE_EDGE = (74, 84, 98)
MAT_COLOR = (30, 38, 44)
SHIRT_NEAR = (44, 52, 62)
SHIRT_FAR = (28, 34, 42)
SHORT_NEAR = (32, 37, 45)
SHORT_FAR = (20, 24, 30)
SKIN_NEAR = (146, 156, 168)
SKIN_FAR = (88, 96, 108)
SHOE_NEAR = (168, 176, 186)
SHOE_FAR = (98, 106, 116)

MUSCLE_LABELS_VI = {
    "Legs": "CHÂN & ĐÙI",
    "Chest": "NGỰC",
    "Back": "LƯNG & XÔ",
    "Shoulders": "VAI",
    "Arms": "TAY",
    "Core": "CORE & BỤNG",
    "Cardio": "CARDIO",
    "FullBody": "TOÀN THÂN",
}


def load_font(size: int, bold: bool = False) -> ImageFont.FreeTypeFont:
    candidates = (
        [
            r"C:\Windows\Fonts\segoeuib.ttf",
            r"C:\Windows\Fonts\arialbd.ttf",
            r"C:\Windows\Fonts\seguisb.ttf",
        ]
        if bold
        else [
            r"C:\Windows\Fonts\segoeui.ttf",
            r"C:\Windows\Fonts\arial.ttf",
        ]
    )
    for path in candidates:
        if Path(path).exists():
            return ImageFont.truetype(path, size=size)
    raise RuntimeError(f"Không tìm thấy font hệ thống hỗ trợ tiếng Việt: {candidates}")


FONT_CODE = load_font(26, bold=True)
FONT_LABEL = load_font(24, bold=False)
FONT_PHASE = load_font(24, bold=True)


def clamp(v: float, lo: float = 0.0, hi: float = 1.0) -> float:
    return max(lo, min(hi, v))


def lerp(a: float, b: float, t: float) -> float:
    return a + (b - a) * t


def lerp_pt(p1: tuple[float, float], p2: tuple[float, float], t: float) -> tuple[float, float]:
    return (lerp(p1[0], p2[0], t), lerp(p1[1], p2[1], t))


def mix_color(c1: tuple[int, int, int], c2: tuple[int, int, int], t: float) -> tuple[int, int, int]:
    t = clamp(t)
    return (
        int(round(lerp(c1[0], c2[0], t))),
        int(round(lerp(c1[1], c2[1], t))),
        int(round(lerp(c1[2], c2[2], t))),
    )


def dist(p1: tuple[float, float], p2: tuple[float, float]) -> float:
    return math.hypot(p2[0] - p1[0], p2[1] - p1[1])


def solve_ik_2bone(
    root: tuple[float, float],
    target: tuple[float, float],
    l1: float,
    l2: float,
    bend_dir: int = 1,
) -> tuple[tuple[float, float], tuple[float, float]]:
    """Return (mid_joint, clamped_end) using 2-bone law of cosines."""
    dx = target[0] - root[0]
    dy = target[1] - root[1]
    d = math.hypot(dx, dy)
    max_d = max(1e-3, (l1 + l2) * 0.996)
    min_d = max(1e-3, abs(l1 - l2) + 0.5)
    d_clamped = clamp(d, min_d, max_d)
    ux, uy = (dx / d, dy / d) if d > 1e-4 else (0.0, 1.0)
    end = (root[0] + ux * d_clamped, root[1] + uy * d_clamped)

    cos_a = clamp((l1 * l1 + d_clamped * d_clamped - l2 * l2) / (2.0 * l1 * d_clamped), -1.0, 1.0)
    sin_a = math.sqrt(max(0.0, 1.0 - cos_a * cos_a))
    # Perpendicular rotated by bend_dir
    px, py = (-uy * bend_dir, ux * bend_dir)
    mid = (
        root[0] + (ux * cos_a + px * sin_a) * l1,
        root[1] + (uy * cos_a + py * sin_a) * l1,
    )
    return mid, end


def capsule(
    draw: ImageDraw.ImageDraw,
    p1: tuple[float, float],
    p2: tuple[float, float],
    r1: float,
    r2: float | None = None,
    fill: tuple[int, int, int] = SKIN_NEAR,
    outline: tuple[int, int, int] | None = None,
) -> None:
    if r2 is None:
        r2 = r1
    dx = p2[0] - p1[0]
    dy = p2[1] - p1[1]
    d = math.hypot(dx, dy)
    if d < 0.5:
        r = max(r1, r2)
        draw.ellipse((p1[0] - r, p1[1] - r, p1[0] + r, p1[1] + r), fill=fill)
        return
    nx, ny = -dy / d, dx / d
    poly = [
        (p1[0] + nx * r1, p1[1] + ny * r1),
        (p2[0] + nx * r2, p2[1] + ny * r2),
        (p2[0] - nx * r2, p2[1] - ny * r2),
        (p1[0] - nx * r1, p1[1] - ny * r1),
    ]
    draw.polygon(poly, fill=fill)
    draw.ellipse((p1[0] - r1, p1[1] - r1, p1[0] + r1, p1[1] + r1), fill=fill)
    draw.ellipse((p2[0] - r2, p2[1] - r2, p2[0] + r2, p2[1] + r2), fill=fill)
    if outline:
        draw.line(poly + [poly[0]], fill=outline, width=2)


def draw_muscle_glow_segment(
    base_draw: ImageDraw.ImageDraw,
    glow_draw: ImageDraw.ImageDraw,
    p1: tuple[float, float],
    p2: tuple[float, float],
    thickness: float,
    intensity: float,
) -> None:
    """Draw neon-lime muscle highlight belly + bloom on glow buffer."""
    intensity = clamp(intensity)
    if intensity <= 0.14:
        return
    mid_a = lerp_pt(p1, p2, 0.18)
    mid_b = lerp_pt(p1, p2, 0.82)
    col = mix_color(LIME_DIM, LIME, 0.30 + 0.70 * intensity)
    capsule(base_draw, mid_a, mid_b, thickness * 0.86, thickness * 0.76, fill=col)
    core_a = lerp_pt(p1, p2, 0.28)
    core_b = lerp_pt(p1, p2, 0.68)
    capsule(base_draw, core_a, core_b, thickness * 0.28, thickness * 0.22, fill=mix_color(LIME, LIME_BRIGHT, 0.55))
    gs = 0.25
    capsule(
        glow_draw,
        (mid_a[0] * gs, mid_a[1] * gs),
        (mid_b[0] * gs, mid_b[1] * gs),
        thickness * 1.0 * gs,
        thickness * 0.9 * gs,
        fill=mix_color((0, 0, 0), (140, 180, 28), intensity),
    )


def draw_muscle_glow_oval(
    base_draw: ImageDraw.ImageDraw,
    glow_draw: ImageDraw.ImageDraw,
    center: tuple[float, float],
    rx: float,
    ry: float,
    intensity: float,
) -> None:
    intensity = clamp(intensity)
    if intensity <= 0.14:
        return
    col = mix_color(LIME_DIM, LIME, 0.30 + 0.70 * intensity)
    x, y = center
    base_draw.ellipse((x - rx, y - ry, x + rx, y + ry), fill=col)
    base_draw.ellipse((x - rx * 0.38, y - ry * 0.38, x + rx * 0.38, y + ry * 0.38), fill=mix_color(LIME, LIME_BRIGHT, 0.55))
    gs = 0.25
    glow_draw.ellipse(
        ((x - rx * 1.1) * gs, (y - ry * 1.1) * gs, (x + rx * 1.1) * gs, (y + ry * 1.1) * gs),
        fill=mix_color((0, 0, 0), (140, 180, 28), intensity),
    )


def draw_head(
    draw: ImageDraw.ImageDraw,
    neck: tuple[float, float],
    shoulder: tuple[float, float],
    facing: int = 1,
    angle_deg: float | None = None,
    head_r: float = 28,
) -> None:
    if angle_deg is None:
        vx = neck[0] - shoulder[0]
        vy = neck[1] - shoulder[1]
        d = max(1e-3, math.hypot(vx, vy))
        ux, uy = vx / d, vy / d
    else:
        rad = math.radians(angle_deg)
        ux, uy = math.cos(rad), math.sin(rad)
    capsule(draw, shoulder, (shoulder[0] + ux * 28, shoulder[1] + uy * 28), 11, 10, fill=SKIN_NEAR)
    hx = shoulder[0] + ux * 50
    hy = shoulder[1] + uy * 50
    draw.ellipse((hx - head_r, hy - head_r, hx + head_r, hy + head_r), fill=SKIN_NEAR)
    # Subtle 3D rim light on forehead
    px, py = -uy * facing, ux * facing
    rx = hx + ux * head_r * 0.35 + px * head_r * 0.15
    ry = hy + uy * head_r * 0.35 + py * head_r * 0.15
    draw.ellipse((rx - 9, ry - 9, rx + 9, ry + 9), fill=(182, 192, 204))
    # Subtle athletic headband / face orientation bar
    if facing != 0:
        bx = hx + facing * head_r * 0.52
        by = hy - 2
        draw.ellipse((bx - 6, by - 4, bx + 6, by + 4), fill=(52, 60, 72))


def draw_shoe(
    draw: ImageDraw.ImageDraw,
    ankle: tuple[float, float],
    facing: int = 1,
    angle_rad: float = 0.0,
    far: bool = False,
) -> None:
    col = SHOE_FAR if far else SHOE_NEAR
    sole = (64, 72, 82) if far else (200, 241, 53)
    dx = math.cos(angle_rad) * 32 * facing
    dy = math.sin(angle_rad) * 32
    heel = (ankle[0] - dx * 0.28, ankle[1] - dy * 0.28 + 10)
    toe = (ankle[0] + dx * 0.92, ankle[1] + dy * 0.92 + 10)
    capsule(draw, heel, toe, 12, 9, fill=col)
    draw.line(
        [(heel[0], heel[1] + 9), (toe[0], toe[1] + 8)],
        fill=sole,
        width=5,
    )


def draw_barbell_plate(
    draw: ImageDraw.ImageDraw,
    cx: float,
    cy: float,
    radius: float = 48,
    accent: bool = True,
) -> None:
    draw.ellipse((cx - radius, cy - radius, cx + radius, cy + radius), fill=PLATE_DARK, outline=PLATE_EDGE, width=5)
    if accent:
        inner = radius * 0.72
        draw.ellipse((cx - inner, cy - inner, cx + inner, cy + inner), outline=LIME_DIM, width=3)
    hub = radius * 0.22
    draw.ellipse((cx - hub, cy - hub, cx + hub, cy + hub), fill=METAL_LIGHT)


def draw_dumbbell(
    draw: ImageDraw.ImageDraw,
    cx: float,
    cy: float,
    angle_rad: float = 0.0,
    size: float = 18,
    far: bool = False,
) -> None:
    c_hex = (44, 52, 62) if far else (26, 32, 40)
    c_rim = (72, 82, 94) if far else METAL_MID
    c_bar = METAL_MID if far else METAL_LIGHT
    ux, uy = math.cos(angle_rad), math.sin(angle_rad)
    p1 = (cx - ux * size, cy - uy * size)
    p2 = (cx + ux * size, cy + uy * size)
    capsule(draw, p1, p2, 5, 5, fill=c_bar)
    for px, py in (p1, p2):
        r = size * 0.68
        draw.ellipse((px - r, py - r, px + r, py + r), fill=c_hex, outline=c_rim, width=3)
        draw.ellipse((px - r * 0.35, py - r * 0.35, px + r * 0.35, py + r * 0.35), fill=LIME_DIM if not far else (58, 66, 74))


def draw_limb_pair(
    draw: ImageDraw.ImageDraw,
    glow: ImageDraw.ImageDraw,
    root: tuple[float, float],
    mid: tuple[float, float],
    end: tuple[float, float],
    r_root: float,
    r_mid: float,
    r_end: float,
    upper_col: tuple[int, int, int],
    lower_col: tuple[int, int, int],
    upper_glow: float = 0.0,
    lower_glow: float = 0.0,
    is_leg: bool = False,
) -> None:
    capsule(draw, root, mid, r_root, r_mid, fill=upper_col)
    if upper_glow > 0.05:
        draw_muscle_glow_segment(draw, glow, root, mid, r_root * (0.72 if is_leg else 0.68), upper_glow)
    capsule(draw, mid, end, r_mid * 0.96, r_end, fill=lower_col)
    if lower_glow > 0.05:
        draw_muscle_glow_segment(draw, glow, mid, end, r_mid * 0.62, lower_glow)


def draw_torso_side(
    draw: ImageDraw.ImageDraw,
    glow: ImageDraw.ImageDraw,
    hip: tuple[float, float],
    shoulder: tuple[float, float],
    chest_g: float = 0.0,
    back_g: float = 0.0,
    core_g: float = 0.0,
    glute_g: float = 0.0,
    facing: int = 1,
) -> None:
    # Shorts base at hip
    draw.ellipse((hip[0] - 28, hip[1] - 26, hip[0] + 28, hip[1] + 26), fill=SHORT_NEAR)
    # Shirt torso capsule
    capsule(draw, hip, shoulder, 25, 31, fill=SHIRT_NEAR, outline=(62, 72, 86))
    # Subtle chest/back directional vectors
    vx, vy = shoulder[0] - hip[0], shoulder[1] - hip[1]
    d = max(1e-3, math.hypot(vx, vy))
    ux, uy = vx / d, vy / d
    fx, fy = uy * facing, -ux * facing  # forward perpendicular (chest side)
    # Normalize forward to point roughly toward `facing` when torso is vertical
    if facing != 0 and fx * facing < 0:
        fx, fy = -fx, -fy
    chest_pt = (hip[0] + ux * d * 0.72 + fx * 15, hip[1] + uy * d * 0.72 + fy * 15)
    back_pt = (hip[0] + ux * d * 0.65 - fx * 15, hip[1] + uy * d * 0.65 - fy * 15)
    core_pt = (hip[0] + ux * d * 0.34 + fx * 11, hip[1] + uy * d * 0.34 + fy * 11)
    glute_pt = (hip[0] - fx * 15 - ux * 6, hip[1] - fy * 15 - uy * 6)
    if chest_g > 0.05:
        draw_muscle_glow_oval(draw, glow, chest_pt, 18, 16, chest_g)
    if back_g > 0.05:
        draw_muscle_glow_segment(
            draw,
            glow,
            (hip[0] + ux * d * 0.28 - fx * 12, hip[1] + uy * d * 0.28 - fy * 12),
            (hip[0] + ux * d * 0.85 - fx * 13, hip[1] + uy * d * 0.85 - fy * 13),
            13,
            back_g,
        )
    if core_g > 0.05:
        draw_muscle_glow_oval(draw, glow, core_pt, 12, 22, core_g)
    if glute_g > 0.05:
        draw_muscle_glow_oval(draw, glow, glute_pt, 18, 17, glute_g)


def draw_mat(draw: ImageDraw.ImageDraw, x1: float, x2: float, y: float) -> None:
    poly = [(x1 + 26, y - 10), (x2 - 26, y - 10), (x2, y + 12), (x1, y + 12)]
    draw.polygon(poly, fill=MAT_COLOR, outline=(56, 68, 76))
    draw.line([(x1 + 16, y + 9), (x2 - 16, y + 9)], fill=LIME_DIM, width=3)


def draw_floor_shadow(draw: ImageDraw.ImageDraw, cx: float, cy: float, rx: float, ry: float = 16) -> None:
    draw.ellipse((cx - rx, cy - ry, cx + rx, cy + ry), fill=(8, 11, 14))
    draw.ellipse((cx - rx * 0.72, cy - ry * 0.68, cx + rx * 0.72, cy + ry * 0.68), fill=(26, 36, 16))


def draw_rack_bg(draw: ImageDraw.ImageDraw, x_left: float, x_right: float, floor_y: float, top_y: float = 135) -> None:
    # Vertical uprights
    for ux in (x_left, x_right):
        draw.rectangle((ux - 10, top_y, ux + 10, floor_y), fill=METAL_DARK, outline=METAL_MID, width=2)
        for ry in range(int(top_y + 35), int(floor_y - 30), 34):
            draw.ellipse((ux - 3, ry - 3, ux + 3, ry + 3), fill=(18, 22, 28))
    # Crossbar & base
    draw.rectangle((x_left - 12, top_y, x_right + 12, top_y + 14), fill=METAL_DARK)
    draw.line([(x_left - 35, floor_y - 6), (x_right + 35, floor_y - 6)], fill=METAL_DARK, width=14)


def draw_bench(draw: ImageDraw.ImageDraw, x1: float, x2: float, y: float, incline_deg: float = 0.0, floor_y: float = 610) -> tuple[float, float]:
    """Draw flat or incline bench. Returns (pivot_x, pivot_y)."""
    # Steel legs
    draw.line([(x1 + 52, y + 18), (x1 + 52, floor_y)], fill=METAL_DARK, width=16)
    draw.line([(x2 - 58, y + 18), (x2 - 58, floor_y)], fill=METAL_DARK, width=16)
    draw.line([(x1 + 26, floor_y - 6), (x2 - 26, floor_y - 6)], fill=METAL_DARK, width=12)
    # Seat cushion
    seat_x2 = x1 + 110
    draw.rounded_rectangle((x1, y - 10, seat_x2, y + 14), radius=8, fill=(36, 42, 50), outline=METAL_MID, width=2)
    # Backrest
    rad = math.radians(-incline_deg)
    blen = (x2 - seat_x2) - 8
    bx2 = seat_x2 + math.cos(rad) * blen
    by2 = y + math.sin(rad) * blen
    capsule(draw, (seat_x2 + 6, y + 2), (bx2, by2), 14, 14, fill=(36, 42, 50), outline=METAL_MID)
    return (seat_x2 + 6, y + 2)


def draw_cable_tower(draw: ImageDraw.ImageDraw, x: float, floor_y: float, top_y: float = 115) -> None:
    draw.rectangle((x - 36, top_y, x + 36, floor_y), fill=(26, 32, 40), outline=METAL_DARK, width=3)
    # Weight stack plates
    for wy in range(int(top_y + 165), int(floor_y - 25), 22):
        draw.rectangle((x - 24, wy, x + 24, wy + 14), fill=PLATE_EDGE)
    # Upright guide rail
    draw.line([(x + 36, top_y + 10), (x + 36, floor_y)], fill=METAL_MID, width=8)
    draw.ellipse((x + 28, top_y + 6, x + 52, top_y + 30), fill=METAL_LIGHT, outline=METAL_DARK, width=3)


def make_background() -> Image.Image:
    bg = Image.new("RGB", (W, H), BG_TOP)
    draw = ImageDraw.Draw(bg)
    # Vertical gradient
    for y in range(H):
        t = y / H
        col = mix_color(BG_TOP, BG_BOT, t ** 1.35)
        draw.line([(0, y), (W, y)], fill=col)

    # Subtle ambient lime halo behind floor center
    halo = Image.new("RGB", (W // 4, H // 4), (0, 0, 0))
    hd = ImageDraw.Draw(halo)
    hd.ellipse((55, 85, 190, 175), fill=(36, 48, 14))
    halo = halo.filter(ImageFilter.GaussianBlur(radius=22)).resize((W, H), Image.Resampling.BILINEAR)
    bg = ImageChops.add(bg, halo)

    # Gym floor horizon + subtle perspective grid
    draw = ImageDraw.Draw(bg)
    floor_y = 610
    draw.rectangle((0, floor_y, W, H), fill=(15, 19, 24))
    draw.line([(0, floor_y), (W, floor_y)], fill=(44, 54, 48), width=2)
    for gx in range(-180, W + 220, 95):
        draw.line([(W // 2 + (gx - W // 2) * 0.45, floor_y), (gx, H)], fill=(23, 29, 34), width=2)
    for gy in (636, 668, 704):
        draw.line([(0, gy), (W, gy)], fill=(22, 28, 32), width=2)
    return bg


BASE_BG = make_background()


@dataclass(frozen=True)
class ExerciseSpec:
    code: str
    muscle: str
    kind: str
    subtitle_vi: str
    thumb_phase: float = 0.50


# Exact 35 seeded codes matching backend/SmartFitness.Infra/Persistence/CoreCatalogSeeder.cs
EXERCISES: list[ExerciseSpec] = [
    # Chân (6)
    ExerciseSpec("EX-BB-SQUAT", "Legs", "bb_squat", "Chân · Squat thanh đòn", 0.50),
    ExerciseSpec("EX-FRONT-SQUAT", "Legs", "front_squat", "Chân · Squat phía trước", 0.50),
    ExerciseSpec("EX-LEG-PRESS", "Legs", "leg_press", "Chân · Đạp chân 45°", 0.50),
    ExerciseSpec("EX-SMITH-LUNGE", "Legs", "smith_lunge", "Chân · Chùng chân Smith", 0.50),
    ExerciseSpec("EX-LEG-CURL", "Legs", "leg_curl", "Chân · Móc đùi sau", 0.50),
    ExerciseSpec("EX-RDL-DB", "Legs", "rdl_db", "Chân · Romanian Deadlift", 0.50),
    # Ngực (5)
    ExerciseSpec("EX-BB-BENCH", "Chest", "bb_bench", "Ngực · Đẩy ngực thanh đòn", 0.50),
    ExerciseSpec("EX-DB-INCLINE", "Chest", "db_incline", "Ngực · Đẩy ngực trên dốc", 0.45),
    ExerciseSpec("EX-PEC-FLY", "Chest", "pec_fly", "Ngực · Ép ngực máy", 0.50),
    ExerciseSpec("EX-CABLE-FLY", "Chest", "cable_fly", "Ngực · Ép ngực kéo cáp", 0.50),
    ExerciseSpec("EX-PUSHUP", "Chest", "pushup", "Ngực · Hít đất cơ bản", 0.50),
    # Lưng (5)
    ExerciseSpec("EX-LAT-PULLDOWN", "Back", "lat_pulldown", "Lưng · Kéo xô rộng tay", 0.50),
    ExerciseSpec("EX-SEATED-ROW", "Back", "seated_row", "Lưng · Kéo lưng ngồi cáp", 0.50),
    ExerciseSpec("EX-CONV-DEADLIFT", "Back", "deadlift", "Lưng · Deadlift truyền thống", 0.50),
    ExerciseSpec("EX-DB-ROW", "Back", "db_row", "Lưng · Chèo tạ đơn 1 tay", 0.50),
    ExerciseSpec("EX-SUPERMAN", "Back", "superman", "Lưng · Nâng thân lưng dưới", 0.50),
    # Vai (4)
    ExerciseSpec("EX-MACHINE-OHP", "Shoulders", "machine_ohp", "Vai · Đẩy vai trên máy", 0.50),
    ExerciseSpec("EX-BB-OHP", "Shoulders", "bb_ohp", "Vai · Đẩy vai đứng thanh đòn", 0.50),
    ExerciseSpec("EX-DB-LATERAL", "Shoulders", "db_lateral", "Vai · Bay vai ngang tạ đơn", 0.50),
    ExerciseSpec("EX-CABLE-FACEPULL", "Shoulders", "facepull", "Vai · Kéo cáp về mặt", 0.50),
    # Tay (4)
    ExerciseSpec("EX-DB-CURL", "Arms", "db_curl", "Tay · Cuốn tay trước", 0.50),
    ExerciseSpec("EX-CABLE-PUSHDOWN", "Arms", "cable_pushdown", "Tay · Đẩy cáp tay sau", 0.50),
    ExerciseSpec("EX-HAMMER-CURL", "Arms", "hammer_curl", "Tay · Cuốn búa tay trước", 0.50),
    ExerciseSpec("EX-SMITH-CLOSE-GRIP", "Arms", "smith_close_grip", "Tay · Đẩy hẹp tay Smith", 0.50),
    # Core (4)
    ExerciseSpec("EX-PLANK", "Core", "plank", "Core · Plank cẳng tay", 0.50),
    ExerciseSpec("EX-CABLE-CRUNCH", "Core", "cable_crunch", "Core · Gập bụng kéo cáp", 0.50),
    ExerciseSpec("EX-DEAD-BUG", "Core", "dead_bug", "Core · Chết bọ kiểm soát", 0.50),
    ExerciseSpec("EX-SIDE-PLANK", "Core", "side_plank", "Core · Plank nghiêng", 0.50),
    # Cardio (4)
    ExerciseSpec("EX-TREAD-WALK", "Cardio", "tread_walk", "Cardio · Đi bộ dốc", 0.35),
    ExerciseSpec("EX-TREAD-HIIT", "Cardio", "tread_hiit", "Cardio · Chạy biến tốc", 0.35),
    ExerciseSpec("EX-BIKE-ENDURANCE", "Cardio", "bike", "Cardio · Đạp xe bền", 0.25),
    ExerciseSpec("EX-OLDMILL-JOG", "Cardio", "oldmill_jog", "Cardio · Chạy bộ cơ", 0.35),
    # Toàn thân (3)
    ExerciseSpec("EX-BURPEE", "FullBody", "burpee", "Toàn thân · Burpee", 0.52),
    ExerciseSpec("EX-BW-SQUAT-HOLD", "FullBody", "bw_squat", "Toàn thân · Squat tay không", 0.50),
    ExerciseSpec("EX-GOOD-MORNING", "FullBody", "good_morning", "Toàn thân · Gập hông tạ đòn", 0.50),
]


def phase_wave(t: float) -> float:
    """Smooth 0 -> 1 -> 0 periodic curve for exercise rep."""
    return 0.5 - 0.5 * math.cos(2.0 * math.pi * t)


def phase_label_vi(kind: str, t: float) -> str:
    if kind in ("plank", "side_plank"):
        return "GIỮ CƠ & THỞ ĐỀU"
    if kind in ("tread_walk", "tread_hiit", "bike", "oldmill_jog"):
        return "DUY TRÌ NHỊP"
    if kind == "burpee":
        if t < 0.28:
            return "HẠ NGƯỜI"
        if t < 0.58:
            return "BẬT PLANK"
        if t < 0.80:
            return "THU CHÂN"
        return "BẬT NHẢY"
    if t < 0.42:
        return "HẠ CHẬM"
    if t < 0.58:
        return "GIỮ CƠ"
    return "PHÁT LỰC"


def render_exercise_scene(
    spec: ExerciseSpec,
    draw: ImageDraw.ImageDraw,
    glow: ImageDraw.ImageDraw,
    t: float,
) -> None:
    p = phase_wave(t)  # 0..1..0
    floor_y = 610
    cx = W // 2
    kind = spec.kind

    # ---------------- SQUAT & LUNGE FAMILY ----------------
    if kind in ("bb_squat", "front_squat", "bw_squat"):
        is_bb = kind in ("bb_squat", "front_squat")
        is_front = kind == "front_squat"
        if is_bb:
            draw_rack_bg(draw, cx - 150, cx + 110, floor_y, 130)
        draw_floor_shadow(draw, cx, floor_y + 4, 135)
        ankle = (cx - 10, floor_y - 16)
        knee = (lerp(cx - 2, cx + 62, p), lerp(floor_y - 128, floor_y - 118, p))
        hip = (lerp(cx - 18, cx - 78, p), lerp(floor_y - 245, floor_y - 135, p))
        torso_len = 135
        torso_ang = math.radians(lerp(-82, -56 if not is_front else -72, p))
        shoulder = (hip[0] + math.cos(torso_ang) * torso_len, hip[1] + math.sin(torso_ang) * torso_len)

        # Far leg
        far_ankle = (ankle[0] - 24, ankle[1] - 4)
        far_knee = (knee[0] - 22, knee[1] - 4)
        draw_limb_pair(draw, glow, hip, far_knee, far_ankle, 22, 16, 11, SHORT_FAR, SKIN_FAR, 0.25 + 0.5 * p, 0.2, True)
        draw_shoe(draw, far_ankle, 1, 0, far=True)

        # Torso & head
        draw_torso_side(draw, glow, hip, shoulder, core_g=0.45 + 0.35 * p, glute_g=0.35 + 0.65 * p, back_g=0.25 if is_bb else 0.0)
        draw_head(draw, shoulder, shoulder, 1, math.degrees(torso_ang) + 8)

        # Near leg (Quads bright lime glow!)
        draw_limb_pair(draw, glow, hip, knee, ankle, 26, 19, 12, SKIN_NEAR, SKIN_NEAR, 0.35 + 0.65 * p, 0.25 + 0.45 * p, True)
        draw_shoe(draw, ankle, 1, 0)

        if is_bb:
            bar_pos = (shoulder[0] + (32 if is_front else -14), shoulder[1] - (10 if is_front else 14))
            elbow = (bar_pos[0] + (62 if is_front else 12), bar_pos[1] + (10 if is_front else 58))
            draw_limb_pair(draw, glow, shoulder, elbow, bar_pos, 15, 12, 10, SKIN_NEAR, SKIN_NEAR, 0.2)
            # Olympic bar + plate
            draw.line([(bar_pos[0] - 120, bar_pos[1]), (bar_pos[0] + 120, bar_pos[1])], fill=METAL_LIGHT, width=9)
            draw_barbell_plate(draw, bar_pos[0] - 12, bar_pos[1], 48)
        else:
            # Bodyweight squat arms forward for counterbalance
            hand = (shoulder[0] + lerp(65, 125, p), shoulder[1] + lerp(60, 12, p))
            elbow = lerp_pt(shoulder, hand, 0.52)
            draw_limb_pair(draw, glow, shoulder, elbow, hand, 15, 12, 9, SKIN_NEAR, SKIN_NEAR, 0.15)
        return

    if kind == "smith_lunge":
        draw_rack_bg(draw, cx - 155, cx + 155, floor_y, 120)
        draw.line([(cx - 10, 130), (cx - 10, floor_y)], fill=METAL_LIGHT, width=8)
        draw_floor_shadow(draw, cx, floor_y + 4, 165)
        front_ankle = (cx + 76, floor_y - 16)
        back_ankle = (cx - 98, floor_y - 26)
        hip = (cx - 10, lerp(floor_y - 235, floor_y - 140, p))
        shoulder = (hip[0] + lerp(6, 14, p), hip[1] - 132)
        f_knee, _ = solve_ik_2bone(hip, front_ankle, 122, 118, bend_dir=-1)
        b_knee, _ = solve_ik_2bone(hip, back_ankle, 122, 118, bend_dir=-1)
        draw_limb_pair(draw, glow, hip, b_knee, back_ankle, 22, 16, 11, SHORT_FAR, SKIN_FAR, 0.3 + 0.55 * p, 0.2, True)
        draw_shoe(draw, back_ankle, 1, 0.45, far=True)
        draw_torso_side(draw, glow, hip, shoulder, core_g=0.35 + 0.3 * p, glute_g=0.35 + 0.65 * p)
        draw_head(draw, shoulder, shoulder, 1, -84)
        draw_limb_pair(draw, glow, hip, f_knee, front_ankle, 26, 19, 12, SKIN_NEAR, SKIN_NEAR, 0.4 + 0.6 * p, 0.3 + 0.4 * p, True)
        draw_shoe(draw, front_ankle, 1, 0)
        bar = (shoulder[0] - 10, shoulder[1] - 12)
        draw_limb_pair(draw, glow, shoulder, (bar[0] + 10, bar[1] + 54), bar, 14, 11, 9, SKIN_NEAR, SKIN_NEAR)
        draw_barbell_plate(draw, bar[0], bar[1], 44)
        return

    if kind == "leg_press":
        draw_floor_shadow(draw, cx, floor_y + 4, 210)
        # Angled rail 45°
        draw.line([(cx - 40, floor_y - 90), (cx + 225, 165)], fill=METAL_DARK, width=28)
        draw.line([(cx - 32, floor_y - 90), (cx + 230, 172)], fill=METAL_MID, width=6)
        # Seat backrest angled backward
        hip = (cx - 125, floor_y - 125)
        draw.line([(hip[0] - 115, hip[1] - 105), (hip[0] + 35, hip[1] + 22)], fill=(36, 42, 50), width=28)
        draw.line([(hip[0] - 40, hip[1] - 20), (hip[0] - 40, floor_y)], fill=METAL_DARK, width=18)
        shoulder = (hip[0] - 92, hip[1] - 102)
        draw_torso_side(draw, glow, hip, shoulder, core_g=0.3 + 0.25 * p)
        draw_head(draw, shoulder, shoulder, 1, -130)
        # Moving sled footplate (tucked at p=1, extended at p=0)
        plate_dist = lerp(198, 128, p)
        ang = math.radians(-42)
        foot = (hip[0] + math.cos(ang) * plate_dist, hip[1] + math.sin(ang) * plate_dist)
        knee, ankle = solve_ik_2bone(hip, foot, 118, 112, bend_dir=-1)
        draw_limb_pair(draw, glow, hip, knee, ankle, 26, 20, 12, SKIN_NEAR, SKIN_NEAR, 0.35 + 0.65 * p, 0.2 + 0.3 * p, True)
        draw_shoe(draw, ankle, 1, -0.75)
        # Footplate & weight plates moving along rail
        px, py = foot[0] + 26, foot[1] - 22
        draw.line([(px - 36, py - 42), (px + 36, py + 42)], fill=METAL_LIGHT, width=14)
        draw_barbell_plate(draw, px + 36, py - 12, 46)
        return

    if kind == "leg_curl":
        draw_floor_shadow(draw, cx, floor_y + 4, 210)
        # Bench pad horizontal
        by = floor_y - 165
        draw.line([(cx - 190, by + 16), (cx - 190, floor_y)], fill=METAL_DARK, width=16)
        draw.line([(cx + 150, by + 16), (cx + 150, floor_y)], fill=METAL_DARK, width=16)
        draw.rounded_rectangle((cx - 210, by - 12, cx + 125, by + 22), radius=10, fill=(36, 42, 50), outline=METAL_MID, width=2)
        hip = (cx + 25, by - 18)
        shoulder = (cx - 135, by - 26)
        knee = (cx + 135, by - 14)
        curl_ang = math.radians(lerp(8, -108, p))
        ankle = (knee[0] + math.cos(curl_ang) * 116, knee[1] + math.sin(curl_ang) * 116)
        draw_torso_side(draw, glow, hip, shoulder, core_g=0.2, glute_g=0.3 + 0.4 * p, facing=-1)
        draw_head(draw, shoulder, shoulder, 1, -172)
        draw_limb_pair(draw, glow, shoulder, (shoulder[0] - 25, by + 40), (shoulder[0] + 28, by + 62), 14, 11, 9, SKIN_NEAR, SKIN_NEAR)
        # Thigh + curling shin (Hamstrings neon glow!)
        draw_limb_pair(draw, glow, hip, knee, ankle, 26, 20, 12, SKIN_NEAR, SKIN_NEAR, 0.35 + 0.65 * p, 0.25 + 0.55 * p, True)
        draw_shoe(draw, ankle, -1, curl_ang)
        # Lever arm & roller pad
        draw.line([knee, ankle], fill=METAL_MID, width=7)
        draw.ellipse((ankle[0] - 18, ankle[1] - 18, ankle[0] + 18, ankle[1] + 18), fill=(36, 44, 52), outline=LIME_DIM, width=4)
        return

    if kind in ("rdl_db", "deadlift", "good_morning"):
        is_dl = kind == "deadlift"
        is_gm = kind == "good_morning"
        draw_floor_shadow(draw, cx, floor_y + 4, 145)
        ankle = (cx - 8, floor_y - 16)
        knee = (lerp(cx, cx + (38 if is_dl else -2), p), lerp(floor_y - 130, floor_y - (118 if is_dl else 128), p))
        hip = (lerp(cx - 10, cx - (68 if is_dl else 88), p), lerp(floor_y - 246, floor_y - (180 if is_dl else 222), p))
        torso_ang = math.radians(lerp(-86, -12 if not is_dl else -26, p))
        shoulder = (hip[0] + math.cos(torso_ang) * 140, hip[1] + math.sin(torso_ang) * 140)
        draw_limb_pair(draw, glow, hip, (knee[0] - 20, knee[1] - 4), (ankle[0] - 22, ankle[1] - 4), 22, 16, 11, SHORT_FAR, SKIN_FAR, 0.3 + 0.5 * p, 0.2, True)
        draw_shoe(draw, (ankle[0] - 22, ankle[1] - 4), 1, 0, far=True)
        draw_torso_side(draw, glow, hip, shoulder, back_g=0.45 + 0.55 * p, glute_g=0.4 + 0.6 * p, core_g=0.35 + 0.35 * p)
        draw_head(draw, shoulder, shoulder, 1, math.degrees(torso_ang) + 6)
        draw_limb_pair(draw, glow, hip, knee, ankle, 26, 19, 12, SKIN_NEAR, SKIN_NEAR, 0.35 + 0.65 * p, 0.25 + 0.35 * p, True)
        draw_shoe(draw, ankle, 1, 0)
        if is_gm:
            bar = (shoulder[0] - 12, shoulder[1] - 12)
            draw_limb_pair(draw, glow, shoulder, (bar[0] + 10, bar[1] + 50), bar, 14, 11, 9, SKIN_NEAR, SKIN_NEAR)
            draw_barbell_plate(draw, bar[0], bar[1], 42)
        else:
            # Arms hang vertically holding bar / dumbbells
            hand = (shoulder[0] + lerp(16, 8, p), lerp(hip[1] + 22, floor_y - (52 if is_dl else 108), p))
            elbow = lerp_pt(shoulder, hand, 0.5)
            draw_limb_pair(draw, glow, shoulder, elbow, hand, 16, 13, 10, SKIN_NEAR, SKIN_NEAR, 0.2)
            if is_dl:
                draw_barbell_plate(draw, hand[0], hand[1], 50)
            else:
                draw_dumbbell(draw, hand[0], hand[1], 0, 20)
        return

    # ---------------- CHEST FAMILY ----------------
    if kind in ("bb_bench", "smith_close_grip"):
        is_smith = kind == "smith_close_grip"
        draw_floor_shadow(draw, cx, floor_y + 4, 215)
        if is_smith:
            draw_rack_bg(draw, cx - 150, cx + 150, floor_y, 120)
        draw_bench(draw, cx - 180, cx + 115, floor_y - 115, 0.0, floor_y)
        hip = (cx - 10, floor_y - 138)
        shoulder = (cx - 132, floor_y - 144)
        knee = (cx + 84, floor_y - 126)
        ankle = (cx + 92, floor_y - 16)
        draw_limb_pair(draw, glow, hip, knee, ankle, 24, 18, 12, SHORT_NEAR, SKIN_NEAR, 0.0, 0.0, True)
        draw_shoe(draw, ankle, 1, 0)
        draw_torso_side(draw, glow, hip, shoulder, chest_g=0.50 + 0.50 * p, facing=1)
        draw_head(draw, shoulder, shoulder, 1, 180)
        # Pressing bar vertically up/down (p=0 high, p=1 chest touch)
        bar_y = lerp(floor_y - 315, floor_y - 182, p)
        bar = (shoulder[0] + (52 if not is_smith else 48), bar_y)
        elbow, _ = solve_ik_2bone(shoulder, bar, 92, 90, bend_dir=1)
        draw_limb_pair(draw, glow, shoulder, elbow, bar, 16, 13, 10, SKIN_NEAR, SKIN_NEAR, 0.25 + (0.65 if is_smith else 0.30) * p, 0.0)
        if is_smith:
            draw.line([(bar[0], 130), (bar[0], floor_y)], fill=METAL_LIGHT, width=6)
        draw_barbell_plate(draw, bar[0], bar[1], 46)
        return

    if kind == "db_incline":
        draw_floor_shadow(draw, cx, floor_y + 4, 210)
        # Draw incline bench frame + angled backrest cleanly (no duplicate backrest)
        draw.line([(cx - 118, floor_y - 102), (cx - 118, floor_y)], fill=METAL_DARK, width=16)
        draw.line([(cx + 68, floor_y - 102), (cx + 68, floor_y)], fill=METAL_DARK, width=16)
        draw.line([(cx - 155, floor_y - 6), (cx + 100, floor_y - 6)], fill=METAL_DARK, width=12)
        hip = (cx - 18, floor_y - 125)
        shoulder = (cx - 102, floor_y - 232)
        draw.rounded_rectangle((cx - 32, floor_y - 112, cx + 68, floor_y - 88), radius=8, fill=(36, 42, 50), outline=METAL_MID, width=2)
        capsule(draw, (cx - 26, floor_y - 102), (cx - 132, floor_y - 246), 14, 14, fill=(36, 42, 50), outline=METAL_MID)
        knee = (cx + 80, floor_y - 115)
        ankle = (cx + 88, floor_y - 16)
        draw_limb_pair(draw, glow, hip, knee, ankle, 24, 18, 12, SHORT_NEAR, SKIN_NEAR, 0.15, 0.1, True)
        draw_shoe(draw, ankle, 1, 0)
        draw_torso_side(draw, glow, hip, shoulder, chest_g=0.45 + 0.55 * p, facing=1)
        draw_head(draw, shoulder, shoulder, 1, -126)
        hand = (shoulder[0] + 22, lerp(shoulder[1] - 145, shoulder[1] - 28, p))
        elbow, _ = solve_ik_2bone(shoulder, hand, 88, 86, bend_dir=1)
        draw_limb_pair(draw, glow, shoulder, elbow, hand, 16, 13, 10, SKIN_NEAR, SKIN_NEAR, 0.3 + 0.3 * p)
        draw_dumbbell(draw, hand[0], hand[1], 0, 20)
        return

    if kind in ("pec_fly", "cable_fly"):
        # Front 3/4 view so chest fly arc reads crystal clear!
        draw_floor_shadow(draw, cx, floor_y + 4, 190)
        if kind == "pec_fly":
            draw.rectangle((cx - 42, 160, cx + 42, floor_y - 120), fill=(30, 36, 44), outline=METAL_MID, width=3)
            draw.line([(cx, floor_y - 120), (cx, floor_y)], fill=METAL_DARK, width=20)
        else:
            draw_rack_bg(draw, cx - 235, cx + 235, floor_y, 130)
        hip = (cx, floor_y - (210 if kind == "pec_fly" else 245))
        shoulder_l = (cx - 46, hip[1] - 126)
        shoulder_r = (cx + 46, hip[1] - 126)
        # Legs front view
        for sx in (-28, 28):
            draw_limb_pair(draw, glow, (cx + sx * 0.7, hip[1]), (cx + sx * 1.1, floor_y - 115), (cx + sx * 1.15, floor_y - 16), 22, 16, 11, SHORT_NEAR, SKIN_NEAR, 0.1, 0.1, True)
            draw_shoe(draw, (cx + sx * 1.15, floor_y - 16), 1 if sx > 0 else -1, 0)
        # Torso front
        capsule(draw, (cx, hip[1]), (cx, hip[1] - 128), 34, 46, fill=SHIRT_NEAR, outline=(68, 78, 92))
        draw_muscle_glow_oval(draw, glow, (cx - 22, hip[1] - 96), 24, 22, 0.35 + 0.65 * p)
        draw_muscle_glow_oval(draw, glow, (cx + 22, hip[1] - 96), 24, 22, 0.35 + 0.65 * p)
        draw_head(draw, (cx, hip[1] - 130), (cx, hip[1] - 130), 0, -90, 28)
        # Arms open wide (p=0) -> hugging forward together (p=1)
        span = lerp(162, 22, p)
        hand_y = hip[1] - 92 + lerp(-12, 16, p)
        for sign, sh in ((-1, shoulder_l), (1, shoulder_r)):
            hand = (cx + sign * span, hand_y)
            elbow = (cx + sign * lerp(108, 62, p), hip[1] - 88 + lerp(-18, 22, p))
            if kind == "cable_fly":
                draw.line([(cx + sign * 235, 195), hand], fill=METAL_LIGHT, width=3)
            else:
                draw.line([(cx + sign * 35, 225), hand], fill=METAL_MID, width=9)
            draw_limb_pair(draw, glow, sh, elbow, hand, 16, 13, 10, SKIN_NEAR, SKIN_NEAR, 0.3 + 0.35 * p)
        return

    if kind == "pushup":
        draw_floor_shadow(draw, cx, floor_y + 4, 235)
        draw_mat(draw, cx - 250, cx + 250, floor_y - 2)
        ankle = (cx - 175, floor_y - 24)
        hand = (cx + 150, floor_y - 12)
        body_lift = lerp(128, 36, p)
        shoulder = (cx + 135, floor_y - 12 - body_lift)
        hip = lerp_pt(ankle, shoulder, 0.50)
        knee = lerp_pt(ankle, hip, 0.52)
        draw_limb_pair(draw, glow, hip, knee, ankle, 24, 18, 12, SHORT_NEAR, SKIN_NEAR, 0.15, 0.1, True)
        draw_shoe(draw, ankle, 1, 1.3)
        draw_torso_side(draw, glow, hip, shoulder, chest_g=0.45 + 0.55 * p, core_g=0.4 + 0.4 * p)
        draw_head(draw, shoulder, shoulder, 1, -18)
        elbow, _ = solve_ik_2bone(shoulder, hand, 80, 78, bend_dir=-1)
        draw_limb_pair(draw, glow, shoulder, elbow, hand, 16, 13, 10, SKIN_NEAR, SKIN_NEAR, 0.35 + 0.5 * p, 0.25 + 0.35 * p)
        return

    # ---------------- BACK FAMILY ----------------
    if kind == "lat_pulldown":
        draw_floor_shadow(draw, cx, floor_y + 4, 175)
        draw_cable_tower(draw, cx + 115, floor_y, 90)
        # Overhead arm reaching above the athlete's chest/shoulders with real pulley wheel
        pulley = (cx + 16, 106)
        draw.line([(cx + 115, 100), (pulley[0] - 10, 100)], fill=METAL_DARK, width=16)
        draw.line([(cx + 115, 100), (pulley[0] - 10, 100)], fill=METAL_MID, width=4)
        draw.ellipse((pulley[0] - 12, pulley[1] - 12, pulley[0] + 12, pulley[1] + 12), fill=METAL_LIGHT, outline=METAL_DARK, width=3)
        draw.line([(cx - 42, floor_y - 155), (cx - 42, floor_y)], fill=METAL_DARK, width=16)
        draw.rounded_rectangle((cx - 95, floor_y - 165, cx + 20, floor_y - 140), radius=8, fill=(36, 42, 50))
        # Thigh pad
        draw.ellipse((cx - 2, floor_y - 210, cx + 32, floor_y - 178), fill=(36, 44, 52), outline=METAL_MID, width=3)
        hip = (cx - 32, floor_y - 166)
        shoulder = (hip[0] - lerp(8, 30, p), hip[1] - 134)
        knee = (cx + 42, floor_y - 162)
        ankle = (cx + 48, floor_y - 16)
        draw_limb_pair(draw, glow, hip, knee, ankle, 24, 18, 12, SHORT_NEAR, SKIN_NEAR, 0.0, 0.0, True)
        draw_shoe(draw, ankle, 1, 0)
        draw_torso_side(draw, glow, hip, shoulder, back_g=0.45 + 0.55 * p, facing=1)
        draw_head(draw, shoulder, shoulder, 1, -98)
        # Pulldown bar moves cleanly down to clavicle height right under the pulley
        hand = (pulley[0] + lerp(6, -12, p), lerp(155, shoulder[1] + 24, p))
        draw.line([(pulley[0], pulley[1] + 8), hand], fill=METAL_LIGHT, width=4)
        draw.line([(hand[0] - 58, hand[1]), (hand[0] + 58, hand[1])], fill=METAL_LIGHT, width=9)
        elbow, _ = solve_ik_2bone(shoulder, hand, 86, 84, bend_dir=1)
        draw_limb_pair(draw, glow, shoulder, elbow, hand, 16, 13, 10, SKIN_NEAR, SKIN_NEAR, 0.28 + 0.35 * p, 0.0)
        return

    if kind == "seated_row":
        draw_floor_shadow(draw, cx, floor_y + 4, 210)
        draw_cable_tower(draw, cx + 215, floor_y, 125)
        draw.line([(cx - 115, floor_y - 125), (cx + 185, floor_y - 125)], fill=METAL_DARK, width=16)
        draw.line([(cx - 75, floor_y - 125), (cx - 75, floor_y)], fill=METAL_DARK, width=18)
        hip = (cx - 82, floor_y - 148)
        shoulder = (hip[0] + lerp(28, -22, p), hip[1] - 135)
        ankle = (cx + 148, floor_y - 146)
        knee, _ = solve_ik_2bone(hip, ankle, 118, 116, bend_dir=-1)
        draw_limb_pair(draw, glow, hip, knee, ankle, 24, 18, 12, SHORT_NEAR, SKIN_NEAR, 0.1, 0.1, True)
        draw_shoe(draw, ankle, 1, -1.2)
        draw_torso_side(draw, glow, hip, shoulder, back_g=0.45 + 0.55 * p, facing=1)
        draw_head(draw, shoulder, shoulder, 1, -85)
        hand = (lerp(cx + 108, shoulder[0] + 30, p), hip[1] - 46)
        draw.line([(cx + 215, hand[1]), hand], fill=METAL_LIGHT, width=3)
        elbow, _ = solve_ik_2bone(shoulder, hand, 86, 86, bend_dir=1)
        draw_limb_pair(draw, glow, shoulder, elbow, hand, 16, 13, 10, SKIN_NEAR, SKIN_NEAR, 0.35 + 0.45 * p)
        return

    if kind == "db_row":
        draw_floor_shadow(draw, cx, floor_y + 4, 210)
        draw_bench(draw, cx - 185, cx + 125, floor_y - 125, 0.0, floor_y)
        hip = (cx - 60, floor_y - 215)
        shoulder = (cx + 88, floor_y - 235)
        # Support knee on bench & planted foot
        draw_limb_pair(draw, glow, hip, (cx - 85, floor_y - 142), (cx - 175, floor_y - 138), 22, 16, 11, SHORT_FAR, SKIN_FAR, 0.15, 0.1, True)
        draw_limb_pair(draw, glow, hip, (cx - 28, floor_y - 110), (cx - 32, floor_y - 16), 24, 18, 12, SHORT_NEAR, SKIN_NEAR, 0.25, 0.15, True)
        draw_shoe(draw, (cx - 32, floor_y - 16), 1, 0)
        draw_torso_side(draw, glow, hip, shoulder, back_g=0.45 + 0.55 * p, facing=1)
        draw_head(draw, shoulder, shoulder, 1, -10)
        # Supporting far arm on bench
        draw_limb_pair(draw, glow, shoulder, (cx + 98, floor_y - 180), (cx + 104, floor_y - 132), 14, 11, 9, SKIN_FAR, SKIN_FAR)
        # Pulling dumbbell arm
        hand = (shoulder[0] + lerp(10, -48, p), lerp(floor_y - 82, shoulder[1] + 24, p))
        elbow, _ = solve_ik_2bone(shoulder, hand, 82, 80, bend_dir=1)
        draw_limb_pair(draw, glow, shoulder, elbow, hand, 16, 13, 10, SKIN_NEAR, SKIN_NEAR, 0.35 + 0.45 * p)
        draw_dumbbell(draw, hand[0], hand[1], 0, 20)
        return

    if kind == "superman":
        draw_floor_shadow(draw, cx, floor_y + 4, 240)
        draw_mat(draw, cx - 255, cx + 255, floor_y - 2)
        lift = lerp(6, 72, p)
        hip = (cx - 10, floor_y - 24)
        shoulder = (cx + 125, floor_y - 28 - lift)
        ankle = (cx - 185, floor_y - 22 - lift * 0.85)
        knee = lerp_pt(hip, ankle, 0.52)
        draw_limb_pair(draw, glow, hip, knee, ankle, 24, 18, 12, SHORT_NEAR, SKIN_NEAR, 0.3 + 0.55 * p, 0.15, True)
        draw_shoe(draw, ankle, -1, 0)
        draw_torso_side(draw, glow, hip, shoulder, back_g=0.45 + 0.55 * p, glute_g=0.4 + 0.6 * p, facing=1)
        draw_head(draw, shoulder, shoulder, 1, -22)
        hand = (shoulder[0] + 130, shoulder[1] - 18 - lift * 0.45)
        elbow = lerp_pt(shoulder, hand, 0.5)
        draw_limb_pair(draw, glow, shoulder, elbow, hand, 15, 12, 9, SKIN_NEAR, SKIN_NEAR, 0.2)
        return

    # ---------------- SHOULDERS FAMILY ----------------
    if kind in ("machine_ohp", "bb_ohp"):
        draw_floor_shadow(draw, cx, floor_y + 4, 150)
        if kind == "machine_ohp":
            draw.rectangle((cx - 42, 165, cx + 42, floor_y - 145), fill=(30, 36, 44), outline=METAL_MID, width=3)
            draw.line([(cx, floor_y - 145), (cx, floor_y)], fill=METAL_DARK, width=20)
            hip = (cx, floor_y - 225)
            for sx in (-28, 28):
                draw_limb_pair(draw, glow, (cx + sx * 0.7, hip[1]), (cx + sx * 1.15, floor_y - 125), (cx + sx * 1.15, floor_y - 16), 22, 16, 11, SHORT_NEAR, SKIN_NEAR, 0.1, 0.1, True)
                draw_shoe(draw, (cx + sx * 1.15, floor_y - 16), 1 if sx > 0 else -1, 0)
        else:
            hip = (cx, floor_y - 255)
            for sx in (-24, 24):
                draw_limb_pair(draw, glow, (cx + sx * 0.75, hip[1]), (cx + sx, floor_y - 125), (cx + sx * 1.1, floor_y - 16), 22, 16, 11, SHORT_NEAR, SKIN_NEAR, 0.15, 0.1, True)
                draw_shoe(draw, (cx + sx * 1.1, floor_y - 16), 1 if sx > 0 else -1, 0)
        sh_y = hip[1] - 130
        capsule(draw, (cx, hip[1]), (cx, sh_y), 34, 46, fill=SHIRT_NEAR, outline=(68, 78, 92))
        draw_muscle_glow_oval(draw, glow, (cx - 46, sh_y + 8), 20, 22, 0.45 + 0.55 * p)
        draw_muscle_glow_oval(draw, glow, (cx + 46, sh_y + 8), 20, 22, 0.45 + 0.55 * p)
        draw_head(draw, (cx, sh_y), (cx, sh_y), 0, -90, 28)
        hand_y = lerp(sh_y - 18, sh_y - 148, p)
        for sign in (-1, 1):
            sh = (cx + sign * 48, sh_y + 6)
            hand = (cx + sign * lerp(88, 62, p), hand_y)
            elbow = (cx + sign * lerp(108, 78, p), lerp(sh_y + 42, sh_y - 72, p))
            draw_limb_pair(draw, glow, sh, elbow, hand, 16, 13, 10, SKIN_NEAR, SKIN_NEAR, 0.35 + 0.45 * p)
        if kind == "bb_ohp":
            draw.line([(cx - 175, hand_y), (cx + 175, hand_y)], fill=METAL_LIGHT, width=9)
            draw_barbell_plate(draw, cx - 155, hand_y, 38)
            draw_barbell_plate(draw, cx + 155, hand_y, 38)
        else:
            for sign in (-1, 1):
                draw.line([(cx + sign * 40, 220), (cx + sign * lerp(88, 62, p), hand_y)], fill=METAL_MID, width=10)
        return

    if kind == "db_lateral":
        draw_floor_shadow(draw, cx, floor_y + 4, 150)
        hip = (cx, floor_y - 255)
        for sx in (-24, 24):
            draw_limb_pair(draw, glow, (cx + sx * 0.75, hip[1]), (cx + sx, floor_y - 125), (cx + sx * 1.1, floor_y - 16), 22, 16, 11, SHORT_NEAR, SKIN_NEAR, 0.1, 0.1, True)
            draw_shoe(draw, (cx + sx * 1.1, floor_y - 16), 1 if sx > 0 else -1, 0)
        sh_y = hip[1] - 130
        capsule(draw, (cx, hip[1]), (cx, sh_y), 34, 46, fill=SHIRT_NEAR, outline=(68, 78, 92))
        draw_muscle_glow_oval(draw, glow, (cx - 48, sh_y + 8), 22, 22, 0.4 + 0.6 * p)
        draw_muscle_glow_oval(draw, glow, (cx + 48, sh_y + 8), 22, 22, 0.4 + 0.6 * p)
        draw_head(draw, (cx, sh_y), (cx, sh_y), 0, -90, 28)
        arm_ang = math.radians(lerp(82, 2, p))
        for sign in (-1, 1):
            sh = (cx + sign * 48, sh_y + 6)
            hand = (sh[0] + sign * math.cos(arm_ang) * 145, sh[1] + math.sin(arm_ang) * 145)
            elbow = lerp_pt(sh, hand, 0.52)
            draw_limb_pair(draw, glow, sh, elbow, hand, 16, 13, 10, SKIN_NEAR, SKIN_NEAR, 0.3 + 0.4 * p)
            draw_dumbbell(draw, hand[0], hand[1], math.pi / 2 - arm_ang * sign, 18)
        return

    if kind == "facepull":
        draw_floor_shadow(draw, cx, floor_y + 4, 175)
        draw_cable_tower(draw, cx + 195, floor_y, 125)
        hip = (cx - 62, floor_y - 248)
        shoulder = (cx - 72 - lerp(0, 14, p), hip[1] - 132)
        draw_limb_pair(draw, glow, hip, (cx - 105, floor_y - 125), (cx - 120, floor_y - 16), 22, 16, 11, SHORT_FAR, SKIN_FAR, 0.15, 0.1, True)
        draw_shoe(draw, (cx - 120, floor_y - 16), 1, 0, far=True)
        draw_torso_side(draw, glow, hip, shoulder, back_g=0.35 + 0.45 * p, facing=1)
        draw_head(draw, shoulder, shoulder, 1, -86)
        draw_limb_pair(draw, glow, hip, (cx - 22, floor_y - 125), (cx - 14, floor_y - 16), 24, 18, 12, SHORT_NEAR, SKIN_NEAR, 0.15, 0.1, True)
        draw_shoe(draw, (cx - 14, floor_y - 16), 1, 0)
        draw_muscle_glow_oval(draw, glow, shoulder, 22, 22, 0.45 + 0.55 * p)
        hand = (lerp(cx + 95, shoulder[0] + 18, p), shoulder[1] - 32)
        draw.line([(cx + 195, shoulder[1] - 38), hand], fill=METAL_LIGHT, width=3)
        elbow = (lerp(cx + 10, shoulder[0] - 42, p), shoulder[1] - 18)
        draw_limb_pair(draw, glow, shoulder, elbow, hand, 16, 13, 10, SKIN_NEAR, SKIN_NEAR, 0.35 + 0.45 * p)
        return

    # ---------------- ARMS FAMILY ----------------
    if kind in ("db_curl", "hammer_curl"):
        is_hammer = kind == "hammer_curl"
        draw_floor_shadow(draw, cx, floor_y + 4, 130)
        hip = (cx - 10, floor_y - 252)
        shoulder = (cx - 12, hip[1] - 134)
        draw_limb_pair(draw, glow, hip, (cx - 24, floor_y - 125), (cx - 28, floor_y - 16), 22, 16, 11, SHORT_FAR, SKIN_FAR, 0.1, 0.05, True)
        draw_shoe(draw, (cx - 28, floor_y - 16), 1, 0, far=True)
        draw_torso_side(draw, glow, hip, shoulder, core_g=0.2)
        draw_head(draw, shoulder, shoulder, 1, -88)
        draw_limb_pair(draw, glow, hip, (cx + 2, floor_y - 125), (cx + 4, floor_y - 16), 25, 19, 12, SHORT_NEAR, SKIN_NEAR, 0.1, 0.05, True)
        draw_shoe(draw, (cx + 4, floor_y - 16), 1, 0)
        elbow = (shoulder[0] + 12, shoulder[1] + 92)
        curl_ang = math.radians(lerp(82, -58, p))
        hand = (elbow[0] + math.cos(curl_ang) * 86, elbow[1] + math.sin(curl_ang) * 86)
        draw_limb_pair(draw, glow, shoulder, elbow, hand, 18, 15, 11, SKIN_NEAR, SKIN_NEAR, 0.45 + 0.55 * p, 0.3 + 0.35 * p)
        draw_dumbbell(draw, hand[0], hand[1], math.pi / 2 if is_hammer else curl_ang, 20)
        return

    if kind == "cable_pushdown":
        draw_floor_shadow(draw, cx, floor_y + 4, 155)
        draw_cable_tower(draw, cx + 165, floor_y, 110)
        hip = (cx - 58, floor_y - 248)
        shoulder = (cx - 38, hip[1] - 130)
        draw_limb_pair(draw, glow, hip, (cx - 58, floor_y - 125), (cx - 64, floor_y - 16), 25, 19, 12, SHORT_NEAR, SKIN_NEAR, 0.1, 0.05, True)
        draw_shoe(draw, (cx - 64, floor_y - 16), 1, 0)
        draw_torso_side(draw, glow, hip, shoulder, core_g=0.25)
        draw_head(draw, shoulder, shoulder, 1, -76)
        elbow = (shoulder[0] + 18, shoulder[1] + 92)
        ang = math.radians(lerp(-18, 84, p))
        hand = (elbow[0] + math.cos(ang) * 84, elbow[1] + math.sin(ang) * 84)
        draw.line([(cx + 165, 145), hand], fill=METAL_LIGHT, width=3)
        draw_limb_pair(draw, glow, shoulder, elbow, hand, 18, 15, 11, SKIN_NEAR, SKIN_NEAR, 0.45 + 0.55 * p, 0.25 + 0.3 * p)
        return

    # ---------------- CORE FAMILY ----------------
    if kind == "plank":
        draw_floor_shadow(draw, cx, floor_y + 4, 240)
        draw_mat(draw, cx - 255, cx + 255, floor_y - 2)
        shiver = math.sin(2.0 * math.pi * t * 3.0) * 3.0
        ankle = (cx - 180, floor_y - 26)
        shoulder = (cx + 145, floor_y - 118 + shiver)
        hip = lerp_pt(ankle, shoulder, 0.50)
        knee = lerp_pt(ankle, hip, 0.52)
        draw_limb_pair(draw, glow, hip, knee, ankle, 24, 18, 12, SHORT_NEAR, SKIN_NEAR, 0.35, 0.2, True)
        draw_shoe(draw, ankle, 1, 1.35)
        draw_torso_side(draw, glow, hip, shoulder, core_g=0.65 + 0.35 * p, facing=1)
        draw_head(draw, shoulder, shoulder, 1, -12)
        elbow = (shoulder[0] - 2, floor_y - 20)
        hand = (elbow[0] + 68, floor_y - 18)
        draw_limb_pair(draw, glow, shoulder, elbow, hand, 16, 13, 10, SKIN_NEAR, SKIN_NEAR, 0.3)
        return

    if kind == "side_plank":
        draw_floor_shadow(draw, cx, floor_y + 4, 230)
        draw_mat(draw, cx - 250, cx + 250, floor_y - 2)
        lift = math.sin(2.0 * math.pi * t) * 4.0
        ankle = (cx - 175, floor_y - 22)
        shoulder = (cx + 125, floor_y - 142 + lift)
        hip = lerp_pt(ankle, shoulder, 0.48)
        knee = lerp_pt(ankle, hip, 0.5)
        draw_limb_pair(draw, glow, hip, knee, ankle, 25, 19, 12, SHORT_NEAR, SKIN_NEAR, 0.25, 0.15, True)
        draw_shoe(draw, ankle, 0, 1.57)
        capsule(draw, hip, shoulder, 26, 30, fill=SHIRT_NEAR, outline=(62, 72, 86))
        draw_muscle_glow_oval(draw, glow, lerp_pt(hip, shoulder, 0.42), 38, 18, 0.65 + 0.35 * p)
        draw_head(draw, shoulder, shoulder, 0, -24)
        elbow = (shoulder[0] + 2, floor_y - 18)
        draw_limb_pair(draw, glow, shoulder, elbow, (elbow[0] + 58, floor_y - 18), 16, 13, 10, SKIN_NEAR, SKIN_NEAR, 0.35)
        # Top arm reaching skyward
        draw_limb_pair(draw, glow, shoulder, (shoulder[0], shoulder[1] - 58), (shoulder[0], shoulder[1] - 118), 14, 11, 9, SKIN_NEAR, SKIN_NEAR, 0.15)
        return

    if kind == "cable_crunch":
        draw_floor_shadow(draw, cx, floor_y + 4, 175)
        draw_mat(draw, cx - 210, cx + 95, floor_y - 2)
        draw_cable_tower(draw, cx + 195, floor_y, 110)
        knee = (cx - 25, floor_y - 24)
        ankle = (cx - 125, floor_y - 22)
        hip = (cx - 78, floor_y - 135)
        torso_ang = math.radians(lerp(-78, -8, p))
        shoulder = (hip[0] + math.cos(torso_ang) * 136, hip[1] + math.sin(torso_ang) * 136)
        draw_limb_pair(draw, glow, hip, knee, ankle, 24, 18, 12, SHORT_NEAR, SKIN_NEAR, 0.15, 0.1, True)
        draw_shoe(draw, ankle, -1, 0)
        draw_torso_side(draw, glow, hip, shoulder, core_g=0.45 + 0.55 * p, facing=1)
        draw_head(draw, shoulder, shoulder, 1, math.degrees(torso_ang) + 8)
        hand = (shoulder[0] + 18, shoulder[1] + 12)
        draw.line([(cx + 195, 145), hand], fill=METAL_LIGHT, width=3)
        draw_limb_pair(draw, glow, shoulder, (hand[0] + 14, hand[1] + 46), hand, 15, 12, 10, SKIN_NEAR, SKIN_NEAR)
        return

    if kind == "dead_bug":
        draw_floor_shadow(draw, cx, floor_y + 4, 240)
        draw_mat(draw, cx - 255, cx + 255, floor_y - 2)
        hip = (cx - 10, floor_y - 28)
        shoulder = (cx + 125, floor_y - 34)
        draw_torso_side(draw, glow, hip, shoulder, core_g=0.6 + 0.4 * p, facing=1)
        draw_head(draw, shoulder, shoulder, 1, 2)
        # Near leg alternates between tabletop and extended
        ext = p
        knee = (lerp(hip[0] - 8, hip[0] - 115, ext), lerp(hip[1] - 96, hip[1] - 42, ext))
        ankle = (lerp(knee[0] - 82, knee[0] - 95, ext), lerp(knee[1], floor_y - 36, ext))
        draw_limb_pair(draw, glow, hip, knee, ankle, 24, 18, 12, SHORT_NEAR, SKIN_NEAR, 0.25 + 0.35 * ext, 0.15, True)
        draw_shoe(draw, ankle, 1, 1.3)
        # Opposite arm extends back overhead
        hand = (lerp(shoulder[0] + 10, shoulder[0] + 130, ext), lerp(shoulder[1] - 135, shoulder[1] - 28, ext))
        elbow = lerp_pt(shoulder, hand, 0.5)
        draw_limb_pair(draw, glow, shoulder, elbow, hand, 15, 12, 9, SKIN_NEAR, SKIN_NEAR, 0.2)
        return

    # ---------------- CARDIO FAMILY ----------------
    if kind in ("tread_walk", "tread_hiit", "oldmill_jog"):
        is_hiit = kind == "tread_hiit"
        is_walk = kind == "tread_walk"
        incline = 11.0 if is_walk else 0.0
        draw_floor_shadow(draw, cx, floor_y + 4, 215)
        # Treadmill deck
        dx1, dx2 = cx - 185, cx + 195
        dy1 = floor_y - 26
        dy2 = floor_y - 26 - incline * 4.5
        capsule(draw, (dx1, dy1), (dx2, dy2), 18, 18, fill=METAL_DARK, outline=METAL_MID)
        # Animated belt dashes
        speed = 3.0 if is_hiit else 1.5
        belt_offset = (t * speed) % 1.0
        for i in range(6):
            frac = (i + belt_offset) / 6.0
            bx = lerp(dx2 - 20, dx1 + 20, frac)
            by = lerp(dy2, dy1, frac)
            draw.ellipse((bx - 6, by - 4, bx + 6, by + 4), fill=LIME_DIM if not kind == "oldmill_jog" else METAL_MID)
        # Upright console
        draw.line([(dx2 - 36, dy2 - 8), (dx2 + 12, 225)], fill=METAL_DARK, width=20)
        draw.rounded_rectangle((dx2 - 42, 200, dx2 + 32, 252), radius=12, fill=(30, 36, 44), outline=LIME_DIM if kind != "oldmill_jog" else METAL_MID, width=3)

        stride = math.sin(2.0 * math.pi * t * (2.0 if is_hiit else 1.0))
        stride_len = 86 if is_hiit else 56
        hip = (cx - 18, floor_y - 285 - abs(stride) * (20 if is_hiit else 6) - incline * 2.2)
        shoulder = (hip[0] + (28 if is_hiit else 14), hip[1] - 128)
        f_foot = (cx + stride * stride_len, lerp(dy1, dy2, 0.5) - 18 - max(0.0, stride) * (34 if is_hiit else 12))
        b_foot = (cx - stride * stride_len, lerp(dy1, dy2, 0.5) - 18 - max(0.0, -stride) * (34 if is_hiit else 12))
        bk, _ = solve_ik_2bone(hip, b_foot, 118, 115, bend_dir=-1)
        fk, _ = solve_ik_2bone(hip, f_foot, 118, 115, bend_dir=-1)
        draw_limb_pair(draw, glow, hip, bk, b_foot, 22, 16, 11, SHORT_FAR, SKIN_FAR, 0.45, 0.35, True)
        draw_shoe(draw, b_foot, 1, 0, far=True)
        draw_torso_side(draw, glow, hip, shoulder, core_g=0.35, facing=1)
        draw_head(draw, shoulder, shoulder, 1, -78)
        draw_limb_pair(draw, glow, hip, fk, f_foot, 25, 18, 12, SKIN_NEAR, SKIN_NEAR, 0.55 + 0.45 * abs(stride), 0.45 + 0.4 * abs(stride), True)
        draw_shoe(draw, f_foot, 1, 0)
        hand = (shoulder[0] - stride * 52, shoulder[1] + 92)
        elbow = (shoulder[0] - stride * 24 - 18, shoulder[1] + 62)
        draw_limb_pair(draw, glow, shoulder, elbow, hand, 15, 12, 9, SKIN_NEAR, SKIN_NEAR, 0.25)
        return

    if kind == "bike":
        draw_floor_shadow(draw, cx, floor_y + 4, 210)
        # Spinning bike frame
        wheel_c = (cx + 125, floor_y - 98)
        draw.ellipse((wheel_c[0] - 84, wheel_c[1] - 84, wheel_c[0] + 84, wheel_c[1] + 84), fill=PLATE_DARK, outline=METAL_MID, width=10)
        draw.ellipse((wheel_c[0] - 58, wheel_c[1] - 58, wheel_c[0] + 58, wheel_c[1] + 58), outline=LIME_DIM, width=4)
        crank_c = (cx - 12, floor_y - 108)
        draw.line([(cx - 165, floor_y - 12), (cx + 165, floor_y - 12)], fill=METAL_DARK, width=18)
        draw.line([crank_c, (cx - 95, floor_y - 255)], fill=METAL_DARK, width=18)
        draw.line([crank_c, (cx + 108, floor_y - 310)], fill=METAL_DARK, width=18)
        draw.line([crank_c, wheel_c], fill=METAL_MID, width=10)
        # Saddle & handlebars
        draw.rounded_rectangle((cx - 128, floor_y - 266, cx - 58, floor_y - 246), radius=10, fill=(36, 42, 50))
        draw.line([(cx + 84, floor_y - 310), (cx + 132, floor_y - 332)], fill=METAL_LIGHT, width=12)

        ang = 2.0 * math.pi * t * 2.0
        for sp in range(4):
            sa = ang + sp * math.pi / 2.0
            draw.line([wheel_c, (wheel_c[0] + math.cos(sa) * 76, wheel_c[1] + math.sin(sa) * 76)], fill=METAL_MID, width=4)
        pedal_near = (crank_c[0] + math.cos(ang) * 44, crank_c[1] + math.sin(ang) * 44)
        pedal_far = (crank_c[0] - math.cos(ang) * 44, crank_c[1] - math.sin(ang) * 44)
        draw.line([crank_c, pedal_near], fill=METAL_LIGHT, width=7)

        hip = (cx - 88, floor_y - 275)
        shoulder = (cx + 4, floor_y - 388)
        fk, _ = solve_ik_2bone(hip, pedal_near, 114, 112, bend_dir=-1)
        bk, _ = solve_ik_2bone(hip, pedal_far, 114, 112, bend_dir=-1)
        draw_limb_pair(draw, glow, hip, bk, pedal_far, 22, 16, 11, SHORT_FAR, SKIN_FAR, 0.4, 0.3, True)
        draw_shoe(draw, pedal_far, 1, 0, far=True)
        draw_torso_side(draw, glow, hip, shoulder, core_g=0.35, facing=1)
        draw_head(draw, shoulder, shoulder, 1, -48)
        draw_limb_pair(draw, glow, hip, fk, pedal_near, 25, 18, 12, SKIN_NEAR, SKIN_NEAR, 0.65 + 0.3 * math.sin(ang), 0.55, True)
        draw_shoe(draw, pedal_near, 1, 0)
        hand = (cx + 122, floor_y - 328)
        elbow, _ = solve_ik_2bone(shoulder, hand, 78, 72, bend_dir=1)
        draw_limb_pair(draw, glow, shoulder, elbow, hand, 15, 12, 9, SKIN_NEAR, SKIN_NEAR, 0.2)
        return

    # ---------------- BURPEE ----------------
    draw_floor_shadow(draw, cx, floor_y + 4, 215)
    draw_mat(draw, cx - 245, cx + 245, floor_y - 2)
    if t < 0.30:
        u = t / 0.30
        hip = (lerp(cx, cx - 35, u), lerp(floor_y - 252, floor_y - 102, u))
        shoulder = (lerp(cx + 8, cx + 48, u), lerp(floor_y - 384, floor_y - 182, u))
        ankle = (cx - 10, floor_y - 16)
        knee, _ = solve_ik_2bone(hip, ankle, 118, 112, bend_dir=-1)
        hand = (lerp(shoulder[0] + 18, cx + 108, u), lerp(hip[1] + 10, floor_y - 14, u))
        elbow = lerp_pt(shoulder, hand, 0.5)
    elif t < 0.60:
        u = math.sin(((t - 0.30) / 0.30) * math.pi)
        ankle = (lerp(cx - 50, cx - 182, u), floor_y - 24)
        hand = (cx + 128, floor_y - 14)
        shoulder = (lerp(cx + 68, cx + 118, u), lerp(floor_y - 155, floor_y - 106, u))
        hip = lerp_pt(ankle, shoulder, 0.5)
        knee = lerp_pt(ankle, hip, 0.52)
        elbow, _ = solve_ik_2bone(shoulder, hand, 76, 74, bend_dir=-1)
    else:
        u = (t - 0.60) / 0.40
        jump = math.sin(u * math.pi) * 95
        ankle = (cx - 8, floor_y - 18 - jump)
        hip = (cx - 14, floor_y - 248 - jump)
        shoulder = (cx, floor_y - 382 - jump)
        knee = lerp_pt(hip, ankle, 0.5)
        hand = (shoulder[0] + 16, shoulder[1] - 118)
        elbow = lerp_pt(shoulder, hand, 0.5)

    draw_limb_pair(draw, glow, hip, knee, ankle, 24, 18, 12, SHORT_NEAR, SKIN_NEAR, 0.4 + 0.5 * p, 0.3 + 0.4 * p, True)
    draw_shoe(draw, ankle, 1, 0)
    draw_torso_side(draw, glow, hip, shoulder, chest_g=0.35 + 0.4 * p, core_g=0.55 + 0.4 * p, facing=1)
    draw_head(draw, shoulder, shoulder, 1, -72 if t >= 0.60 else -20)
    draw_limb_pair(draw, glow, shoulder, elbow, hand, 16, 13, 10, SKIN_NEAR, SKIN_NEAR, 0.35 + 0.4 * p)


def draw_hud(draw: ImageDraw.ImageDraw, spec: ExerciseSpec, t: float) -> None:
    # Top-left pill: Code + muscle group
    pad_x = 28
    pad_y = 24
    code_bbox = draw.textbbox((0, 0), spec.code, font=FONT_CODE)
    cw = code_bbox[2] - code_bbox[0]
    draw.rounded_rectangle((pad_x, pad_y, pad_x + cw + 38, pad_y + 48), radius=24, fill=(22, 30, 18), outline=LIME_DIM, width=2)
    draw.text((pad_x + 19, pad_y + 9), spec.code, font=FONT_CODE, fill=LIME)

    label = MUSCLE_LABELS_VI.get(spec.muscle, spec.muscle.upper())
    draw.text((pad_x + 6, pad_y + 58), label, font=FONT_LABEL, fill=(195, 206, 214))

    # Top-right pill: Phase label
    phase_txt = phase_label_vi(spec.kind, t)
    pb = draw.textbbox((0, 0), phase_txt, font=FONT_PHASE)
    pw = pb[2] - pb[0]
    rx2 = W - pad_x
    rx1 = rx2 - pw - 40
    draw.rounded_rectangle((rx1, pad_y, rx2, pad_y + 48), radius=24, fill=(24, 30, 38), outline=(66, 78, 92), width=2)
    draw.ellipse((rx1 + 14, pad_y + 19, rx1 + 24, pad_y + 29), fill=LIME)
    draw.text((rx1 + 32, pad_y + 10), phase_txt, font=FONT_PHASE, fill=(238, 245, 240))

    # Bottom subtle Vietnamese exercise title + thin lime progress track
    tb = draw.textbbox((0, 0), spec.subtitle_vi, font=FONT_LABEL)
    tw = tb[2] - tb[0]
    draw.text((W - pad_x - tw, H - 58), spec.subtitle_vi, font=FONT_LABEL, fill=(180, 192, 202))

    bar_y1 = H - 15
    bar_y2 = H - 7
    draw.rounded_rectangle((pad_x, bar_y1, W - pad_x, bar_y2), radius=4, fill=(34, 42, 50))
    fill_w = max(8, int((W - 2 * pad_x) * t))
    draw.rounded_rectangle((pad_x, bar_y1, pad_x + fill_w, bar_y2), radius=4, fill=LIME)


def render_frame(spec: ExerciseSpec, t: float) -> Image.Image:
    frame = BASE_BG.copy()
    glow = Image.new("RGB", (W // 4, H // 4), (0, 0, 0))
    draw = ImageDraw.Draw(frame)
    glow_draw = ImageDraw.Draw(glow)

    render_exercise_scene(spec, draw, glow_draw, t)

    # Composite neon-lime muscle bloom
    glow = glow.filter(ImageFilter.GaussianBlur(radius=6)).resize((W, H), Image.Resampling.BILINEAR)
    frame = ImageChops.add(frame, glow)

    hud_draw = ImageDraw.Draw(frame)
    draw_hud(hud_draw, spec, t)

    return frame.resize((OUT_W, OUT_H), Image.Resampling.LANCZOS)


def generate_one(spec: ExerciseSpec, out_dir: Path, ffmpeg_exe: str) -> tuple[int, int]:
    slug = spec.code.lower()
    mp4_path = out_dir / f"{slug}.mp4"
    jpg_path = out_dir / f"{slug}.jpg"
    thumb_frame_idx = int(round(spec.thumb_phase * (FRAMES - 1)))

    cmd = [
        ffmpeg_exe,
        "-loglevel",
        "error",
        "-f",
        "rawvideo",
        "-pix_fmt",
        "rgb24",
        "-s",
        f"{OUT_W}x{OUT_H}",
        "-r",
        str(FPS),
        "-i",
        "-",
        "-an",
        "-c:v",
        "libx264",
        "-profile:v",
        "baseline",
        "-level",
        "3.1",
        "-pix_fmt",
        "yuv420p",
        "-crf",
        "24",
        "-preset",
        "medium",
        "-movflags",
        "+faststart",
        "-y",
        str(mp4_path),
    ]

    proc = subprocess.Popen(cmd, stdin=subprocess.PIPE, stderr=subprocess.PIPE)
    assert proc.stdin is not None
    for i in range(FRAMES):
        t = i / FRAMES
        img = render_frame(spec, t)
        if i == thumb_frame_idx:
            img.save(jpg_path, format="JPEG", quality=88, optimize=True)
        proc.stdin.write(img.tobytes())
    proc.stdin.close()
    stderr = proc.stderr.read().decode("utf-8", errors="replace") if proc.stderr else ""
    ret = proc.wait()
    if ret != 0:
        raise RuntimeError(f"ffmpeg lỗi cho {spec.code}: {stderr}")

    return mp4_path.stat().st_size, jpg_path.stat().st_size


def main() -> int:
    parser = argparse.ArgumentParser(description="Generate Smart Fitness exercise demo MP4 + JPG assets")
    parser.add_argument(
        "--out-dir",
        type=Path,
        default=Path(__file__).resolve().parent.parent / "frontend" / "public" / "videos" / "exercises",
    )
    parser.add_argument("--only", type=str, default="", help="Comma-separated exercise codes to render")
    args = parser.parse_args()

    out_dir: Path = args.out_dir
    out_dir.mkdir(parents=True, exist_ok=True)
    ffmpeg_exe = imageio_ffmpeg.get_ffmpeg_exe()

    only_set = {c.strip().upper() for c in args.only.split(",") if c.strip()}
    targets = [e for e in EXERCISES if not only_set or e.code.upper() in only_set]
    if not targets:
        print("Không tìm thấy mã bài tập phù hợp.", file=sys.stderr)
        return 1

    total_mp4 = 0
    total_jpg = 0
    for idx, spec in enumerate(targets, start=1):
        mp4_sz, jpg_sz = generate_one(spec, out_dir, ffmpeg_exe)
        total_mp4 += mp4_sz
        total_jpg += jpg_sz
        print(f"[{idx:02d}/{len(targets):02d}] {spec.code:<20} mp4={mp4_sz/1024:5.1f} KB  jpg={jpg_sz/1024:4.1f} KB")

    print(
        f"Hoàn tất {len(targets)} bài tập: tổng MP4 = {total_mp4/1024:.1f} KB ({total_mp4/1024/1024:.2f} MB), "
        f"tổng JPG = {total_jpg/1024:.1f} KB."
    )
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
