# Draws the picture stories of the Workshop gallery and the README: docs/images/scenes/<name>.png (1920x1080, four panels
# like a comic, English and Traditional Chinese), the replay of a real round (replay.png, from tools/scenes/replay.tsv and
# the rooms in tools/replay/boats/played.tsv) and the moving story breach.gif (960x540). Drawings, never gameplay: every
# picture says so (Constitution Art. 24, bylaw docs-visual Article 9). Every panel shows something this version's crew does;
# what they say are lines of CrewWorkPriorities/Texts/Lines, shortened. It writes only under docs/images/scenes/.
#
#   python tools/make-scenes.py                 everything, and docs/images/scenes/scenes.tsv
#   python tools/make-scenes.py broken-ribs     only that one (its row of the manifest)
#   python tools/make-scenes.py --frame 4.5     one moment of the moving story as tools/work/scene-frame.png
#
# Needs Python 3.9+ with Pillow and Windows' fonts. A drawing that would leave its panel or a picture over 1 MiB is an error.
import hashlib, math, os, re, sys
from PIL import ImageChops
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from drawing import *

REPO = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(REPO, 'docs', 'images', 'scenes')
SOURCES = ('tools/make-scenes.py', 'tools/drawing.py', 'tools/scenes/replay.tsv', 'tools/replay/boats/played.tsv')
LIMIT = 1024 * 1024
NOTE = 'Illustration, not gameplay｜示意圖，不是遊戲畫面'
W, H, HEAD, GAP, SLANT, STRIP = 1920, 1080, 92, 14, 14, 78
PW, PH = 946, (H - HEAD - 2 * GAP) // 2          # a panel with its slanted edge
AW, AH = PW, PH - STRIP                          # the picture in it, under the caption
FLOOR = AH - 20
DARK, TEAL, PALE = (18, 34, 50), (8, 98, 112), mix(SOFT, PAPER, .3)


# ---- the page ----

def header(p, en, zh, extra=None, over='Crew Work Priorities'):
    p.fade(0, 0, W, HEAD, (10, 32, 48), BG); p.box(22, 18, 31, HEAD - 16, fill=MINT)
    x = 48 + p.text(48, 46, en, 46, INK, True); x += 24; x += p.text(x, 48, zh, 37, MINT, True)
    if extra: tag(p, x + 34 + p.width(extra, 20, True) / 2, 49, extra, SOFT, 20)
    p.text(W - 24, 29, over, 22, SOFT, True, 'rm'); p.text(W - 24, 62, NOTE, 22, SOFT, False, 'rm')


def caption(p, time, en, zh, width=PW, inset=0):
    """The strip over a panel: when, and what happens."""
    p.box(0, 0, width, STRIP, fill=(10, 28, 42)); p.box(0, STRIP - 3, width, STRIP, fill=LINE); x = 16 + inset
    n = p.width(time, 25, True) + 26; p.box(x, 18, x + n, 58, fill=MINT, r=9); p.text(x + n / 2, 37, time, 25, BG, True, 'mm'); x += n + 16
    room_for(max(p.width(en, 27, True), p.width(zh, 26, True)) + x, width - 14, en); p.text(x, 23, en, 27, INK, True); p.text(x, 54, zh, 26, PALE, True)


def room_for(need, there, what):
    if need > there: raise SystemExit(f'make-scenes: "{what}" needs {need:.0f}, there are {there:.0f}')


def say(p, x, y, en, zh, to=None, size=27, bounds=(0, 0, AW, AH)):
    """A speech bubble with its top middle at x, y; its tail points at to. English above, Chinese below."""
    a, b = en.split('\n'), zh.split('\n'); lh = size * 1.27
    w = max([p.width(s, size, True) for s in a] + [p.width(s, size, True) for s in b]) + 38; h = lh * (len(a) + len(b)) + 24
    x = min(max(x, bounds[0] + 26 + w / 2), bounds[2] - 28 - w / 2); x0, y0, x1, y1 = x - w / 2, y, x + w / 2, y + h
    if x0 < bounds[0] + 5 or x1 > bounds[2] - 5 or y0 < bounds[1] + 4 or y1 > bounds[3] - 4: raise SystemExit(f'make-scenes: the bubble "{a[0]}" leaves its panel ({x0:.0f},{y0:.0f},{x1:.0f},{y1:.0f})')
    def shape(more, col):
        if to:
            bx = min(max(to[0], x0 + 34), x1 - 34); by = y1 - 6 if to[1] > y1 else y0 + 6; d = math.dist((bx, by), to) or 1; ux, uy = (to[0] - bx) / d, (to[1] - by) / d
            p.poly([(bx - 15 - more, by), (bx + 15 + more, by), (to[0] + ux * more * 2, to[1] + uy * more * 2)], col)
        p.box(x0 - more, y0 - more, x1 + more, y1 + more, fill=col, r=17 + more)
    shape(3.4, BG); shape(0, PAPER); cy = y + 12 + lh / 2
    for s, col in [(s, DARK) for s in a] + [(s, TEAL) for s in b]: p.text(x, cy, s, size, col, True, 'mm'); cy += lh


def sound(p, x, y, en, zh, size=46, col=FLAME, turn=-9):
    """A sound word, outlined and tilted."""
    n = int((p.width(en, size, 'black') + p.width(zh, size * .8, True) + 60) * p.k * SS); t = Image.new('L', (n, n)); u = Image.new('L', (n, n)); c = n / SS / p.k
    for pic, o in ((t, 7), (u, 0)):
        q = Pen(pic, 0, 0, p.k); w = q.width(en, size, 'black'); left = c / 2 - (w + 12 + q.width(zh, size * .8, True)) / 2
        for s, a, z, bold in ((en, left, size, 'black'), (zh, left + w + 12, size * .8, True)):
            for text, cjk in q.runs(s): q.d.text(q.px(a, c / 2), text, font=font(z * p.k, bold, cjk), fill=255, anchor='lm', stroke_width=int(o * p.k * SS / 2)); a += q.d.textlength(text, font=font(z * p.k, bold, cjk)) / SS / p.k
    cx, cy = p.px(x, y)
    for pic, f in ((t, BG), (u, col)): pic = pic.rotate(-turn, Image.BICUBIC); p.img.paste(f, (int(cx - n / 2), int(cy - n / 2)), pic)


def you(p, x, y):
    """The name tag over the player."""
    p.box(x - 41, y - 16, x + 41, y + 16, fill=BG, r=10); p.box(x - 38.5, y - 13.5, x + 38.5, y + 13.5, fill=PEOPLE['you'], r=8); p.text(x, y, 'YOU 你', 19, BG, True, 'mm')


def tag(p, x, y, s, col=MINT, size=19):
    n = p.width(s, size, True) / 2 + 12; p.box(x - n - 2.5, y - 17, x + n + 2.5, y + 17, fill=BG, r=9); p.box(x - n, y - 14.5, x + n, y + 14.5, fill=col, r=7); p.text(x, y, s, size, BG, True, 'mm')


def look(p, x, y, k):
    """A camera on the same picture: what lies at x, y of the scene comes to the panel's upper left corner, k times as large."""
    return Pen(p.img, p.ox - x * k * p.k, p.oy - y * k * p.k, k * p.k)


def seen(p, q, at):
    """Where a place of the scene under camera q is in the panel p."""
    x, y = q.px(*at); return ((x / SS - p.ox) / p.k, (y / SS - p.oy) / p.k)


def page(en, zh, panels, extra=None):
    img = Image.new('RGB', (W * SS, H * SS), BG); header(Pen(img), en, zh, extra)
    for i, (time, cen, czh, draw) in enumerate(panels):
        pic = Image.new('RGB', (PW * SS, PH * SS), BG); right = i % 2; lean = SLANT if i // 2 == 0 else -SLANT
        draw(Pen(pic, 0, STRIP)); caption(Pen(pic), time, cen, czh, inset=SLANT if right else 0)
        # the edge between the two panels of a row leans, the other way in each row
        lo, hi = (max(0, lean), max(0, -lean)); edge = [(0, 0), (PW - (0 if lean > 0 else SLANT), 0), (PW - (SLANT if lean > 0 else 0), PH), (0, PH)] if not right else [(SLANT if lean > 0 else 0, 0), (PW, 0), (PW, PH), (0 if lean > 0 else SLANT, PH)]
        mask = Image.new('L', pic.size); ImageDraw.Draw(mask).polygon([(x * SS, y * SS) for x, y in edge], fill=255)
        x, y = (W - PW - 12 if right else 12), HEAD + i // 2 * (PH + GAP); img.paste(pic, (x * SS, y * SS), mask)
        Pen(img, x, y).line(edge + edge[:1], LINE, 3)
    return img.resize((W, H), Image.LANCZOS)


# ---- things ----

def held(kind, **o):
    """What is in somebody's hands, for person(hold=...)."""
    def draw(g, near, far):
        u, v = near
        if kind == 'torch': g.limb([(u - 9, v - 5), (u + 7, v + 3)], 8, STEEL).limb([(u + 6, v + 3), (u + 17, v + 7)], 4.5, (206, 150, 80)).disc(u - 7, v - 13, 5, AMBER, 8).flush()
        elif kind == 'gun':
            q = (lambda a, b: (u - b, v + a)) if o.get('ahead') else (lambda a, b: (u + a, v + b))
            g.limb([q(-12, 0), q(20, 3)], 7, (70, 84, 96)).limb([q(18, 3), q(36, 4.5)], 4, (106, 122, 134)).limb([q(4, -2), q(2, -11)], 5, (50, 62, 74)).flush()
        elif kind == 'box': c = o.get('col', AMBER); w = o.get('w', 17); g.shape([(u - w + 8, v - 8), (u + w + 8, v - 8), (u + w + 8, v + 15), (u - w + 8, v + 15)], c, 2).flush(); g.limb([(u - w + 8, v + 4), (u + w + 8, v + 4)], 4, mix(c, BG, .45)).flush(0)
        elif kind == 'shell':
            c = o.get('col', STEEL); g.shape([(u - 14, v + 3), (u + 20, v + 3), (u + 31, v + 10), (u + 20, v + 17), (u - 14, v + 17)], c, 1.6).flush(); g.limb([(u - 8, v + 3), (u - 8, v + 17)], 4, mix(c, BG, .5)).limb([(u + 15, v + 4), (u + 15, v + 16)], 3, PAPER).flush(0)
        elif kind == 'bars':
            for j in (0, 11): g.shape([(u - 11, v - 3 + j), (u + 20, v - 3 + j), (u + 24, v + 6 + j), (u - 15, v + 6 + j)], o.get('col', (222, 132, 76)), 1).flush(1.8)
        elif kind == 'scanner': g.shape([(u - 5, v - 7), (u + 15, v - 7), (u + 15, v + 17), (u - 5, v + 17)], (226, 234, 238), 2.5).flush(); g.shape([(u - 2, v + 1), (u + 12, v + 1), (u + 12, v + 14), (u - 2, v + 14)], (34, 92, 104), 1).flush(0); g.limb([(u, v + 7), (u + 4, v + 7), (u + 6, v + 12), (u + 8, v + 3), (u + 11, v + 7)], 1.7, MINT).flush(0)
        elif kind == 'kit': g.shape([(u - 13, v - 25), (u + 13, v - 25), (u + 13, v - 6), (u - 13, v - 6)], PAPER, 3).limb([(u - 5, v - 5), (u, v), (u + 5, v - 5)], 3, STEEL).flush(); g.limb([(u - 6, v - 15), (u + 6, v - 15)], 4, RED).limb([(u, v - 21), (u, v - 9)], 4, RED).flush(0)
        elif kind == 'wrench': g.limb([(u - 6, v - 9), (u + 8, v + 15)], 5, STEEL).limb([(u + 4, v + 20), (u + 8, v + 14), (u + 15, v + 16)], 5, STEEL).flush()
        elif kind == 'knife': g.limb([(u, v), (u + 8, v - 7)], 4, STEEL).limb([(u + 8, v - 7), (u + 14, v - 13)], 2.6, PAPER).flush(1.6)
        elif kind == 'bandage': g.disc(u + 5, v + 2, 7, PAPER).flush(); g.disc(u + 5, v + 2, 2.4, SOFT).flush(0)
    return draw


def lying(p, x, floor, k, who, head=1, mood='out', **o):
    """Someone on his back, the middle of the body at x; head 1: to the right."""
    return person(p, x, floor + 17 * k, k, who, 'lie', face=-head, turn=-90, mood=mood, **o)


def grip(at, k, face, turn, hand):
    """Where someone turned like this stands when his hand is at this place."""
    x, y = Rig(None, 0, 0, k, face, turn, about=(0, 31)).at(*hand); return at[0] - x, at[1] - y


def scope(p, x, top, eye, k=1.0):
    """The periscope that hangs from the ceiling to somebody's eyes."""
    p.line([(x, top), (x, eye)], BG, 21 * k); p.line([(x, top), (x, eye)], STEEL, 15 * k); p.line([(x - 4 * k, top), (x - 4 * k, eye)], mix(STEEL, PAPER, .45), 3 * k)
    p.box(x - 16 * k, eye - 15 * k, x + 15 * k, eye + 21 * k, fill=mix(STEEL, HULL, .45), line=BG, w=2.4, r=6 * k); p.box(x - 23 * k, eye - 5 * k, x - 14 * k, eye + 8 * k, fill=BG, r=3 * k)
    p.line([(x - 12 * k, eye + 27 * k), (x + 13 * k, eye + 27 * k)], BG, 11 * k); p.line([(x - 12 * k, eye + 27 * k), (x + 13 * k, eye + 27 * k)], AMBER, 6 * k)


def stool(p, x, floor, k): p.line([(x, floor), (x, floor - 24 * k)], STEEL, 6 * k); p.box(x - 17 * k, floor - 29 * k, x + 17 * k, floor - 22 * k, fill=DEVICE, line=BG, w=2, r=3 * k); p.box(x - 13 * k, floor - 4 * k, x + 13 * k, floor, fill=STEEL, r=2)


def bed(p, x, floor, w=230, h=62, col=(216, 230, 234)):
    for a in (x - w / 2 + 22, x + w / 2 - 22): p.line([(a, floor), (a, floor - h + 10)], STEEL, 9); p.box(a - 13, floor - 5, a + 13, floor, fill=STEEL, r=2)
    p.box(x - w / 2, floor - h, x + w / 2, floor - h + 17, fill=col, line=BG, w=3, r=7); p.box(x - w / 2 + 4, floor - h + 13, x + w / 2 - 4, floor - h + 24, fill=mix(col, BG, .45), r=4)


def surgeon_lamp(p, x, top, y):
    p.line([(x, top), (x, y - 14)], STEEL, 8); p.shade([(x - 42, y + 6), (x + 42, y + 6), (x + 150, FLOOR), (x - 150, FLOOR)], (255, 244, 206), .15); p.glow(x, y + 8, 88, (255, 244, 206), .7)
    p.poly([(x - 52, y + 6), (x - 30, y - 19), (x + 30, y - 19), (x + 52, y + 6)], mix(STEEL, PAPER, .3)); p.box(x - 48, y + 1, x + 48, y + 10, fill=(255, 250, 226), r=4)


def cabinet(p, x, floor, w=104, h=196, opened=False, stock=(), name=None):
    p.box(x - w / 2, floor - h, x + w / 2, floor, fill=mix(STEEL, HULL, .55), line=BG, w=3, r=5)
    if opened:
        p.box(x - w / 2 + 9, floor - h + 10, x + w / 2 - 9, floor - 9, fill=(10, 26, 38))
        for i in range(4):
            y = floor - 14 - i * (h - 26) / 4; p.line([(x - w / 2 + 9, y), (x + w / 2 - 9, y)], STEEL, 4)
            for j, c in enumerate(stock[i] if i < len(stock) else ()): p.box(x - w / 2 + 16 + j * 25, y - 23, x - w / 2 + 37 + j * 25, y - 2, fill=c, r=3)
        p.box(x + w / 2 - 2, floor - h - 4, x + w / 2 + 25, floor + 3, fill=mix(STEEL, HULL, .4), line=BG, w=3, r=4)
    else: p.line([(x, floor - h + 8), (x, floor - 8)], BG, 3); p.dot(x - 9, floor - h / 2, 4, fill=AMBER); p.dot(x + 9, floor - h / 2, 4, fill=AMBER)
    if name: tag(p, x, floor - h - 25, name, SOFT, 18)


def fabricator(p, x, floor, k=1.0, full=False):
    """The machine; full: all the parts are in, it can be started."""
    w, h = 176 * k, 208 * k; glow = MINT if full else AMBER
    p.box(x - w / 2, floor - h, x + w / 2, floor, fill=DEVICE, line=BG, w=3, r=12 * k); p.box(x - w / 2 + 9 * k, floor - h + 9 * k, x + w / 2 - 9 * k, floor - h + 23 * k, fill=mix(DEVICE, LINE, .8), r=4)
    p.box(x - 62 * k, floor - h + 36 * k, x + 62 * k, floor - 82 * k, fill=(8, 24, 36), line=glow, w=3, r=8)
    if full: p.glow(x, floor - h + 78 * k, 70 * k, MINT, .45)
    for i in range(3): p.box(x - 47 * k + i * 33 * k, floor - h + 66 * k, x - 21 * k + i * 33 * k, floor - h + 92 * k, fill=(IRON, COPPER, COPPER)[i] if full else None, line=MINT if full else mix(AMBER, BG, .25), w=2.6, r=5)
    p.box(x - 62 * k, floor - 62 * k, x + 62 * k, floor - 22 * k, fill=(10, 28, 40), line=BG, w=2, r=6); p.dot(x + 74 * k, floor - 42 * k, 6 * k, fill=glow); p.glow(x + 74 * k, floor - 42 * k, 22 * k, glow, .7)


def recipe(p, x, y, name_en, name_zh, rows, w=300):
    """The fabricator's screen as a bubble of its own: what is wanted, and what of it is there."""
    h = 58 + 40 * len(rows); p.box(x - 3, y - 3, x + w + 3, y + h + 3, fill=BG, r=14); p.box(x, y, x + w, y + h, fill=(10, 40, 54), line=MINT, w=2.6, r=12); p.text(x + 18, y + 27, name_en, 24, INK, True); p.text(x + w - 18, y + 27, name_zh, 23, MINT, True, 'rm')
    for i, (col, en, zh, have, want) in enumerate(rows):
        v = y + 68 + 40 * i; good = have >= want; p.box(x + 14, v - 16, x + w - 14, v + 16, fill=(18, 58, 72) if good else (74, 34, 44), r=7); p.box(x + 23, v - 9, x + 45, v + 9, fill=col, r=4); p.text(x + 56, v, f'{en} {zh}', 21, INK, True); p.text(x + w - 26, v, f'{have}/{want}', 22, GREEN if good else (255, 140, 130), True, 'rm')
    return h


def ribs(p, x, y, r=84, broken=True, pins=0):
    """What the scanner sees; pins: how many of the two broken ones are pinned."""
    p.dot(x, y, r + 5, fill=BG); p.dot(x, y, r, fill=(12, 48, 62), line=MINT, w=4); bone = (214, 238, 240)
    p.line([(x, y - r * .66), (x, y + r * .66)], bone, 9)
    for i in range(4):
        v = y - r * .48 + i * r * .29; n = r * (.5 + .13 * (1 - abs(i - 1.5) / 1.5))
        for s in (-1, 1):
            pts = [(x + s * n * math.sin(a / 10 * math.pi * .78) , v - r * .06 + r * .23 * (a / 10) ** 1.4) for a in range(11)]
            if s == 1 and 0 < i <= pins: p.line(pts, bone, 7); a, b = pts[2], (pts[7][0], pts[7][1] - 4); p.line([a, b], BG, 19); p.line([a, b], MINT, 13); [p.dot(a[0] + (b[0] - a[0]) * k, a[1] + (b[1] - a[1]) * k, 3.2, fill=BG) for k in (.14, .5, .86)]
            elif broken and s == 1 and i in (1, 2):
                p.line(pts[:6], RED, 7); p.line([(a + 7, b + 9) for a, b in pts[6:]], RED, 7); a, b = pts[6]; star(p, a + 6, b + 3, 15, FLAME, 6, 20)
            else: p.line(pts, bone, 7)


def speed(p, x, y, n=4, long=60, face=1, col=SOFT):
    for i in range(n): a = x - face * (12 * (i % 2)); p.line([(a, y + i * 24), (a - face * (long - 14 * (i % 3)), y + i * 24)], mix(ROOM, col, .55), 4)


def station_window(p, x, y, r):
    """The port, seen through a window."""
    n = int(2 * r); pic = Image.new('RGB', (n * SS, n * SS)); q = Pen(pic); q.fade(0, 0, n, n, (28, 92, 116), (12, 44, 66)); c = r
    for a, b, w, h in ((-34, -8, 26, 80), (-6, -30, 30, 100), (26, 4, 26, 70)):
        q.box(c + a, c + b, c + a + w, c + b + h, fill=(66, 88, 100), line=BG, w=1.6)
        for i in range(2):
            for j in range(3): q.box(c + a + 5 + i * 11, c + b + 9 + j * 15, c + a + 11 + i * 11, c + b + 17 + j * 15, fill=FLAME if (i + j + a) % 3 else (38, 58, 70))
    q.line([(c + 9, c - 30), (c + 9, c - 46)], STEEL, 2.4); q.glow(c + 9, c - 47, 12, RED, 1.0)
    mask = Image.new('L', pic.size); ImageDraw.Draw(mask).ellipse([0, 0, pic.width - 1, pic.height - 1], fill=255)
    p.dot(x, y, r + 8, fill=mix(STEEL, HULL, .5), line=BG, w=3); p.img.paste(pic, tuple(int(v) for v in p.px(x - r, y - r)), mask)


def syringe(p, x, y, k=1.0, turn=-35):
    g = Rig(p, x, y, k, 1, turn, line=2.6); g.limb([(-30, 0), (18, 0)], 13, (206, 236, 240)).limb([(-46, 0), (-30, 0)], 4, STEEL).limb([(-46, -7), (-46, 7)], 4, STEEL).limb([(24, 0), (44, 0)], 2.4, PAPER).flush(); g.limb([(-12, 0), (17, 0)], 9, GREEN).flush(0)


def hull_floor(p, x0, x1, y, h=40):
    """The ship's skin seen from outside, a deck to stand a gun on."""
    p.fade(x0, y, x1, y + h, mix(HULL, LINE, .55), HULL); p.line([(x0, y), (x1, y)], mix(LINE, SOFT, .35), 4); rivets(p, x0 + 14, x1, y + 15, mix(LINE, SOFT, .2), 34)


# ---- story 1: a breach in a fight (also the moving one) ----

LOOP, DECK, CEIL = 13.0, 388, 172
HIT_A, IN, SEALED = 6.1, 7.9, 10.6          # the one at the hole is shot; the welder begins; the hole is shut
SHOTS = [(1.0, 'b'), (1.7, 'b'), (2.4, 'b'), (4.5, 'a'), (5.3, 'a'), (HIT_A - .2, 'a'), (8.6, 'c'), (9.3, 'c'), (10.0, 'c')]
FLIGHT = .22


def ease(u): u = min(1, max(0, u)); return u * u * (3 - 2 * u)


def crates(p, x, floor):
    """The cargo in the hold: two boxes at its inner wall."""
    for a, b, w, h, c in ((x, floor, 44, 32, (150, 110, 66)), (x - 6, floor - 32, 32, 24, (96, 124, 136))): p.box(a - w / 2, b - h, a + w / 2, b, fill=mix(c, HULL, .3), line=BG, w=2.4, r=3); p.line([(a - w / 2 + 5, b - h / 2), (a + w / 2 - 5, b - h / 2)], mix(c, BG, .35), 3)


def prey(t):
    """Where the three monsters are: name -> (x, y, facing, turn, biting, hurt) while they can be seen."""
    out = {}
    def add(name, dead, x, y, turn, bite=False):
        if t < dead: out[name] = (x, y, -1 if name != 'c' else 1, turn, bite, any(n == name and 0 <= t - s - FLIGHT < .25 for s, n in SHOTS))
        elif t < dead + 2.2: u = t - dead; out[name] = (x + 95 * u * (1 if name != 'c' else -1), y - 26 * u, -1 if name != 'c' else 1, turn + 26 * u, False, True)
    u = ease(t / 2.6); add('b', 2.6, 900 - 330 * u, 20 + 62 * u + 8 * math.sin(t * 3), -12)
    u = ease((t - .6) / 2.5)
    if t > .6: add('a', HIT_A, 1010 - 168 * u + 4 * math.sin(t * 9) * (t > 3.1), 150 + 146 * u, 14 * (1 - u), 3.0 < t < HIT_A)
    u = ease((t - 7.0) / 3.0)
    if t > 7.0: add('c', 10.22, -150 + 160 * u, -2 + 68 * u, 13)
    return out


def breach(q, t, names=(0, 1, 2), tags=True):
    """The whole scene at second t in a picture 960 wide; the ship is cut open, the sea is above and to the right of it."""
    sea(q, -190, -120, 1060, 520, 0, 5); beasts = prey(t)
    # the hull and three rooms
    q.box(20, 142, 822, 418, fill=BG, r=34); q.box(23, 145, 819, 415, fill=HULL, line=LINE, w=3.4, r=31); rivets(q, 60, 790, 157, mix(LINE, SOFT, .2), 30); rivets(q, 60, 790, 404, mix(LINE, BG, .2), 30)
    room(q, 44, CEIL, 336, DECK, (18, 50, 68)); room(q, 354, CEIL, 566, DECK, (18, 46, 62)); room(q, 584, CEIL, 796, DECK, (14, 40, 58), lamp=t < 3 or t > SEALED); crates(q, 612, DECK)
    for i in names: q.text((60, 370, 590)[i], CEIL + 38, ('Guns 砲位', 'Amidships 中層', 'Cargo hold 貨艙')[i], 18, PALE, True)
    open_ = 3.0 <= t < SEALED; wet = 0 if t < 3 else 66 * ease((t - 3) / 3) if t < 9 else 66 * (1 - ease((t - 9) / 2.4))
    if 3 <= t < SEALED: q.shade([(584, CEIL), (796, CEIL), (796, DECK), (584, DECK)], RED, .11); q.glow(690, 200, 40, RED, .8); q.box(675, 192, 705, 199, fill=RED, r=3)
    # the hole in the outer wall
    if t >= 3.0:
        if open_: q.poly([(790, 276), (826, 268), (820, 300), (828, 330), (790, 322), (797, 300)], (24, 86, 116))
        else: q.box(788, 266, 824, 332, fill=mix(STEEL, HULL, .25), line=mix(STEEL, BG, .35), w=2.4, r=4); [q.dot(806, y, 2.6, fill=BG) for y in (274, 324)]
        if t < 3.5: star(q, 806, 298, 46 * (1 - (t - 3) / .5) + 12, PAPER, 9, 10)
    # guns, the player at the helm, the gunner
    lane = [(s, n) for s, n in SHOTS if t >= s - .5]; shot = lane[-1] if lane else SHOTS[0]
    aims = [(s, beasts_at(s, n)) for s, n in SHOTS]; k = next((i for i, (s, _) in enumerate(aims) if t < s + .3), len(aims) - 1)
    now, before = aims[k][1], aims[k - 1][1] if k else aims[0][1]; u = ease((t - aims[k - 1][0] - .3) / .5) if k else 1
    if k == len(aims) - 1 and t > aims[-1][0] + .3: now, before, u = aims[0][1], aims[-1][1], ease((t - LOOP + 1.2) / .9)
    angle = lambda at: math.degrees(math.atan2(at[1] - 120, at[0] - 196)); aim = angle(before) + (angle(now) - angle(before)) * u
    flash = next((1 - (t - s) / .2 for s, _ in SHOTS if 0 <= t - s < .2), 0)
    for i, (n, (x, y, f, turn, bite, hurt)) in enumerate(sorted(beasts.items())):
        crawler(q, x, y, .92, f, turn, t + i, bite, hurt)
    muzzle = turret(q, 196, 146, aim, 1.0, flash)
    for s, n in SHOTS:
        if 0 <= t - s < FLIGHT: tracer(q, muzzle, beasts_at(s + FLIGHT, n), (t - s) / FLIGHT)
        if 0 <= t - s - FLIGHT < .22: x, y = beasts_at(s + FLIGHT, n); star(q, x, y, 30 * (1 - (t - s - FLIGHT) / .3), FLAME, 9, 15); star(q, x, y, 16 * (1 - (t - s - FLIGHT) / .3), PAPER, 9, 0)
    scope(q, 224, CEIL, 268); stool(q, 192, DECK, 1.1); person(q, 190, DECK - 6, 1.2, 'sec', 'scope', mood='grit', t=t, hip=25, feet=((12, -4), (18, -4)))
    q.box(66, DECK - 58, 104, DECK - 4, fill=DEVICE, line=BG, w=2.4, r=5); q.box(60, DECK - 88, 100, DECK - 56, fill=(22, 84, 92), line=MINT, w=2.4, r=4)
    g = person(q, 124, DECK - 5, 1.2, 'you', 'ready', face=-1, t=t, mood='calm' if t < 1 or t > 11 else 'busy')
    if tags: you(q, 124, 246)
    # the others, standing by, and the welder on his way
    worry = 'alarm' if 3 <= t < HIT_A else 'glad' if t > SEALED + .4 else 'calm'
    person(q, 392, DECK - 5, 1.2, 'med', 'stand', t=t, mood=worry, hold=held('kit'), hands=((-12, 34), (14, 32)))
    person(q, 448, DECK - 5, 1.2, 'eng', 'stand', t=t + 1, mood=worry, hold=held('wrench'), hands=((-12, 34), (15, 36)))
    go = (t - 6.4) / 1.4; x = 520 + 224 * ease(go); walking = 0 < go < 1; home = (t - 11.6) / 1.2
    if home > 0: x = 744 - 224 * ease(home); walking = home < 1
    spots(q, x, t, walking, home > 0)
    shut = 1.0 if 3.4 < t < 6.5 else 1 - ease((t - 6.5) / .35) if t < 7.2 else ease((t - 7.4) / .35) if t < 11.4 else 1 - ease((t - 11.4) / .3)
    door(q, 575, CEIL, DECK, 0 if t < 3 else ease((t - 3) / .4) if t <= 3.4 else shut, RED if 3 <= t < SEALED else GREEN); door(q, 345, CEIL, DECK, 0)
    if open_:
        thin = 1 if t < IN else max(.12, 1 - (t - IN) / (SEALED - IN))
        spout(q, curve((798, 299), (738, 292), (722, DECK - max(6, wet))), t, 17 * thin)
    if wet: flood(q, 584, 796, DECK - wet, DECK, t)
    if IN <= t < SEALED: sparks(q, 786, 306, t)
    if t >= SEALED: q.dot(806, 238, 15, fill=GREEN, line=BG, w=2.6); q.line([(798, 238), (804, 245), (814, 231)], BG, 4.4)
    return g


def beasts_at(t, n): x, y = prey(min(t, {'b': 2.59, 'a': HIT_A - .01, 'c': 10.21}[n]))[n][:2]; return x + (-8 if n != 'c' else 8), y + 4


def spots(q, x, t, walking, home):
    """The mechanic: waits by the door, goes in when it is clear, welds, comes back."""
    if walking: return person(q, x, DECK - 5, 1.2, 'mec', 'stand', suit=True, t=t, walk=t * 1.7, face=-1 if home else 1, hold=held('torch'), hands=((6, 44), (18, 44)), mood='glad' if home else 'grit')
    if IN <= t < SEALED: return person(q, x, DECK - 5, 1.2, 'mec', 'weld', suit=True, t=t, mood='grit', hold=held('torch'), hands=((10, 58), (21, 63)))
    if t >= SEALED and x > 700: return person(q, x, DECK - 5, 1.2, 'mec', 'cheer', suit=True, mood='glad', t=t, hands=((-27, 84), (40, 70)))
    return person(q, x, DECK - 5, 1.2, 'mec', 'ready', suit=True, t=t, mood='alarm' if 3 <= t < HIT_A else 'calm', hold=held('torch'), hands=((14, 46), (19, 42)))


def curve(a, b, c, n=14):
    """From a to c, pulled towards b."""
    return [tuple((1 - u) ** 2 * p + 2 * u * (1 - u) * q + u * u * r for p, q, r in zip(a, b, c)) for u in (i / n for i in range(n + 1))]


def breach_story():
    def one(p):
        q = look(p, -166, 36, 1.08); breach(q, 2.46, (1,))
        say(p, 168, 10, 'Battle stations!\nCrawlers, upper right!', '戰鬥崗位！\n右上方有爬行者！', seen(p, q, (184, 256))); sound(p, 622, 34, 'BOOM!', '轟！', 46)
    def two(p):
        q = look(p, 330, 116, 1.4); breach(q, 4.1, ()); p.text(378, 162, 'Cargo hold 貨艙', 24, PALE, True); say(p, 262, 8, "There's one right by the leak.\nLeaving it for now!", '破洞外還有一隻，先不補！', seen(p, q, (512, 270))); sound(p, 806, 126, 'CRACK!', '喀啦！', 44, (255, 150, 130), 8)
    def three(p):
        q = look(p, -132, 8, .97); breach(q, 9.42); tag(p, *seen(p, q, (420, 238)), 'Standing by 待命', MINT, 18); tag(p, 822, seen(p, q, (0, 238))[1], 'One welds 一個人補', AMBER, 18)
        say(p, 620, 8, 'Beautiful! Got one from 24 m away!', '漂亮！在 24 公尺外打死一隻！', seen(p, q, (205, 262)))
    def four(p):
        q = look(p, 268, 116, 1.4); breach(q, 10.8, (1,)); say(p, 700, 8, 'Done cleaning up after the breach!', '貨艙破洞，收尾完成！', seen(p, q, (738, 268)))
    return page('A breach in a fight', '交戰中的破洞', [
        ('0:00', 'The guns open up.', '砲位先開火。', one),
        ('0:12', 'A hole, and one is still at it: nobody goes in.', '破了洞，外面還有一隻：先不派人進去。', two),
        ('0:19', 'Clear: one goes to weld. The gun keeps firing.', '清空了：一個人去補，砲繼續打。', three),
        ('0:36', 'Sealed, and the pumps win.', '補好了，水也抽乾了。', four)])


# ---- story 2: broken ribs ----

def ribs_story():
    def one(p):
        room(p, 0, 0, AW, FLOOR, (18, 50, 66)); bed(p, 128, FLOOR, 180)
        person(p, 250, FLOOR - 6, 1.95, 'med', 'point', hands=((8, 40), (38, 54)), hold=held('scanner'), mood='busy')
        p.shade([(346, 262), (452, 214), (452, 312)], MINT, .3); p.shade([(478, 262), (640, 104), (640, 292)], MINT, .16)
        person(p, 470, FLOOR - 6, 1.95, 'ast', 'stand', face=-1, mood='alarm', hands=((-6, 44), (6, 48)), lean=-4)
        ribs(p, 726, 196, 120); tag(p, 726, 346, 'Broken ribs 肋骨骨折', RED, 22)
        say(p, 330, 10, 'Diagnosis: Brady, broken ribs.\nHeld for now, needs surgery.', '確診：Brady 肋骨骨折，\n先撐著，之後要開刀。', (262, 176), 24)
    def two(p):
        room(p, 0, 0, AW, FLOOR, (18, 50, 66), lamp=False); p.box(0, 24, 118, FLOOR, fill=(30, 66, 80)); station_window(p, 232, 158, 54)
        p.box(20, 104, 102, FLOOR, fill=(66, 96, 108), line=BG, w=3, r=12); p.box(34, 122, 88, FLOOR - 4, fill=(96, 154, 160), r=8); tag(p, 150, 62, 'Docked 靠港中', GREEN, 21)
        g = person(p, 400, FLOOR - 6, 1.95, 'ast', 'stand', walk=.12, mood='calm', hands=((8, 47), (10, 44)), lean=5); speed(p, 330, 250, 3, 46)
        for i in range(4): p.poly([(486 + i * 34, 330), (500 + i * 34, 338), (486 + i * 34, 346)], mix(ROOM, MINT, .4 + .18 * i))
        bed(p, 730, FLOOR, 244, 70); surgeon_lamp(p, 730, 0, 160); person(p, 880, FLOOR - 6, 1.95, 'med', 'stand', face=-1, mood='glad', hands=((-10, 36), (26, 66)))
        say(p, 560, 10, "It's quiet now. Come to the med bay\nand I'll fix your ribs.", '現在沒事，到醫療艙來，我把你的肋骨治好。', (862, 176), 26)
    def three(p):
        room(p, 0, 0, AW, FLOOR, (20, 56, 70), lamp=False); surgeon_lamp(p, 436, 0, 74)
        person(p, 566, FLOOR - 6, 1.95, 'med', 'operate', face=-1, mood='busy', hold=held('knife'), hands=((36, 71), (41, 69)), lean=6)
        bed(p, 480, FLOOR, 330, 92); lying(p, 470, FLOOR - 92, 1.75, 'ast', -1, 'calm', hands=((-10, 34), (-8, 30)))
        arm = Rig(p, 566, FLOOR - 6, 1.95, -1); arm.limb([(6, 52), (24, 50), (40, 70)], 9, PEOPLE['med']); held('knife')(arm, (41, 70), None); arm.disc(40, 70, 5, SKIN).flush()  # over the patient
        ribs(p, 794, 226, 104, True, 1); tag(p, 794, 358, 'Pinned 釘好 1/2', MINT, 20)
        p.box(96, 236, 214, 250, fill=STEEL, line=BG, w=2.6, r=4); p.line([(108, 250), (108, FLOOR)], STEEL, 6); p.line([(202, 250), (202, FLOOR)], STEEL, 6); syringe(p, 158, 196, 1.25); tag(p, 156, 284, 'Painkiller 止痛', GREEN, 20)
        say(p, 716, 8, "Brady needs surgery, I'll do it.", 'Brady 要開刀，我來。', (556, 180))
    def four(p):
        room(p, 0, 0, AW, FLOOR, (18, 50, 66)); ribs(p, 142, 180, 96, False); p.dot(222, 246, 27, fill=GREEN, line=BG, w=4); p.line([(208, 246), (219, 258), (237, 233)], BG, 7)
        person(p, 372, FLOOR - 6, 1.95, 'med', 'stand', mood='glad', hands=((-12, 36), (26, 78)))
        person(p, 640, FLOOR - 6, 1.95, 'ast', 'stand', walk=.13, mood='glad', hands=((26, 48), (24, 40)), hold=held('box', w=21), lean=-3); speed(p, 560, 236, 4, 60)
        cabinet(p, 868, FLOOR, 110, 210, True, [[(150, 90, 70)] * 3, [(90, 130, 150)] * 2, [(196, 170, 90)] * 3, []])
        say(p, 420, 14, "Brady's operation is done.", 'Brady 的手術做完了。', (390, 176))
    return page('Broken ribs, looked after', '斷了肋骨，有人顧到好', [
        ('At sea 航行中', 'The ward round finds it and keeps it on the list.', '巡房找出來，記在待辦裡，不會漏掉。', one),
        ('In port 靠港', 'Docked and calm: he walks to the bed.', '靠港又平靜，他自己走去病床。', two),
        ('In port 靠港', 'Painkiller first, then the bone is pinned.', '先止痛，再把骨頭釘好。', three),
        ('Later 之後', 'Back to work, breathing easily.', '回去上工，呼吸也不痛了。', four)], '+ Neurotrauma')


# ---- story 3: you at the gun ----

def gun_story():
    def one(p):
        room(p, 0, 0, AW, FLOOR, (18, 50, 68), name=None); n = 176; cx, cy = 716, 196
        pic = Image.new('RGB', (2 * n * SS, 2 * n * SS), BG); q = Pen(pic); sea(q, 0, 0, 2 * n, 2 * n, 0, 8); crawler(q, 158, 196, 1.12, -1, -12, .8, True)
        mask = Image.new('L', pic.size); ImageDraw.Draw(mask).ellipse([0, 0, pic.width - 1, pic.height - 1], fill=255); p.dot(cx, cy, n + 13, fill=BG); p.dot(cx, cy, n + 9, fill=STEEL); p.img.paste(pic, tuple(int(v) for v in p.px(cx - n, cy - n)), mask)
        p.line([(cx - n, cy), (cx - 46, cy)], MINT, 2.6); p.line([(cx + 46, cy), (cx + n, cy)], MINT, 2.6); p.line([(cx, cy - n), (cx, cy - 46)], MINT, 2.6); p.line([(cx, cy + 46), (cx, cy + n)], MINT, 2.6); p.dot(cx, cy, 46, line=MINT, w=2.6); tag(p, cx + 78, cy + 128, '55 m 公尺', MINT, 21)
        p.shade([(352, 236), (cx - 120, cy - 128), (cx - 120, cy + 128)], MINT, .12)
        scope(p, 330, 0, 228, 1.55); stool(p, 270, FLOOR, 1.7); person(p, 268, FLOOR - 10, 1.9, 'you', 'scope', mood='grit', hip=24, feet=((12, -3), (18, -3))); you(p, 262, 160)
        person(p, 96, FLOOR - 6, 1.95, 'sec', 'point', mood='alarm', hands=((-12, 36), (30, 60)))
        say(p, 214, 8, 'Crawler, 55 m, lower right.\nYour gun reaches it!', '右下方 55 公尺，爬行者，你那座打得到！', (100, 178), 24)
    def two(p):
        room(p, 0, 0, AW, FLOOR, (18, 50, 68)); p.box(690, 96, 900, FLOOR, fill=DEVICE, line=BG, w=3, r=12); p.box(712, 118, 878, 196, fill=(8, 24, 36), line=RED, w=3, r=8); p.text(795, 140, 'AMMO 彈藥', 21, SOFT, True, 'mm'); p.box(728, 160, 862, 180, fill=BG, r=5); p.box(728, 160, 755, 180, fill=RED, r=5); tag(p, 795, 226, '20 %', RED, 22); p.box(716, 262, 874, 330, fill=(10, 28, 40), line=AMBER, w=3, r=7)
        scope(p, 226, 0, 228, 1.55); stool(p, 166, FLOOR, 1.7); person(p, 164, FLOOR - 10, 1.9, 'you', 'scope', mood='grit', hip=24, feet=((12, -3), (18, -3))); you(p, 156, 160)
        person(p, 560, FLOOR - 6, 1.95, 'ast', 'stand', walk=.13, mood='grit', hands=((28, 50), (26, 42)), hold=held('box', w=25), lean=6); speed(p, 480, 226, 5, 74)
        say(p, 400, 10, "You're down to 20%. I'll get ammo,\nkeep firing!", '你那座剩 20%，我去拿彈藥，你繼續打！', (560, 176))
    def three(p):
        sea(p, 0, 0, AW, AH, 0, 11); crawler(p, 846, 92, 1.0, -1, -8, .6); a, b = turret(p, 150, 322, -21, 1.75, 0); hull_floor(p, 0, 330, 326, 90)
        for i in range(15): u = i / 15; v = u + .034; f = lambda s: (a + (790 - a) * s, b + (100 - b) * s); p.line([f(u), f(v)], RED if .38 < u < .68 else SOFT, 5)
        person(p, 566, 296, 1.6, 'mec', 'swim', turn=-16, suit=True, mood='alarm', face=-1, hands=((38, 86), (-34, 82)), feet=((-12, 4), (8, 0))); bubbles(p, 520, 120, 1.2, 8, 90)
        p.dot(a + 32, b - 60, 33, fill=BG); p.dot(a + 32, b - 60, 29, fill=RED); p.box(a + 14, b - 66, a + 50, b - 54, fill=PAPER, r=3); tag(p, a + 26, b + 50, 'Shot held 先不發', RED, 20); you(p, 78, 240)
        say(p, 300, 10, "I'm in front of your gun,\nhold fire!", '我在砲口前面，先別開砲！', (520, 158))
    def four(p):
        sea(p, 0, 0, AW, AH, 0, 21, (18, 62, 96), (5, 16, 32)); leviathan(p, 846, 150, 1.06, -1, .4); gun = 428; m = turret(p, gun, 250, -20, 1.3, 1.0, col=(176, 156, 206)); hull_floor(p, 0, 560, 254, 150); good = (196, 140, 246)
        room(p, 26, 288, 546, 410, (18, 50, 68), lamp=False, seams=False); f = lambda s: (m[0] + (690 - m[0]) * s, m[1] + (128 - m[1]) * s)
        p.glow(*f(.72), 60, (206, 150, 255), .9); tracer(p, m, f(1), .72, (214, 160, 255), .4)
        for i in range(3): p.box(64 + i * 26, 350, 84 + i * 26, 394, fill=STEEL, line=BG, w=2, r=5)
        for i in range(2): p.glow(221 + i * 28, 372, 32, (206, 150, 255), .7); p.box(210 + i * 28, 350, 232 + i * 28, 394, fill=good, line=BG, w=2, r=5)
        tag(p, 100, 327, 'Plain 一般彈', STEEL, 17); tag(p, 235, 327, 'Kept 留著的', (206, 160, 255), 17)
        person(p, 338, 404, 1.02, 'eng', 'stand', walk=.13, mood='grit', hands=((26, 44), (22, 40)), hold=held('shell', col=good)); speed(p, 306, 356, 2, 26)
        scope(p, gun + 32, 288, 338, .8); stool(p, gun, 404, .95); person(p, gun - 1, 400, 1.02, 'you', 'scope', mood='grit', hip=24, feet=((12, -3), (18, -3))); you(p, 500, 352)
        say(p, 190, 8, "That one's worth it!\nBringing the good rounds!", '這個值得！我把好彈送過去！', (338, 300))
    return page('You at the gun', '你坐砲位的時候', [
        ('0:00', 'A crewmate calls the targets your gun reaches.', '隊友幫你報你打得到的目標。', one),
        ('0:15', 'You keep firing, someone brings the next box.', '你繼續打，下一箱彈藥有人送來。', two),
        ('0:31', 'One of ours in the line: the shot is held.', '射線上有自己人：這一砲先不發。', three),
        ('1:04', 'Plain rounds for small fry, the good ones for this.', '小怪用一般彈，好彈藥就留給牠。', four)])


# ---- story 4: you at the fabricator ----

COPPER, PLASTIC, IRON = (222, 132, 76), (120, 200, 226), (170, 180, 190)


def fabricator_story():
    def one(p):
        room(p, 0, 0, AW, FLOOR, (20, 52, 62)); fabricator(p, 470, FLOOR, 1.12); person(p, 330, FLOOR - 6, 1.95, 'you', 'point', mood='busy', hands=((-10, 36), (30, 60))); you(p, 318, 150)
        recipe(p, 620, 84, 'Your recipe', '你的配方', [(IRON, 'Iron', '鐵', 1, 1), (COPPER, 'Copper', '銅', 0, 2)], 304); p.shade([(540, 180), (618, 96), (618, 216)], MINT, .18)
        person(p, 122, FLOOR - 6, 1.95, 'ast', 'stand', mood='glad', hands=((-12, 36), (24, 70))); say(p, 172, 14, "I'll get copper ×2.", '我去拿銅 ×2。', (128, 172))
    def two(p):
        room(p, 0, 0, AW, FLOOR, (20, 52, 62)); cabinet(p, 116, FLOOR, 128, 232, True, [[(150, 90, 70)] * 3, [COPPER] * 2, [IRON] * 4, [(196, 170, 90)] * 2], 'Stores 倉庫')
        person(p, 420, FLOOR - 6, 1.95, 'ast', 'stand', walk=.13, mood='grit', hands=((28, 50), (24, 42)), hold=held('bars'), lean=9); speed(p, 340, 214, 6, 92)
        fabricator(p, 806, FLOOR, 1.0); person(p, 676, FLOOR - 6, 1.95, 'you', 'ready', mood='calm'); you(p, 668, 150); sound(p, 420, 116, 'DASH!', '衝！', 44, MINT)
    def three(p):
        room(p, 0, 0, AW, FLOOR, (20, 52, 62)); fabricator(p, 520, FLOOR, 1.3, True); person(p, 684, FLOOR - 6, 1.95, 'ast', 'point', face=-1, mood='glad', hands=((24, 40), (30, 27))); person(p, 356, FLOOR - 6, 1.95, 'you', 'point', mood='glad', hands=((-26, 78), (37, 62))); you(p, 338, 142)
        say(p, 760, 12, 'Copper ×2 is\nin the fabricator.', '銅 ×2 放進加工台了。', (690, 172))
    def four(p):
        room(p, 0, 0, AW, FLOOR, (20, 52, 62)); fabricator(p, 500, FLOOR, 1.12); person(p, 360, FLOOR - 6, 1.95, 'you', 'ready', mood='calm'); you(p, 350, 152)
        recipe(p, 628, 150, 'Another one', '另一個配方', [(COPPER, 'Copper', '銅', 2, 2), (PLASTIC, 'Plastic', '塑膠', 0, 1)], 300); p.shade([(570, 226), (626, 162), (626, 282)], RED, .16)
        person(p, 116, FLOOR - 6, 1.95, 'eng', 'stand', mood='calm', hands=((-22, 52), (24, 54))); say(p, 306, 10, "Still short of plastic ×1.\nThe store here sells it.", '還差塑膠 ×1，這裡的商店有賣。', (138, 172), 25)
        station_window(p, 690, 339, 34); p.box(746, 316, 896, 362, fill=(120, 74, 44), line=BG, w=3, r=6); p.text(821, 339, 'STORE 商店', 22, FLAME, True, 'mm')
    return page('You at the fabricator', '你在加工台的時候', [
        ('0:00', 'You pick a recipe. Two parts are missing.', '你選了配方，還缺兩份料。', one),
        ('0:06', 'Whoever is free gets them. You stay where you are.', '有空的人去拿，你不用離開。', two),
        ('0:14', 'They put them in for you. You press the button.', '他們直接幫你放進去，你按下去就好。', three),
        ('0:40', "Can't be completed? They only say what is missing.", '湊不齊？那就只說缺什麼，不白跑。', four)])


# ---- story 5: you are down ----

def airlock(p, x, y0, y1):
    """The end of the ship with its outer door open, seen from outside; the edge at x."""
    p.box(-60, y0, x + 4, y1 + 90, fill=BG, r=34); p.box(-60, y0 + 4, x, y1 + 90, fill=HULL, line=LINE, w=4, r=31); rivets(p, 12, x - 24, y0 + 20, mix(LINE, SOFT, .2), 30)
    p.fade(-60, y0 + 46, x - 20, y1 - 10, (70, 132, 142), (26, 74, 90)); p.box(x - 24, y0 + 46, x + 2, y1 - 10, fill=(44, 104, 122)); p.box(x - 30, y0 + 36, x + 6, y0 + 50, fill=mix(STEEL, HULL, .4), line=BG, w=2.4, r=4); p.box(x - 30, y1 - 14, x + 6, y1, fill=mix(STEEL, HULL, .4), line=BG, w=2.4, r=4)
    p.glow(x - 60, y0 + 62, 60, FLAME, .8); p.box(x - 84, y0 + 54, x - 36, y0 + 61, fill=FLAME, r=3); tag(p, 76, y0 + 82, 'Airlock 氣閘', SOFT, 17)


def down_story():
    def one(p):
        sea(p, 0, 0, AW, AH, 0, 31); airlock(p, 196, 86, 352)
        crawler(p, 780, 86, 1.05, -1, 16, .4, True); crawler(p, 830, 330, .95, -1, -14, 1.3)
        person(p, 560, 300, 1.55, 'you', 'swim', turn=52, face=1, suit=True, mood='alarm'); you(p, 578, 148)
        ahead = dict(hands=((24, 70), (29, 56)), hold=held('gun', ahead=True), suit=True, mood='grit')
        person(p, 318, 316, 1.55, 'sec', 'swim', turn=64, feet=((-8, 2), (8, 8)), **ahead); person(p, 118, 344, 1.55, 'ast', 'swim', turn=72, feet=((-4, 6), (8, 0)), **ahead); bubbles(p, 470, 180, .5, 8, 80)
        say(p, 330, 10, 'Heading out armed\nto back you up!', '我帶武器出去支援你！', (372, 208))
    def two(p):
        sea(p, 0, 0, AW, AH, 0, 37); airlock(p, 142, 60, 356)
        g = person(p, 300, 330, 1.55, 'sec', 'swim', turn=44, face=-1, suit=True, mood='grit', hands=((26, 74), (-36, 50)), feet=((-9, 0), (7, 9)))
        x, y = grip(g.hand, 1.55, 1, -84, (18, 98)); person(p, x, y, 1.55, 'you', 'swim', turn=-84, face=1, suit=True, mood='out', hands=((14, 94), (18, 98)), feet=((-6, 0), (8, 3))); you(p, x + 40, y - 96)
        person(p, 660, 250, 1.55, 'ast', 'aim', turn=8, suit=True, mood='grit', hold=held('gun'), feet=((-10, 6), (8, 0))); tracer(p, (736, 158), (852, 128), .7, FLAME, .5); star(p, 738, 158, 24, FLAME, 8); crawler(p, 868, 118, .9, -1, -6, .9, True, True); bubbles(p, 620, 330, .9, 9, 100)
        say(p, 350, 8, "You're down out there.\nI'll bring you back!", '你倒在外面，我去把人帶回來！', g.top)
    def three(p):
        room(p, 0, 0, AW, FLOOR, (16, 46, 62)); flood(p, 0, AW, FLOOR - 20, FLOOR, 0, .5); p.box(20, 92, 104, FLOOR, fill=(58, 86, 98), line=BG, w=3, r=10); p.box(36, 112, 88, FLOOR - 4, fill=(26, 84, 110), r=8); tag(p, 112, 62, 'Airlock 氣閘', SOFT, 19)
        person(p, 360, FLOOR - 24, 1.85, 'med', 'press', mood='grit', hands=((31, 20), (28, 20)), lean=30, hip=18); lying(p, 412, FLOOR - 4, 1.7, 'you', -1, hands=((-12, 30), (-13, 34))); you(p, 236, 314); sound(p, 566, 262, 'CPR!', '', 42, RED)
        person(p, 800, FLOOR - 6, 1.95, 'eng', 'stand', walk=.13, face=-1, mood='grit', hands=((26, 48), (24, 42)), hold=held('kit'), lean=7); speed(p, 876, 226, 5, 60, -1)
        say(p, 530, 8, "I can't leave the CPR.\nBring me adrenaline!", '我在 CPR 走不開，幫我拿腎上腺素過來！', (436, 206), 26)
    def four(p):
        room(p, 0, 0, AW, FLOOR, (20, 56, 70)); tag(p, 130, 62, 'Way is safe 路上安全', GREEN, 19); bed(p, 700, FLOOR, 250, 72); surgeon_lamp(p, 700, 0, 66); person(p, 872, FLOOR - 6, 1.95, 'med', 'ready', face=-1, mood='calm', hold=held('bandage'))
        g = person(p, 440, FLOOR - 6, 1.95, 'sec', 'stand', walk=.62, face=1, mood='grit', hands=((-26, 27), (-30, 29)), lean=12); lying(p, grip(g.hand, 1.7, -1, -90, (22, 96))[0], FLOOR - 8, 1.7, 'you', 1, 'out', hands=((18, 92), (22, 96))); you(p, 170, 304)
        for i in range(3): p.poly([(520 + i * 26, 344), (534 + i * 26, 352), (520 + i * 26, 360)], mix(ROOM, MINT, .5 + .2 * i))
        p.dot(338, 96, 38, fill=BG); p.dot(338, 96, 33, fill=PAPER); p.box(326, 80, 334, 112, fill=DARK, r=2); p.box(342, 80, 350, 112, fill=DARK, r=2); p.box(384, 60, 640, 132, fill=(10, 28, 42), line=MINT, w=2.4, r=10); p.text(400, 82, 'The round waits', 23, INK, True); p.text(400, 112, '還在救你，回合先不結束', 20, MINT, True)
    return page('When you go down out there', '你在船外倒下的時候', [
        ('0:00', 'Trouble around you: two come out, armed.', '你被圍了：兩個人帶武器出來。', one),
        ('0:22', 'You go down. One covers, one brings you in.', '你倒下了：一個掩護，一個拖你回船。', two),
        ('0:48', 'First aid on the spot, before anything else.', '先就地急救，別的都等一下。', three),
        ('1:25', 'To the bed once the way is safe and there is time.', '路上安全、時間也夠，才把你送去病床。', four)])


# ---- the moving story ----

FPS, FW, FH, FS = 8, 960, 540, 100
TELL = [(0, '0:00', 'The guns open up.', '砲位先開火。'), (3.0, '0:12', 'A hole, and one is still at it: nobody goes in.', '破了洞，外面還有一隻：先不派人進去。'),
        (6.2, '0:19', 'Clear: one goes to weld. The gun keeps firing.', '清空了：一個人去補，砲繼續打。'), (SEALED, '0:36', 'Sealed, and the pumps win.', '補好了，水也抽乾了。')]


def moment(t):
    """One frame of breach.gif."""
    img = Image.new('RGB', (FW * SS, FH * SS), BG); p = Pen(img); q = look(p, -46, -34, .95); breach(q, t, names=(0, 1, 2)); at = lambda x, y: seen(p, q, (x, y)); inside = (0, 0, FW, FH - FS)
    if .4 <= t < 2.7: say(p, 108, 8, 'Battle stations!', '戰鬥崗位！', at(178, 256), 22, bounds=inside)
    if 3.4 <= t < 6.0: say(p, 440, 8, "There's one right by the leak.\nLeaving it for now!", '破洞外還有一隻，先不補！', at(520, 262), 22, bounds=inside)
    if 7.9 <= t < SEALED: tag(p, *at(420, 238), 'Standing by 待命', MINT, 17); tag(p, *at(716, 238), 'One welds 一個人補', AMBER, 17)
    if 6.4 <= t < 7.8: say(p, 420, 24, 'Beautiful! Got one!', '漂亮！打死一隻！', at(206, 256), 22, bounds=inside)
    if 10.8 <= t < 12.7: say(p, 730, 8, 'Done cleaning up after the breach!', '貨艙破洞，收尾完成！', at(738 - 224 * ease((t - 11.6) / 1.2), 266), 22, bounds=inside)
    _, time, en, zh = [c for c in TELL if t >= c[0]][-1]
    p.box(0, FH - FS, FW, FH, fill=(10, 28, 42)); p.box(0, FH - FS, FW, FH - FS + 3, fill=LINE); n = p.width(time, 25, True) + 26; p.box(18, FH - 82, 18 + n, FH - 42, fill=MINT, r=9); p.text(18 + n / 2, FH - 63, time, 25, BG, True, 'mm')
    p.text(n + 36, FH - 76, en, 26, INK, True); p.text(n + 36, FH - 45, zh, 24, PALE, True); p.text(FW - 16, FH - 13, NOTE, 15.5, SOFT, False, 'rm')
    return img.resize((FW, FH), Image.LANCZOS)


def paints():
    """The colours the film may not lose: the people's, the lights', the monsters'."""
    out = [BG, HULL, LINE, INK, SOFT, MINT, RED, GREEN, AMBER, WATER, SKIN, SHOE, STEEL, DEVICE, FIRE, FLAME, SPRAY, PAPER, DARK, TEAL, (10, 28, 42)]
    for c in [*PEOPLE.values(), mix(PEOPLE['mec'], STEEL, .35), mix(STEEL, PEOPLE['mec'], .25), (120, 156, 132), (236, 150, 140)]: out += [c, mix(c, BG, .4), mix(c, BG, .7), mix(c, PAPER, .35)]
    return out + [(70, 104, 96), (182, 206, 172), (196, 90, 90), (250, 206, 190), (92, 26, 40), (156, 212, 226), mix(SKIN, BG, .5), mix(PAPER, BG, .5), mix(PAPER, DARK, .5), mix(PAPER, TEAL, .5), mix(MINT, BG, .5), mix(AMBER, BG, .5), mix(FLAME, WATER, .5)]


def film(out):
    """The GIF: one palette for all frames, no dithering, and in each frame only what changed."""
    frames = [moment(i / FPS) for i in range(int(LOOP * FPS))]; some = frames[::9]; wall = Image.new('RGB', (FW, FH * len(some)))
    for i, f in enumerate(some): wall.paste(f, (0, FH * i))
    own = paints(); more = wall.quantize(255 - len(own), Image.Quantize.MEDIANCUT, dither=Image.Dither.NONE).getpalette()
    table = ([v for c in own for v in c] + more + [0] * 765)[:765]; pal = Image.new('P', (1, 1)); pal.putpalette(table + list(BG)); done = []; shown = None
    for f in frames:
        flat = f.quantize(palette=pal, dither=Image.Dither.NONE); pic = Image.frombytes('L', f.size, flat.tobytes()).point([*range(255), 0]); flat = flat.convert('RGB')
        if shown:  # what is the same, or as good as the same, is left see-through
            r, g, b = ImageChops.difference(flat, shown).split(); same = ImageChops.lighter(ImageChops.lighter(r, g), b).point([255] * 5 + [0] * 251)
            pic.paste(255, (0, 0), same); flat.paste(shown, (0, 0), same)
        shown = flat; keep = Image.frombytes('P', f.size, pic.tobytes()); keep.putpalette(table + [255, 0, 255]); done.append(keep)
    done[0].save(out, save_all=True, append_images=done[1:], duration=int(1000 / FPS), loop=0, optimize=False, disposal=1, transparency=255)
    data = one_table(open(out, 'rb').read()); open(out, 'wb').write(data)


def one_table(b):
    """A GIF without the colour table that Pillow repeats in every frame (each the same as the file's own)."""
    size = lambda flags: 3 * (2 << (flags & 7)); i = 13 + size(b[10]); table = b[13:i]; out = [b[:i]]
    while b[i] != 0x3b:
        start = i
        if b[i] == 0x21: i += 2
        else:
            i += 10; own = b[i - 1] & 128 and b[i:i + size(b[i - 1])]
            if own: i += len(own)
            out.append(b[start:start + 9] + bytes([b[start + 9] & 0x78]) if own == table else b[start:i]); start = i; i += 1
        while b[i]: i += b[i] + 1
        i += 1; out.append(b[start:i])
    return b''.join(out) + b';'


# ---- the replay of a real round ----

def rows(path, kind): return [c[1:] for c in (x.rstrip('\n').split('\t') for x in open(os.path.join(REPO, path), encoding='utf-8')) if c[0] == kind]


def wrap(p, s, size, wide, bold=False):
    """Lines no wider than wide; Latin breaks at spaces, Chinese anywhere but before a mark."""
    out, line = [], ''; s = re.sub(r'(\d) (m|s)\b', '\\1\u00a0\\2', s)
    for part in re.findall(r'[\u2e80-\uffff]|[^\u2e80-\uffff ]+| +', s):
        if line and p.width(line + part, size, bold) > wide and part not in '，。：、！' and part.strip(): out.append(line.strip()); line = ''
        line += part
    return out + [line.strip()]


def replay():
    img = Image.new('RGB', (W * SS, H * SS), BG); p = Pen(img); header(p, 'A real round, replayed', '真實回合重播', over='Drawn from the log of a real round (2.25.2)｜依真實回合紀錄繪製')
    k, x0, y0 = .47, 34, 108; X = lambda x: x0 + (x + 1840) * k; Y = lambda y: y0 + (548 - y) * k; data = 'tools/scenes/replay.tsv'
    sea(p, 0, HEAD, W, 646, 0, 41); hulls = [tuple(float(v) for v in r[1:5]) + (r[5] == '1',) for r in rows('tools/replay/boats/played.tsv', 'room')]
    box = lambda h, m=0: (X(h[0] - h[2] / 2) - m, Y(h[1] + h[3] / 2) - m, X(h[0] + h[2] / 2) + m, Y(h[1] - h[3] / 2) + m)
    for m, c in ((15, BG), (12, LINE), (9.5, HULL)):
        for h in hulls: p.box(*box(h, m), fill=c, r=m)
    for h in hulls:
        a, b, c, d = box(h); p.fade(a, b, c, d, (34, 78, 98) if not h[4] else (24, 74, 108), (20, 52, 70) if not h[4] else (16, 52, 84)); p.box(a, b, c, d, line=mix(HULL, LINE, .55), w=2 if h[2] > 40 else 1)
        if c - a > 60: p.line([(a, d - 2), (c, d - 2)], mix(HULL, LINE, .8), 2.4)
    for a, b, x, y, shut in rows('tools/replay/boats/played.tsv', 'way'):
        x, y = X(float(x)), Y(float(y)); one, two = (next(h for r, h in zip(rows('tools/replay/boats/played.tsv', 'room'), hulls) if r[0] == n) for n in (a, b))
        flat = abs(one[1] - two[1]) > (one[3] + two[3]) / 2 - 24; c = mix(AMBER, HULL, .45) if shut == '1' else mix(LINE, HULL, .3)
        p.box(*((x - 17, y - 4, x + 17, y + 4) if flat else (x - 3.5, y - 22, x + 3.5, y + 22)), fill=c, r=2)
    def home(x, y): return min((h for h in hulls if abs(x - h[0]) <= h[2] / 2 and abs(y - h[1]) <= h[3] / 2), key=lambda h: h[2] * h[3])
    for x, y, side, name in rows(data, 'room'):
        a, b, c, d = box(home(float(x), float(y))); p.text(*{'left': (a + 8, b + 25), 'right': (c - 8, b + 25), 'out': (a - 20, b - 100)}[side], name, 17.5, mix(SOFT, PAPER, .3), True, 'lm' if side == 'left' else 'rm')
    for x, y, up, aim in rows(data, 'gun'): turret(p, X(float(x)), Y(float(y)), float(aim), .62, 0, int(up))
    # what runs in the rooms: the reactor, the engine, the helm, the periscopes
    a, b, c, d = box(home(-816, 48)); p.box(a + 18, d - 66, a + 62, d - 3, fill=DEVICE, line=MINT, w=2.4, r=6); p.dot(a + 40, d - 35, 13, fill=MINT); p.glow(a + 40, d - 35, 40, MINT, .6)
    a, b, c, d = box(home(-1496, 0)); p.box(a + 26, d - 78, a + 130, d - 3, fill=DEVICE, line=BG, w=2.4, r=10); [p.line([(a + 78, d - 40), (a + 78 + 25 * math.cos(v), d - 40 + 25 * math.sin(v))], STEEL, 9) for v in (.4, 2.5, 4.6)]; p.dot(a + 78, d - 40, 7, fill=PAPER)
    a, b, c, d = box(home(1216, 272)); hx = X(1279); p.box(hx - 17, d - 34, hx + 17, d - 3, fill=DEVICE, line=BG, w=2, r=4); p.box(hx - 21, d - 55, hx + 21, d - 32, fill=(22, 84, 92), line=MINT, w=2, r=4)
    a, b, c, d = box(home(1512, -234)); bed(p, a + 150, d - 2, 110, 34); p.box(c - 62, d - 60, c - 22, d - 3, fill=PAPER, line=BG, w=2, r=5); p.line([(c - 50, d - 32), (c - 34, d - 32)], RED, 6); p.line([(c - 42, d - 40), (c - 42, d - 24)], RED, 6)
    kind = {'hole': SPRAY, 'foe': RED, **PEOPLE}; events = {e[0]: e for e in rows(data, 'event')}
    def number(x, y, n, r=14.5): p.dot(x, y, r + 3, fill=BG); p.dot(x, y, r, fill=kind[events[n][3]]); p.text(x, y - .5, n, r * 1.38, BG, True, 'mm')
    def label(x, y, n, name):
        """A name with the number of what he did, its middle at x."""
        w = p.width(name, 17.5, True) + 34; col = PEOPLE['you'] if name.startswith('YOU') else (8, 24, 36); p.box(x - w / 2 - 2, y - 14, x + w / 2 + 2, y + 14, fill=BG, r=12); p.box(x - w / 2, y - 12, x + w / 2, y + 12, fill=col, r=11)
        number(x - w / 2 + 11, y, n, 11.5); p.text(x - w / 2 + 28, y, name, 17.5, BG if col[0] > 99 else INK, True)
    # the enemies outside: which side is the log's, the distance is not to scale
    crawler(p, 1826, 588, .56, -1, 10, .3, True); crawler(p, 1716, 574, .56, -1, 4, 2.2); crawler(p, 1836, 318, .56, -1, 0, 1.0); crawler(p, 1808, 392, .56, -1, -8, 1.7); p.text(1908, 628, '32 m', 19, AMBER, True, 'rm'); p.text(1908, 272, '45 m', 19, AMBER, True, 'rm'); number(1838, 272, '1')
    s = .66
    for who, n, x, y, side, name, pose in rows(data, 'person'):
        x, y = float(x), float(y); a, b, c, d = box(home(x, y)) if pose != 'outside' else (0, 0, 0, 0); f = d - 4; u = X(x); at = u + float(side), f + 17
        if pose == 'scope': scope(p, u + 11, b, f - 58, .5); person(p, u - 8, f, s, who, 'scope', mood='grit', hip=25, feet=((12, 0), (18, 0)))
        elif pose == 'fuel': person(p, u, f, s, who, 'point', face=-1, mood='busy', hands=((26, 44), (34, 48)), hold=held('box', col=GREEN, w=9))
        elif pose == 'helm': person(p, u, f, s, who, 'ready', face=1 if who == 'you' else -1, mood='calm' if who == 'you' else 'busy')
        elif pose == 'stitch': person(p, u, f - 3, s, who, 'kneel', mood='busy', hold=held('bandage')); lying(p, u + 44, f, s, 'eng', -1, 'calm', hat=False, shirt=(168, 160, 150))
        elif pose == 'weld': person(p, u, f, s, who, 'weld', suit=True, mood='grit', hold=held('torch')); sparks(p, u + 32, f - 48, .3, 15); at = c + 74, d - 32
        elif pose == 'outside': person(p, u, Y(y), .8, who, 'swim', turn=-62, suit=True, mood='calm'); bubbles(p, u - 56, Y(y) - 14, .4, 6, 40); at = u + 104, Y(y) - 14
        label(*at, n, name)
    a, b, c, d = box(home(1112, -8)); crawler(p, c - 74, d - 30, .5, -1, 0, .7, True); number(c - 22, d - 72, '5', 13)
    a, b, c, d = box(home(600, 432)); number(c + 32, b - 5, '3', 13); p.text(c + 52, b - 5, 'holes 破洞 ×2 → ×4', 18, SPRAY, True)
    for x, y, way in ((a, b + 22, 1), (c, b + 30, -1), (a, b + 56, 1), (c, b + 74, -1)):  # water comes in through the hull
        p.poly([(x - way * 9, y - 8), (x + way * 2, y - 6), (x - way, y), (x + way * 3, y + 6), (x - way * 9, y + 9)], (32, 108, 148)); spray = curve((x - way * 4, y), (x + way * 13, y - 2), (x + way * 17, y + 17), 8); p.line(spray, SPRAY, 4); p.line(spray, PAPER, 1.4)
    p.shade([(12, 564), (430, 564), (430, 641), (12, 641)], BG, .8); p.text(24, 580, 'Times and rooms are from the log.', 18, PALE); p.text(24, 602, 'It does not say where in a room somebody stood.', 18, PALE); p.text(24, 626, '時間和房間照紀錄；站在房間的哪裡，紀錄沒寫。', 18, PALE)
    # the clock
    sec = lambda c: sum(int(v) * m for v, m in zip(c.split(':'), (3600, 60, 1))); t0, t1 = (sec(c) for c in rows(data, 'span')[0]); T = lambda c: 60 + (sec(c) - t0) / (t1 - t0) * 1800
    p.box(0, 646, W, H, fill=BG); p.box(0, 645, W, 648, fill=LINE); p.box(60, 692, 1860, 698, fill=(30, 66, 84), r=3)
    for i in range(0, t1 - t0 + 1, 20): v = 60 + i / (t1 - t0) * 1800; c = t0 + i; p.line([(v, 688), (v, 702)], SOFT, 2.4); p.text(v, 716, f'{c // 3600}:{c // 60 % 60:02}:{c % 60:02}', 17, SOFT, False, 'mm')
    for n, e in events.items(): p.box(T(e[1]), 691, max(T(e[2]), T(e[1]) + 8), 699, fill=kind[e[3]], r=4)
    for n, e in events.items(): number(T(e[1]), 671, n)
    for i, (n, e) in enumerate(events.items()):
        x, y = 12 + i % 4 * 475, 730 + i // 4 * 174; p.box(x, y, x + 467, y + 168, fill=(13, 36, 52), line=mix(kind[e[3]], BG, .45), w=2.4, r=13); number(x + 30, y + 27, n); p.text(x + 56, y + 27, e[1] + (f' → {e[2]}' if e[2] != e[1] else ''), 20.5, kind[e[3]], True)
        a = wrap(p, e[4], 26, 442, True); b = wrap(p, e[5], 23, 442, True); room_for(len(a) * 31 + len(b) * 28, 114, e[4]); v = y + 62
        for z in a: p.text(x + 15, v, z, 26, INK, True); v += 31
        v += 3
        for z in b: p.text(x + 15, v, z, 23, PALE, True); v += 28
    return img.resize((W, H), Image.LANCZOS)


STORIES = {'breach-in-a-fight': breach_story, 'broken-ribs': ribs_story, 'you-at-the-gun': gun_story, 'you-at-the-fabricator': fabricator_story, 'you-are-down': down_story, 'replay': replay}


def key():
    """What the pictures are made from, hashed as .githooks/doccheck.py does it."""
    one = lambda f: hashlib.sha256(open(os.path.join(REPO, f), 'rb').read().decode('utf-8-sig').replace('\r\n', '\n').encode()).hexdigest()
    return hashlib.sha256(''.join(one(f) + '\n' for f in SOURCES).encode('ascii')).hexdigest()


def main():
    if '--frame' in sys.argv:
        out = os.path.join(REPO, 'tools', 'work', 'scene-frame.png'); os.makedirs(os.path.dirname(out), exist_ok=True); moment(float(sys.argv[sys.argv.index('--frame') + 1])).save(out); print(out); return
    names = sys.argv[1:] or [*STORIES, 'breach']; os.makedirs(OUT, exist_ok=True); manifest = os.path.join(OUT, 'scenes.tsv')
    known = {r[0]: r for r in (x.split('\t') for x in open(manifest, encoding='utf-8').read().splitlines() if not x.startswith('#'))} if os.path.exists(manifest) else {}
    for n in names:
        f = os.path.join(OUT, n + ('.gif' if n == 'breach' else '.png'))
        if n == 'breach': film(f)
        elif n in STORIES: STORIES[n]().save(f, optimize=True)
        else: raise SystemExit(f'make-scenes: no picture called {n} (there are {", ".join(STORIES)} and breach)')
        size = os.path.getsize(f); known[os.path.basename(f)] = [os.path.basename(f), key(), str(size), '%dx%d' % Image.open(f).size]; print(f'scene: docs/images/scenes/{os.path.basename(f)} {size // 1024} KB')
        if size > LIMIT: raise SystemExit(f'make-scenes: {n} is over 1 MiB')
    lines = ['# docs/images/scenes/scenes.tsv: written by tools/make-scenes.py, checked by the pre-commit hook (DIAGRAMS).', '# file<TAB>key (sha256 over the hashes of ' + ', '.join(SOURCES) + ')<TAB>bytes<TAB>width x height']
    open(manifest, 'w', encoding='utf-8', newline='\n').write('\n'.join(lines + ['\t'.join(known[n]) for n in sorted(known) if os.path.exists(os.path.join(OUT, n))]) + '\n')


if __name__ == '__main__': main()
