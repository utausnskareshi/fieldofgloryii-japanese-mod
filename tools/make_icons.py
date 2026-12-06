"""Generate the original artwork used by the patch (no game assets are used).

Outputs (committed to the repository):
  assets/textures/lang_JPN.tga      main-menu language button, 2x2 states (normal, hover, down, disabled)
  assets/textures/langicon_JPN.tga  icon shown in the in-game language list
  assets/app.ico                    icon of the patch tool

Usage: python tools/make_icons.py
Requires: Pillow
"""
from pathlib import Path

from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parent.parent
SS = 4  # supersampling factor for smooth edges


def badge(size: int, state: str = "normal") -> Image.Image:
    """Round bronze-framed badge with a red sun disc."""
    big = size * SS
    im = Image.new("RGBA", (big, big), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    s = big / 64.0
    ring = {"normal": (132, 112, 84), "hover": (184, 162, 122), "down": (96, 80, 60), "disabled": (128, 128, 128)}[state]
    rim = tuple(max(0, c - 45) for c in ring)
    d.ellipse([1.5 * s, 1.5 * s, 62.5 * s, 62.5 * s], fill=rim + (255,))
    d.ellipse([3.5 * s, 3.5 * s, 60.5 * s, 60.5 * s], fill=ring + (255,))
    field = (246, 242, 230) if state != "disabled" else (196, 196, 196)
    d.ellipse([8.5 * s, 8.5 * s, 55.5 * s, 55.5 * s], fill=rim + (255,))
    d.ellipse([9.5 * s, 9.5 * s, 54.5 * s, 54.5 * s], fill=field + (255,))
    sun = (196, 18, 48) if state != "disabled" else (150, 118, 118)
    d.ellipse([20 * s, 20 * s, 44 * s, 44 * s], fill=sun + (255,))
    im = im.resize((size, size), Image.LANCZOS)
    if state == "disabled":
        im.putalpha(im.getchannel("A").point(lambda a: a * 6 // 10))
    return im


def tga_bytes(im: Image.Image) -> bytes:
    """Uncompressed 32-bit TGA (type 2), bottom-up rows, 8 alpha bits - the format the engine loaded in tests."""
    im = im.convert("RGBA")
    w, h = im.size
    header = bytes([0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, w & 255, w >> 8, h & 255, h >> 8, 32, 8])
    return header + im.transpose(Image.FLIP_TOP_BOTTOM).tobytes("raw", "BGRA")


def main() -> None:
    tex = ROOT / "assets" / "textures"
    tex.mkdir(parents=True, exist_ok=True)
    (tex / "langicon_JPN.tga").write_bytes(tga_bytes(badge(256)))
    sheet = Image.new("RGBA", (256, 256), (0, 0, 0, 0))
    for (x, y), st in zip(((0, 0), (128, 0), (0, 128), (128, 128)), ("normal", "hover", "down", "disabled")):
        sheet.paste(badge(128, st), (x, y))
    (tex / "lang_JPN.tga").write_bytes(tga_bytes(sheet))
    badge(256).save(ROOT / "assets" / "app.ico", sizes=[(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)])
    print("icons written")


if __name__ == "__main__":
    main()
