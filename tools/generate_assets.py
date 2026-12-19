#!/usr/bin/env python3
"""Generate NEXUS logo assets.

Design: white geometric letter N with a red diagonal on a dark background.
Outputs:
  src/Nexus/Assets/Nexus.ico          - multi-resolution app icon
  src/Nexus/Assets/Logo.png           - transparent-background mark (512px)
  src/Nexus/Assets/LogoSmall.png      - transparent mark (64px)
  src/Nexus/Assets/IconHeadphones.ico - tray: headphones device
  src/Nexus/Assets/IconSpeaker.ico    - tray: speakers device
  src/Nexus/Assets/IconAudioNeutral.ico - tray: other device
  installer/WizardSmall.bmp           - Inno Setup small wizard image (164x314)
  installer/WizardLarge.bmp           - Inno Setup large wizard image (388x558)
"""
import os
from PIL import Image, ImageDraw

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SRC_ASSETS = os.path.join(ROOT, "src", "Nexus", "Assets")
INSTALLER = os.path.join(ROOT, "installer")
os.makedirs(SRC_ASSETS, exist_ok=True)
os.makedirs(INSTALLER, exist_ok=True)

BG = (13, 13, 16, 255)        # #0D0D10
WHITE = (255, 255, 255, 255)
RED = (255, 40, 27, 255)      # #FF281B
SS = 4                        # supersampling factor


def draw_mark(size: int, background: tuple | None) -> Image.Image:
    """Draw the NEXUS mark at `size`x`size` (supersampled internally)."""
    s = size * SS
    img = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)

    if background is not None:
        d.rectangle([0, 0, s - 1, s - 1], fill=background)

    # geometry in a 100-unit box
    pad = 17.0
    span = 100.0 - 2 * pad          # 66 units
    w = span * 0.20                 # stem width, ~13.2 units
    x0, y0 = pad, pad
    x1, y1 = 100.0 - pad, 100.0 - pad

    def P(x: float, y: float) -> tuple[int, int]:
        return (int(round(x / 100.0 * s)), int(round(y / 100.0 * s)))

    # red diagonal band, flush between the stems:
    # top edge touches left stem, bottom edge touches right stem
    d.polygon([
        P(x0 + w, y0), P(x0 + 2 * w, y0),
        P(x1 - w, y1), P(x1 - 2 * w, y1),
    ], fill=RED)

    # white stems on top (crisp edges)
    d.rectangle([P(x0, y0), P(x0 + w, y1)], fill=WHITE)
    d.rectangle([P(x1 - w, y0), P(x1, y1)], fill=WHITE)

    return img.resize((size, size), Image.LANCZOS)


def tray_icon(kind: str) -> Image.Image:
    """Simple white monochrome device glyphs for the tray."""
    s = 64 * SS
    img = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    lw = max(int(s * 0.085), 3)

    if kind == "headphones":
        d.arc([int(s * 0.20), int(s * 0.20), int(s * 0.80), int(s * 0.80)],
              180, 360, fill=WHITE, width=lw)
        cw, ch = int(s * 0.15), int(s * 0.26)
        top = int(s * 0.44)
        d.rounded_rectangle([int(s * 0.185), top,
                             int(s * 0.185) + cw, top + ch],
                            radius=lw, fill=WHITE)
        d.rounded_rectangle([int(s * 0.815) - cw, top,
                             int(s * 0.815), top + ch],
                            radius=lw, fill=WHITE)
    elif kind == "speaker":
        d.polygon([
            (int(s * 0.16), int(s * 0.40)),
            (int(s * 0.36), int(s * 0.40)),
            (int(s * 0.56), int(s * 0.20)),
            (int(s * 0.56), int(s * 0.80)),
            (int(s * 0.36), int(s * 0.60)),
            (int(s * 0.16), int(s * 0.60)),
        ], fill=WHITE)
        cx, cy = int(s * 0.60), int(s * 0.50)
        for r in (int(s * 0.16), int(s * 0.28)):
            d.arc([cx - r // 3, cy - r, cx + r, cy + r],
                  -55, 55, fill=WHITE, width=lw)
    else:  # neutral
        d.rounded_rectangle([int(s * 0.22), int(s * 0.22),
                             int(s * 0.78), int(s * 0.78)],
                            radius=int(s * 0.13), outline=WHITE, width=lw)
        d.ellipse([int(s * 0.41), int(s * 0.41),
                   int(s * 0.59), int(s * 0.59)], fill=WHITE)

    return img.resize((64, 64), Image.LANCZOS)


def wizard(width: int, height: int) -> Image.Image:
    """Inno Setup wizard image: dark background with the NEXUS mark."""
    img = Image.new("RGBA", (width, height), BG)
    mark = draw_mark(min(width, height) // 2, None)
    img.alpha_composite(mark, ((width - mark.width) // 2,
                               int(height * 0.20)))
    d = ImageDraw.Draw(img)
    d.rectangle([int(width * 0.30), int(height * 0.55),
                 int(width * 0.70), int(height * 0.55) + 3], fill=RED)
    return img.convert("RGB")


def main():
    # app icon: dark square + mark, multi-resolution
    master = draw_mark(256, BG)
    master.save(os.path.join(SRC_ASSETS, "Nexus.ico"), format="ICO",
                sizes=[(16, 16), (24, 24), (32, 32), (48, 48),
                       (64, 64), (128, 128), (256, 256)])

    # transparent PNG marks
    draw_mark(512, None).save(os.path.join(SRC_ASSETS, "Logo.png"))
    draw_mark(64, None).save(os.path.join(SRC_ASSETS, "LogoSmall.png"))

    # tray device icons
    for kind, name in (("headphones", "IconHeadphones"),
                       ("speaker", "IconSpeaker"),
                       ("neutral", "IconAudioNeutral")):
        tray_icon(kind).save(os.path.join(SRC_ASSETS, name + ".ico"),
                             format="ICO",
                             sizes=[(16, 16), (24, 24), (32, 32)])

    # Inno Setup wizard images
    wizard(164, 314).save(os.path.join(INSTALLER, "WizardSmall.bmp"))
    wizard(388, 558).save(os.path.join(INSTALLER, "WizardLarge.bmp"))

    print("assets generated")


if __name__ == "__main__":
    main()
