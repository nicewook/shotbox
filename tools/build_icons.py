# -*- coding: utf-8 -*-
"""shotbox 아이콘 빌드.
app01(상자 뚜껑 조리개) → 32~256px, trayc01(타일+조리개) → 16·20·24px(밝은 외곽선 1px)
를 한 .ico로 묶는다. 입력 PNG는 생성 이미지라 타일 바깥이 흰색이므로 테두리에서 연결된 흰 영역을 투명으로 바꾼다.

사용: python -I -X utf8 tools/build_icons.py  (저장소 루트에서)
출력: src/ShotBox/Assets/shotbox.ico, src/ShotBox/Assets/app-512.png, tools/icon-preview.png
"""
import io, os, struct, sys
from PIL import Image, ImageDraw, ImageFilter

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
APP_SRC = os.path.join(ROOT, "docs", "icons", "app01_box-aperture.png")
TRAY_SRC = os.path.join(ROOT, "docs", "icons", "tray-color", "trayc01_tile-aperture.png")
OUT_DIR = os.path.join(ROOT, "src", "ShotBox", "Assets")
ICO = os.path.join(OUT_DIR, "shotbox.ico")
PREVIEW = os.path.join(ROOT, "tools", "icon-preview.png")

TRAY_SIZES = (16, 20, 24)
APP_SIZES = (32, 48, 64, 128, 256)


def knock_out_background(im: Image.Image, tol: int = 40) -> Image.Image:
    """테두리와 연결된 밝은 영역(흰 배경)을 투명으로. 가장자리는 1px 부드럽게."""
    im = im.convert("RGBA")
    w, h = im.size
    # 밝은 픽셀 마스크
    gray = im.convert("L")
    bright = gray.point(lambda v: 255 if v >= 255 - tol else 0)
    # 테두리에서 플러드필: 밝고 테두리와 연결된 픽셀만 배경으로 본다
    mask = Image.new("L", (w, h), 0)
    seeds = [(0, 0), (w - 1, 0), (0, h - 1), (w - 1, h - 1), (w // 2, 0), (w // 2, h - 1), (0, h // 2), (w - 1, h // 2)]
    bright_px = bright.load()
    visited = mask.load()
    stack = [s for s in seeds if bright_px[s] == 255]
    while stack:
        x, y = stack.pop()
        if visited[x, y]:
            continue
        visited[x, y] = 255
        for nx, ny in ((x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)):
            if 0 <= nx < w and 0 <= ny < h and not visited[nx, ny] and bright_px[nx, ny] == 255:
                stack.append((nx, ny))
    # 배경 마스크를 1px 확장해 타일 가장자리의 흰 테를 먹고, 부드럽게
    bg = mask.filter(ImageFilter.MaxFilter(3)).filter(ImageFilter.GaussianBlur(0.8))
    alpha = bg.point(lambda v: 255 - v)
    r, g, b, a = im.split()
    a = Image.eval(a, lambda v: v)  # 원본 알파 유지
    from PIL import ImageChops
    new_alpha = ImageChops.multiply(a, alpha)
    im.putalpha(new_alpha)
    return im


def crop_to_content(im: Image.Image, pad: float = 0.02) -> Image.Image:
    bbox = im.getbbox()
    if not bbox:
        return im
    l, t, r, b = bbox
    size = max(r - l, b - t)
    cx, cy = (l + r) // 2, (t + b) // 2
    half = int(size * (0.5 + pad))
    return im.crop((cx - half, cy - half, cx + half, cy + half))


def with_outline(im: Image.Image, color=(236, 236, 236, 255)) -> Image.Image:
    """작은 크기용: 알파를 1px 확장한 밝은 외곽선을 아래에 깐다(어두운 트레이에서 타일이 묻지 않게)."""
    a = im.split()[3]
    outline_mask = a.filter(ImageFilter.MaxFilter(3))
    outline = Image.new("RGBA", im.size, color)
    outline.putalpha(outline_mask)
    out = Image.alpha_composite(outline, im)
    return out


def resize(im: Image.Image, size: int) -> Image.Image:
    return im.resize((size, size), Image.LANCZOS)


def write_ico(entries: list[tuple[int, Image.Image]], path: str) -> None:
    """PNG 압축 항목으로 ICO를 직접 쓴다(크기별로 다른 그림을 넣기 위해)."""
    blobs = []
    for size, im in entries:
        buf = io.BytesIO()
        im.save(buf, "PNG", optimize=True)
        blobs.append((size, buf.getvalue()))
    header = struct.pack("<HHH", 0, 1, len(blobs))
    offset = 6 + 16 * len(blobs)
    dir_entries = b""
    data = b""
    for size, blob in blobs:
        s = 0 if size >= 256 else size
        dir_entries += struct.pack("<BBBBHHII", s, s, 0, 0, 1, 32, len(blob), offset + len(data))
        data += blob
    with open(path, "wb") as f:
        f.write(header + dir_entries + data)


def main() -> None:
    os.makedirs(OUT_DIR, exist_ok=True)
    app = crop_to_content(knock_out_background(Image.open(APP_SRC)))
    tray = crop_to_content(knock_out_background(Image.open(TRAY_SRC)))

    entries = []
    for s in TRAY_SIZES:
        entries.append((s, with_outline(resize(tray, s))))
    for s in APP_SIZES:
        entries.append((s, resize(app, s)))
    write_ico(entries, ICO)
    resize(app, 512).save(os.path.join(OUT_DIR, "app-512.png"))

    # 미리보기: 어두운/밝은 배경 위 각 크기
    cell = 300
    sheet = Image.new("RGBA", (len(entries) * 70 + 40, 2 * cell), (255, 255, 255, 255))
    d = ImageDraw.Draw(sheet)
    d.rectangle((0, 0, sheet.width, cell), fill=(31, 31, 31, 255))
    x = 20
    for s, im in entries:
        for row, bg_y in ((0, 20), (1, cell + 20)):
            big = im.resize((min(64, s * 2), min(64, s * 2)), Image.NEAREST) if s < 32 else im.resize((64, 64), Image.LANCZOS)
            sheet.alpha_composite(im, (x, bg_y))
            sheet.alpha_composite(big, (x, bg_y + 40))
            d.text((x, bg_y + 110), f"{s}px", fill=(200, 200, 200, 255) if row == 0 else (60, 60, 60, 255))
        x += 70
    sheet.convert("RGB").save(PREVIEW)
    print(ICO, os.path.getsize(ICO), "bytes;", len(entries), "entries;", PREVIEW)


if __name__ == "__main__":
    main()
