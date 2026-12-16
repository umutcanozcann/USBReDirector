# USBReDirector simgelerini (.ico, 16-256 px) vektörel çizimle üretir. Yazı tipi glifi kullanılmaz.
#   python tools/simge_uret.py  ->  assets/icons/*.ico + assets/icons/onizleme.png
import os, sys
from PIL import Image, ImageDraw

S = 1024  # çizim tuvali; küçük boyutlara LANCZOS ile indirilir
OUT = os.path.join(os.path.dirname(__file__), "..", "assets", "icons")
SIZES = [16, 20, 24, 32, 40, 48, 64, 128, 256]
WHITE = (255, 255, 255, 255)


def hexc(h, a=255):
    h = h.lstrip("#"); return (int(h[0:2], 16), int(h[2:4], 16), int(h[4:6], 16), a)


def base(top, bottom):
    """Yuvarlak köşeli kare, dikey hafif geçişli zemin."""
    img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    grad = Image.new("RGBA", (S, S))
    gd = ImageDraw.Draw(grad)
    t, b = hexc(top), hexc(bottom)
    for y in range(S):
        k = y / (S - 1)
        gd.line([(0, y), (S, y)], fill=tuple(int(t[i] + (b[i] - t[i]) * k) for i in range(4)))
    mask = Image.new("L", (S, S), 0)
    ImageDraw.Draw(mask).rounded_rectangle([40, 40, S - 40, S - 40], radius=220, fill=255)
    img.paste(grad, (0, 0), mask)
    # üst kenarda ince açık parıltı (Fluent kabartma hissi)
    hl = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    ImageDraw.Draw(hl).rounded_rectangle([40, 40, S - 40, S - 40], radius=220, outline=(255, 255, 255, 60), width=10)
    return Image.alpha_composite(img, hl)


def thick_line(d, pts, w, fill):
    d.line(pts, fill=fill, width=w)
    for p in pts:  # yuvarlak birleşim ve uç
        d.ellipse([p[0] - w / 2, p[1] - w / 2, p[0] + w / 2, p[1] + w / 2], fill=fill)


def usb_trident(d, cx, cy, scale, fill=WHITE):
    """Klasik USB üç dişli simgesi; (cx, cy) merkez, scale ~ 1.0 = 1024 tuvalde tam boy."""
    def P(x, y): return (cx + (x - 512) * scale, cy + (y - 512) * scale)
    w = int(54 * scale)
    thick_line(d, [P(512, 790), P(512, 290)], w, fill)                          # gövde
    d.polygon([P(512, 165), P(420, 320), P(604, 320)], fill=fill)              # üst ok
    thick_line(d, [P(512, 640), P(345, 520), P(345, 430)], w, fill)            # sol kol
    r = 62 * scale; c = P(345, 395); d.ellipse([c[0] - r, c[1] - r, c[0] + r, c[1] + r], fill=fill)
    thick_line(d, [P(512, 560), P(690, 450), P(690, 380)], w, fill)            # sağ kol
    q = 58 * scale; c = P(690, 340); d.rectangle([c[0] - q, c[1] - q, c[0] + q, c[1] + q], fill=fill)
    r = 82 * scale; c = P(512, 820); d.ellipse([c[0] - r, c[1] - r, c[0] + r, c[1] + r], fill=fill)  # taban


def badge(img, color, draw_glyph):
    """Sağ alt köşede beyaz halkalı renkli rozet."""
    d = ImageDraw.Draw(img)
    cx, cy, r = 760, 760, 200
    d.ellipse([cx - r - 26, cy - r - 26, cx + r + 26, cy + r + 26], fill=WHITE)
    d.ellipse([cx - r, cy - r, cx + r, cy + r], fill=hexc(color))
    draw_glyph(d, cx, cy)


def glyph_monitor(d, cx, cy):
    d.rounded_rectangle([cx - 110, cy - 85, cx + 110, cy + 45], radius=18, outline=WHITE, width=26)
    d.rectangle([cx - 14, cy + 45, cx + 14, cy + 85], fill=WHITE)
    d.rounded_rectangle([cx - 70, cy + 80, cx + 70, cy + 104], radius=10, fill=WHITE)


def glyph_up(d, cx, cy):
    d.polygon([(cx, cy - 115), (cx - 95, cy - 5), (cx + 95, cy - 5)], fill=WHITE)
    d.rectangle([cx - 30, cy - 20, cx + 30, cy + 105], fill=WHITE)


def glyph_lock(d, cx, cy, s=1.0, fill=WHITE):
    d.arc([cx - 150 * s, cy - 300 * s, cx + 150 * s, cy + 20 * s], 180, 360, fill=fill, width=int(62 * s))
    d.line([(cx - 150 * s + 31 * s, cy - 140 * s), (cx - 150 * s + 31 * s, cy - 40 * s)], fill=fill, width=int(62 * s))
    d.line([(cx + 150 * s - 31 * s, cy - 140 * s), (cx + 150 * s - 31 * s, cy - 40 * s)], fill=fill, width=int(62 * s))
    d.rounded_rectangle([cx - 230 * s, cy - 60 * s, cx + 230 * s, cy + 280 * s], radius=int(50 * s), fill=fill)


def glyph_globe(d, cx, cy, r, fill=WHITE, w=46):
    d.ellipse([cx - r, cy - r, cx + r, cy + r], outline=fill, width=w)
    d.ellipse([cx - r * 0.45, cy - r, cx + r * 0.45, cy + r], outline=fill, width=w)
    d.line([(cx, cy - r), (cx, cy + r)], fill=fill, width=w)
    d.line([(cx - r, cy), (cx + r, cy)], fill=fill, width=w)
    d.arc([cx - r * 0.9, cy - r * 0.75, cx + r * 0.9, cy + r * 0.05], 200, 340, fill=fill, width=w)
    d.arc([cx - r * 0.9, cy - r * 0.05, cx + r * 0.9, cy + r * 0.75], 20, 160, fill=fill, width=w)


def small_variant(img_big, simple):
    """16-32 px için ayrıntısız sürüm (rozet yok) daha okunaklı olur."""
    return simple if simple is not None else img_big


def save_ico(name, big, small=None):
    imgs = []
    for sz in SIZES:
        src = small if (small is not None and sz <= 32) else big
        imgs.append(src.resize((sz, sz), Image.LANCZOS))
    path = os.path.join(OUT, name)
    imgs[-1].save(path, format="ICO", sizes=[(s, s) for s in SIZES], append_images=imgs[:-1])
    return path


def make_app():
    img = base("#2B88D8", "#0F5FA6"); usb_trident(ImageDraw.Draw(img), 512, 512, 0.95); return img


def make_server():
    img = base("#2B88D8", "#0F5FA6"); usb_trident(ImageDraw.Draw(img), 455, 470, 0.80)
    badge(img, "#107C10", glyph_monitor); return img


def make_client():
    img = base("#1BA48A", "#0B6E5B"); usb_trident(ImageDraw.Draw(img), 455, 470, 0.80)
    badge(img, "#0F6CBD", glyph_up); return img


def make_tunnel():
    img = base("#4A5A70", "#26313F"); glyph_lock(ImageDraw.Draw(img), 512, 470, 1.0); return img


def make_upnp():
    img = base("#8A6BE0", "#5B3FB0"); glyph_globe(ImageDraw.Draw(img), 512, 512, 300); return img


def simple(top, bottom, scale=1.05):
    img = base(top, bottom); usb_trident(ImageDraw.Draw(img), 512, 512, scale); return img


if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    sets = {
        "usbredirector.ico": (make_app(), None),
        "sunucu.ico": (make_server(), simple("#2B88D8", "#0F5FA6")),
        "istemci.ico": (make_client(), simple("#1BA48A", "#0B6E5B")),
        "tunel.ico": (make_tunnel(), None),
        "upnp.ico": (make_upnp(), None),
    }
    sheet = Image.new("RGBA", (5 * 300 + 60, 300 + 140), (243, 243, 243, 255))
    for i, (name, (big, small)) in enumerate(sets.items()):
        p = save_ico(name, big, small)
        print(p)
        sheet.alpha_composite(big.resize((256, 256), Image.LANCZOS), (30 + i * 300, 20))
        for j, sz in enumerate([16, 24, 32, 48]):
            src = small if (small is not None and sz <= 32) else big
            sheet.alpha_composite(src.resize((sz, sz), Image.LANCZOS), (40 + i * 300 + j * 62, 300 + (48 - sz) // 2))
    sheet.save(os.path.join(OUT, "onizleme.png"))
    print("onizleme hazir")
