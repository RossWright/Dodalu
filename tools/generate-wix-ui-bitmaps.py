#!/usr/bin/env python3
"""WixUI banner (493x58) and dialog (493x312) bitmaps from art/logo.png."""

from pathlib import Path

from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parents[1]
LOGO = ROOT / "art" / "logo.png"
OUT = ROOT / "packaging" / "wix"
BRAND = (31, 111, 106)  # #1f6f6a — same plate as Start tiles
WHITE = (255, 255, 255)
DIALOG = (493, 312)
BANNER = (493, 58)
LEFT = 176


def fit_logo(src: Image.Image, box: int) -> Image.Image:
    src = src.convert("RGBA")
    src.thumbnail((box, box), Image.Resampling.LANCZOS)
    return src


def paste_center(dst: Image.Image, src: Image.Image, rect: tuple[int, int, int, int]) -> None:
    x0, y0, x1, y1 = rect
    dx = x0 + (x1 - x0 - src.width) // 2
    dy = y0 + (y1 - y0 - src.height) // 2
    dst.paste(src, (dx, dy), src)


def dialog_bmp(logo: Image.Image) -> Image.Image:
    img = Image.new("RGB", DIALOG, WHITE)
    draw = ImageDraw.Draw(img)
    draw.rectangle((0, 0, LEFT, DIALOG[1]), fill=BRAND)
    paste_center(img, fit_logo(logo, 132), (8, 70, LEFT - 8, 250))
    return img


def banner_bmp(logo: Image.Image) -> Image.Image:
    img = Image.new("RGB", BANNER, WHITE)
    draw = ImageDraw.Draw(img)
    draw.rectangle((BANNER[0] - 72, 0, BANNER[0], BANNER[1]), fill=BRAND)
    paste_center(img, fit_logo(logo, 46), (BANNER[0] - 68, 6, BANNER[0] - 4, BANNER[1] - 6))
    return img


def main() -> None:
    logo = Image.open(LOGO)
    OUT.mkdir(parents=True, exist_ok=True)
    dialog_bmp(logo).save(OUT / "WixUIDialog.bmp", "BMP")
    banner_bmp(logo).save(OUT / "WixUIBanner.bmp", "BMP")
    print(f"Wrote {OUT / 'WixUIDialog.bmp'}")
    print(f"Wrote {OUT / 'WixUIBanner.bmp'}")


if __name__ == "__main__":
    main()
