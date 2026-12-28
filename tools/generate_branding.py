"""Generate placeholder icon (PNG + multi-res ICO) and dark boot splash screen matching FrontEnd theme."""
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

BG = "#10171F"
PANEL = "#141C26"
LINE = "#1C2631"
CAR_BLUE = "#1F2A36"
CAR_TAN = "#2C2620"
ACCENT = "#E5A93B"
ACCENT_DIM = "#8E6925"
TEXT_MAIN = "#F2F5F8"
TEXT_MUTED = "#8FA0B2"

ASSETS_DIR = Path(__file__).resolve().parent.parent / "game" / "assets"


def load_font(size: int, bold: bool = False) -> ImageFont.FreeTypeFont | ImageFont.ImageFont:
    candidates = (
        ["C:/Windows/Fonts/segoeuib.ttf", "C:/Windows/Fonts/arialbd.ttf"]
        if bold
        else ["C:/Windows/Fonts/segoeui.ttf", "C:/Windows/Fonts/arial.ttf"]
    )
    for path in candidates:
        if Path(path).exists():
            return ImageFont.truetype(path, size=size)
    return ImageFont.load_default()


def draw_icon(size: int = 512) -> Image.Image:
    """Supersampled geometric top-down car & lot emblem, crisp from 16px to 256px."""
    img = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)

    pad = 24
    radius = 84
    d.rounded_rectangle([pad, pad, size - pad, size - pad], radius=radius, fill=PANEL, outline=ACCENT, width=18)

    # Subtle inner parking bay stripes on the sides
    stripe_w = 18
    for x in (110, size - 110 - stripe_w):
        d.rounded_rectangle([x, 96, x + stripe_w, size - 96], radius=6, fill=LINE)

    # Stylized top-down vintage coupe silhouette (amber body, dark cabin/glass)
    cx = size // 2
    # Wheels protruding slightly for silhouette readability at small sizes
    for wy in (148, 326):
        for wx in (cx - 88, cx + 66):
            d.rounded_rectangle([wx, wy, wx + 22, wy + 52], radius=8, fill="#0B1016")

    # Main chassis
    d.rounded_rectangle([cx - 76, 102, cx + 76, 412], radius=38, fill=ACCENT)
    # Hood/trunk bevel line
    d.rounded_rectangle([cx - 60, 122, cx + 60, 392], radius=26, fill="#D99B2B")
    # Windshield
    d.polygon(
        [(cx - 50, 198), (cx + 50, 198), (cx + 42, 232), (cx - 42, 232)],
        fill=BG,
    )
    # Roof
    d.rounded_rectangle([cx - 44, 234, cx + 44, 306], radius=12, fill="#F3C15C")
    # Rear glass
    d.polygon(
        [(cx - 42, 308), (cx + 42, 308), (cx + 48, 336), (cx - 48, 336)],
        fill=BG,
    )
    # Headlights
    for hx in (cx - 56, cx + 32):
        d.rounded_rectangle([hx, 106, hx + 24, 118], radius=5, fill="#FFF2CC")
    # Taillights
    for hx in (cx - 56, cx + 32):
        d.rounded_rectangle([hx, 396, hx + 24, 408], radius=5, fill="#C94A38")

    return img.resize((256, 256), Image.Resampling.LANCZOS)


def draw_splash(width: int = 1280, height: int = 720) -> Image.Image:
    """Dark top-down parking-lot splash matching FrontEnd._Draw()."""
    img = Image.new("RGB", (width, height), BG)
    d = ImageDraw.Draw(img)

    # Match FrontEnd's faint top-down lot pattern
    row_idx = 0
    for y in range(40, height, 130):
        d.rectangle([0, y + 100, width, y + 104], fill=LINE)
        offset = (row_idx % 2) * 30
        col_idx = 0
        for x in range(20 + offset, width, 62):
            d.rectangle([x, y, x + 48, y + 90], outline=LINE, width=2)
            pick = (row_idx * 7 + col_idx * 3) % 5
            if pick < 3:
                d.rectangle([x + 9, y + 10, x + 39, y + 78], fill=CAR_TAN if pick == 1 else CAR_BLUE)
            col_idx += 1
        row_idx += 1

    # Framed center card
    cw, ch = 640, 260
    x0 = (width - cw) // 2
    y0 = (height - ch) // 2
    d.rounded_rectangle([x0, y0, x0 + cw, y0 + ch], radius=14, fill=PANEL, outline=LINE, width=3)
    d.rectangle([x0 + 28, y0 + 24, x0 + cw - 28, y0 + 30], fill=ACCENT)

    # Small icon emblem inside the card
    icon = draw_icon(512).resize((68, 68), Image.Resampling.LANCZOS)
    img.paste(icon, (width // 2 - 34, y0 + 48), icon)

    title_font = load_font(38, bold=True)
    sub_font = load_font(18, bold=False)
    load_font_sm = load_font(15, bold=False)

    d.text((width // 2, y0 + 148), "CAR DEALERSHIP TYCOON", fill=ACCENT, font=title_font, anchor="mm")
    d.text((width // 2, y0 + 190), "1985  ·  Used Lot to Dealer Group", fill=TEXT_MUTED, font=sub_font, anchor="mm")
    d.rectangle([x0 + 180, y0 + 220, x0 + cw - 180, y0 + 222], fill=ACCENT_DIM)
    d.text((width // 2, y0 + 240), "Loading...", fill=TEXT_MAIN, font=load_font_sm, anchor="mm")

    return img


def main() -> None:
    ASSETS_DIR.mkdir(parents=True, exist_ok=True)
    icon_256 = draw_icon(512)
    icon_png = ASSETS_DIR / "icon.png"
    icon_ico = ASSETS_DIR / "icon.ico"
    splash_png = ASSETS_DIR / "splash.png"

    icon_256.save(icon_png, format="PNG")
    icon_256.save(
        icon_ico,
        format="ICO",
        sizes=[(16, 16), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)],
    )
    draw_splash().save(splash_png, format="PNG")

    print(f"Generated {icon_png}")
    print(f"Generated {icon_ico}")
    print(f"Generated {splash_png}")


if __name__ == "__main__":
    main()
