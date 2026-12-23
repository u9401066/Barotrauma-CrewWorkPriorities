# The drawing helpers shared by make-preview.py (the Workshop preview) and make-scenes.py (the picture stories and the replay):
# the palette, a supersampling pen with a font per script, and the people, monsters and ship parts drawn with it. Everything is
# drawn here from simple shapes: no picture, texture or logo of the game or of a mod is read or copied.
#
# Needs Python 3.9+ with Pillow (pip install pillow) and Windows' fonts.
import functools, math, os, random, re
from PIL import Image, ImageDraw, ImageFont

FONTS = os.path.join(os.environ.get('WINDIR', 'C:/Windows'), 'Fonts')
SS = 2
BG, HULL, ROOM, LINE = (7, 20, 33), (20, 48, 66), (13, 34, 50), (58, 110, 128)
INK, SOFT, MINT = (240, 248, 252), (160, 200, 208), (108, 236, 202)
RED, GREEN, AMBER, WATER = (240, 92, 84), (92, 214, 128), (250, 184, 72), (48, 120, 190)
SKIN, SHOE, STEEL, DEVICE = (245, 214, 188), (34, 50, 66), (142, 164, 174), (36, 74, 92)
FIRE, FLAME, SPRAY, PAPER = (244, 120, 50), (252, 214, 90), (110, 180, 236), (246, 250, 252)
PEOPLE = {'mec': (244, 146, 66), 'eng': (246, 214, 80), 'med': (238, 110, 130), 'ast': (120, 206, 120), 'sec': (96, 150, 246), 'you': (190, 130, 236)}


def mix(a, b, k): return tuple(round(x + (y - x) * k) for x, y in zip(a, b))


@functools.lru_cache(maxsize=None)
def font(size, bold=False, cjk=False):
    """bold: False, True, or 'black' for the sound words (Latin only; Chinese has no heavier cut)."""
    name = ('msjhbd.ttc' if bold else 'msjh.ttc') if cjk else ('seguibl.ttf' if bold == 'black' else 'segoeuib.ttf' if bold else 'segoeui.ttf')
    return ImageFont.truetype(os.path.join(FONTS, name), int(size * SS))


class Pen:
    """Draws in the picture's own units on a supersampled image; ox, oy and k move and scale what it draws (a camera)."""
    def __init__(self, img, ox=0, oy=0, k=1): self.img, self.d, self.ox, self.oy, self.k = img, ImageDraw.Draw(img), ox, oy, k
    def px(self, x, y): return ((x * self.k + self.ox) * SS, (y * self.k + self.oy) * SS)
    def wide(self, w): return int(w * self.k * SS)
    def box(self, x0, y0, x1, y1, fill=None, line=None, w=1, r=0):
        self.d.rounded_rectangle([*self.px(x0, y0), *self.px(x1, y1)], radius=r * self.k * SS, fill=fill, outline=line, width=self.wide(w))
    def dot(self, x, y, r, fill=None, line=None, w=1): self.d.ellipse([*self.px(x - r, y - r), *self.px(x + r, y + r)], fill=fill, outline=line, width=self.wide(w))
    def line(self, pts, fill, w=1): self.d.line([self.px(x, y) for x, y in pts], fill=fill, width=self.wide(w), joint='curve')
    def poly(self, pts, fill): self.d.polygon([self.px(x, y) for x, y in pts], fill=fill)
    def runs(self, s): return [(m.group(0), m.group(0)[0] > '\u2e7f') for m in re.finditer(r'[\u2e80-\uffff]+|[^\u2e80-\uffff]+', s)]
    def width(self, s, size, bold=False): return sum(self.d.textlength(t, font=font(size * self.k, bold, c)) for t, c in self.runs(s)) / SS / self.k
    def text(self, x, y, s, size, fill=INK, bold=False, anchor='lm'):
        """Latin and Chinese runs each in their font; returns the width."""
        total = self.width(s, size, bold)
        x -= total / 2 if anchor[0] == 'm' else total if anchor[0] == 'r' else 0
        for t, c in self.runs(s):
            f = font(size * self.k, bold, c)
            self.d.text(self.px(x, y), t, font=f, fill=fill, anchor='lm')
            x += self.d.textlength(t, font=f) / SS / self.k
        return total

    # Light and see-through shapes, for the pictures that are more than flat areas.
    def glow(self, x, y, r, col, a=1.0):
        """A soft round light."""
        n = max(2, self.wide(2 * r)); cx, cy = self.px(x, y)
        self.img.paste(col, (int(cx - n / 2), int(cy - n / 2)), _halo(n, round(a, 3)))
    def fade(self, x0, y0, x1, y1, top, bottom):
        """A box that goes from one colour at its top to another at its bottom."""
        (a, b), (c, d) = self.px(x0, y0), self.px(x1, y1); size = (max(1, int(c) - int(a)), max(1, int(d) - int(b)))
        self.img.paste(Image.composite(Image.new('RGB', size, bottom), Image.new('RGB', size, top), Image.linear_gradient('L').resize(size, Image.BILINEAR)), (int(a), int(b)))
    def shade(self, pts, col, a=0.5):
        """A see-through shape."""
        at = [self.px(x, y) for x, y in pts]
        x0, y0 = max(0, int(min(x for x, _ in at))), max(0, int(min(y for _, y in at)))
        x1, y1 = min(self.img.width, int(max(x for x, _ in at)) + 1), min(self.img.height, int(max(y for _, y in at)) + 1)
        if x1 <= x0 or y1 <= y0: return
        mask = Image.new('L', (x1 - x0, y1 - y0)); ImageDraw.Draw(mask).polygon([(x - x0, y - y0) for x, y in at], fill=round(255 * a))
        self.img.paste(col, (x0, y0), mask)


@functools.lru_cache(maxsize=256)
def _halo(n, a): return Image.radial_gradient('L').resize((n, n), Image.BILINEAR).point([round(max(0, 1 - v / 181) ** 1.8 * 255 * a) if v < 181 else 0 for v in range(256)])


def figure(p, x, y, col, t, walking=False, working=False, down=False):
    """The small person of the preview, 50 units tall."""
    if down:
        p.box(x - 20, y - 11, x + 8, y - 2, fill=col, r=4); p.dot(x + 15, y - 7, 6.5, fill=SKIN); return
    swing = 5 * math.sin(t * 14) if walking else 0
    p.line([(x - 3, y - 14), (x - 4 + swing, y - 1)], SHOE, 4.5); p.line([(x + 3, y - 14), (x + 4 - swing, y - 1)], SHOE, 4.5)
    p.box(x - 8, y - 33, x + 8, y - 12, fill=col, r=5)
    arm = 3 * math.sin(t * 18) if working else 0
    p.line([(x + 5, y - 28), (x + (15 if working else 11), y - (24 if working else 16) + arm)], col, 4.5)
    p.dot(x, y - 41, 8, fill=SKIN); p.box(x - 8.5, y - 50, x + 8.5, y - 42, fill=col, r=4)


# ---- figures with joints ----

class Rig:
    """Shapes in a figure's own units (0,0 at its feet, up is positive), turned, mirrored and scaled together. What is drawn
    between two flush() calls gets one dark line around the whole, which keeps the figures apart from each other and the wall."""
    def __init__(self, p, x, y, k=1.0, face=1, turn=0.0, about=(0, 0), line=2.4):
        self.p, self.x, self.y, self.k, self.face, self.about, self.line, self.todo = p, x, y, k, face, about, line, []
        self.c, self.s = math.cos(math.radians(turn)), math.sin(math.radians(turn))
    def at(self, u, v):
        """The place in the picture of a point of the figure."""
        a, b = self.about; u, v = u - a, v - b
        u, v = u * self.c + v * self.s + a, -u * self.s + v * self.c + b
        return (self.x + self.face * u * self.k, self.y - v * self.k)
    def limb(self, pts, w, col): self.todo.append(('limb', pts, w, col)); return self
    def shape(self, pts, col, r=0.0): self.todo.append(('shape', pts, r, col)); return self
    def disc(self, u, v, r, col, high=None):
        h = high or r
        if h == r: return self.limb([(u, v)], 2 * r, col)
        return self.shape([(u + r * math.cos(a * math.tau / 28), v + h * math.sin(a * math.tau / 28)) for a in range(28)], col)
    def _draw(self, kind, pts, w, col, more):
        at = [self.at(u, v) for u, v in pts]
        r = ((w / 2 if kind == 'limb' else w) + more) * self.k
        if kind == 'shape': self.p.poly(at, col); at = at + at[:1]
        if r > 0:
            if len(at) > 1: self.p.d.line([self.p.px(x, y) for x, y in at], fill=col, width=math.ceil(2 * r * self.p.k * SS) + 1, joint='curve')
            for x, y in at: self.p.dot(x, y, r, fill=col)
    def flush(self, line=None, col=BG):
        more = self.line if line is None else line
        if more: [self._draw(k, pts, w, col, more) for k, pts, w, _ in self.todo]
        for k, pts, w, c in self.todo: self._draw(k, pts, w, c, 0)
        self.todo = []
        return self


def smooth(pts, n=2):
    """The same outline without its corners."""
    for _ in range(n): pts = [q for a, b in zip(pts, pts[1:] + pts[:1]) for q in (mix2(a, b, .25), mix2(a, b, .75))]
    return pts


def mix2(a, b, k): return (a[0] + (b[0] - a[0]) * k, a[1] + (b[1] - a[1]) * k)


def bend(a, b, reach, side):
    """The joint between a and b of a limb of two equal bones (reach: both together); side picks which way it bends."""
    d = math.dist(a, b) or 1e-6
    if d >= reach: return ((a[0] + b[0]) / 2, (a[1] + b[1]) / 2)
    h = math.sqrt((reach / 2) ** 2 - (d / 2) ** 2) * side
    return ((a[0] + b[0]) / 2 - (b[1] - a[1]) / d * h, (a[1] + b[1]) / 2 + (b[0] - a[0]) / d * h)


def stride(phase, step=11.0, lift=6.0):
    """The feet of someone walking (phase in turns)."""
    a = phase * math.tau
    return ((step * math.sin(a), max(0, lift * math.cos(a))), (-step * math.sin(a), max(0, -lift * math.cos(a))))


POSES = {  # hands (far, near), feet (far, near), hip height, lean (degrees, forward is positive)
    'stand': (((-12, 34), (13, 33)), ((-5, 0), (6, 0)), 31, 0),
    'ready': (((16, 42), (20, 38)), ((-9, 0), (9, 0)), 29, 5),
    'point': (((-13, 34), (36, 66)), ((-7, 0), (8, 0)), 31, 3),
    'cheer': (((-31, 82), (33, 84)), ((-8, 0), (8, 0)), 31, 0),
    'aim': (((30, 58), (17, 55)), ((-10, 0), (10, 0)), 29, 4),
    'scope': (((22, 64), (22, 58)), ((8, 2), (14, 2)), 19, 8),
    'weld': (((16, 46), (29, 61)), ((-9, 0), (10, 0)), 29, 3),
    'carry': (((20, 45), (20, 40)), ((-6, 0), (7, 0)), 30, -4),
    'kneel': (((22, 17), (26, 14)), ((-15, 0), (13, 0)), 15, 16),
    'press': (((27, 12), (24, 12)), ((-15, 0), (6, 0)), 15, 34),
    'operate': (((28, 45), (31, 47)), ((-6, 0), (7, 0)), 31, 12),
    'lie': (((-10, 40), (12, 36)), ((-5, 0), (5, 0)), 31, 0),
    'swim': (((4, 74), (17, 76)), ((-8, 2), (6, 6)), 32, 0),
}


def person(p, x, y, k, who, pose='stand', face=1, turn=0.0, t=0.0, mood='calm', suit=False, hands=None, feet=None, hip=None, lean=None, hold=None, walk=None, head=0.0, hat=True, shirt=None):
    """One of the crew, about 100 units tall times k, feet at x, y. who: a key of PEOPLE. mood: calm, glad, alarm, grit, out or
    busy. hold(rig, near hand, far hand) draws what is in the hands. walk: the phase of the step (None: standing).
    Returns the rig, with .hand, .far, .head and .top as places in the picture."""
    col = shirt or PEOPLE[who]; dark, pale = mix(col, BG, .38), mix(col, PAPER, .35)
    (far, near), (ff, nf), ph, pl = POSES[pose]
    far, near = hands or (far, near); ff, nf = feet or (ff, nf); ph = ph if hip is None else hip; pl = pl if lean is None else lean
    if walk is not None:
        ff, nf = stride(walk); ph -= 1.5 * abs(math.sin(walk * math.tau))
        if hands is None and pose == 'stand': s = 13 * math.sin(walk * math.tau); far, near = (s - 2, 36), (4 - s, 35)
    g = Rig(p, x, y, k, face, turn, about=(0, ph) if turn else (0, 0))
    c, s = math.cos(math.radians(pl)), math.sin(math.radians(pl))
    up = lambda u, v: (u * c + (v - ph) * s, ph - u * s + (v - ph) * c)
    neck, crown = ph + 27, ph + 46
    body = mix(col, STEEL, .35) if suit else col; leg = mix(body, BG, .45) if suit else SHOE; boot = mix(leg, BG, .35)
    # the far arm and the legs
    sh = up(-5, ph + 23); g.limb([sh, bend(sh, far, 29, -1), far], 8.5, dark).disc(*far, 4.6, mix(SKIN, BG, .2) if not suit else dark).flush()
    for foot, hipx, shade in ((ff, -4.5, mix(leg, BG, .3)), (nf, 4.5, leg)):
        top = (hipx, ph + 1); g.limb([top, bend(top, (foot[0], foot[1] + 4), 33 if ph > 20 else 27, 1), (foot[0], foot[1] + 4)], 10 if suit else 9, shade)
        g.limb([(foot[0] - 1, foot[1] + 3.2), (foot[0] + 5, foot[1] + 2.8)], 7 if suit else 6, boot)
    g.flush()
    if suit: g.shape([up(-19, ph + 3), up(-13, ph + 3), up(-13, ph + 25), up(-19, ph + 25)], STEEL, 3).flush(); g.limb([up(-19, ph + 20), up(-13, ph + 20)], 3, AMBER).flush(0)
    # the body
    wide = 9.5 if suit else 8
    g.shape([up(-wide, ph), up(wide, ph), up(wide + 1, neck - 4), up(-wide - 1, neck - 4)], body, 4.5).flush()
    g.limb([up(-wide - 3, ph + 4), up(wide + 3, ph + 4)], 4.5, mix(body, BG, .45)).flush(0)
    if who == 'med' and not suit: g.limb([up(-1, ph + 15), up(8, ph + 15)], 3.4, PAPER).limb([up(3.5, ph + 10.5), up(3.5, ph + 19.5)], 3.4, PAPER).flush(0)
    if who == 'sec' and not suit: g.shape([up(-7, ph + 9), up(8, ph + 9), up(8, ph + 21), up(-7, ph + 21)], mix(col, BG, .5), 2).flush(0)
    if who in ('mec', 'eng') and not suit: g.limb([up(-6, ph + 5), up(-6, neck - 2)], 3.2, mix(col, BG, .5)).limb([up(6, ph + 5), up(6, neck - 2)], 3.2, mix(col, BG, .5)).flush(0)
    if who == 'you' and not suit: g.disc(*up(6, ph + 19), 2.2, AMBER).limb([up(0, ph + 8), up(0, neck - 2)], 1.6, dark).flush(0)
    # the head
    hx, hy = 1.5, crown; r = 16.5
    def h(u, v):
        a = math.radians(head); return up(hx + u * math.cos(a) + v * math.sin(a), hy - u * math.sin(a) + v * math.cos(a))
    if suit:
        g.disc(*h(0, 1), 21, mix(STEEL, col, .25)).flush(); g.disc(*h(4, 1), 16.6, mix(STEEL, BG, .45)).flush(0); g.disc(*h(4.5, 1), 14.6, (156, 212, 226)).flush(0); g.disc(*h(4.5, -1), 11.6, SKIN).flush(0)
    else: g.disc(*h(0, 0), r, SKIN).flush()
    e = 4.8 if suit else 5.6; ox = 5.5 if suit else 6
    def f(u, v): return h(u, v - (0 if suit else 2.6))
    ink = (30, 38, 52)
    if mood == 'out':
        for q in (-e, e): g.limb([f(ox + q - 2, 3), f(ox + q + 2, -1)], 1.7, ink).limb([f(ox + q - 2, -1), f(ox + q + 2, 3)], 1.7, ink)
        g.limb([f(ox - 3, -8), f(ox + 3, -7)], 1.7, ink)
    elif mood == 'glad':
        for q in (-e, e): g.limb([f(ox + q - 2.6, .5), f(ox + q, 3), f(ox + q + 2.6, .5)], 1.8, ink)
        g.shape([f(ox - 4.5, -5), f(ox + 4.5, -5), f(ox + 2.5, -9.5), f(ox - 2.5, -9.5)], (150, 50, 60), .8)
    else:
        big = 1.25 if mood == 'alarm' else 1.0; blink = 0.15 if mood != 'alarm' and (t * .37 + ord(who[0]) * .13) % 1 < .04 else 1.0
        for q in (-e, e): g.disc(*f(ox + q, 1), 2.1 * big, ink, 3.2 * big * blink)
        if mood == 'grit':
            g.limb([f(ox - e - 3, 7), f(ox - e + 3, 4.6)], 2, ink).limb([f(ox + e - 3, 4.6), f(ox + e + 3, 7)], 2, ink).limb([f(ox - 3.5, -7.5), f(ox + 3.5, -7.5)], 2, ink)
        elif mood == 'alarm':
            g.limb([f(ox - e - 2.6, 6.8), f(ox - e + 2, 8.4)], 1.7, ink).limb([f(ox + e - 2, 8.4), f(ox + e + 2.6, 6.8)], 1.7, ink).disc(*f(ox, -8), 3, (120, 40, 52), 3.8)
        elif mood == 'busy': g.limb([f(ox - 2.5, -7), f(ox + 2.5, -7)], 1.8, ink)
        else: g.limb([f(ox - 3.4, -6), f(ox, -7.6), f(ox + 3.4, -6)], 1.8, ink)
    g.flush(0)
    if not suit and mood != 'out': g.disc(*f(ox - e - 3, -4.5), 2.4, mix(SKIN, RED, .28), 1.6).disc(*f(ox + e + 3, -4.5), 2.2, mix(SKIN, RED, .28), 1.6).flush(0)
    if suit: g.limb([h(9, 10), h(12.5, 6.5)], 2.2, PAPER).flush(0)
    elif hat: _hat(g, h, who, col, dark, pale, r)
    if hold: hold(g, near, far)
    # the near arm
    sh = up(6, ph + 22); g.limb([sh, bend(sh, near, 29, -1), near], 9, body if suit else mix(col, PAPER, .08)).disc(*near, 5, SKIN if not suit else mix(body, BG, .3)).flush()
    g.hand, g.far, g.head, g.top, g.chest = g.at(*near), g.at(*far), g.at(*h(0, 0)), g.at(*h(0, 24)), g.at(*up(0, ph + 14))
    return g


def _hat(g, h, who, col, dark, pale, r):
    dome = [h((r + 1.4) * math.cos(math.radians(a)), 5.4 + (r - 3) * math.sin(math.radians(a))) for a in range(0, 181, 9)]
    g.shape(dome, col if who != 'med' else PAPER, .8)
    if who in ('mec', 'eng'): g.limb([h(-r - 1, 6.6), h(r + 7, 6.6)], 4, col).flush(); g.limb([h(0, 8), h(0, r + 1)], 4, pale).flush(0)
    elif who == 'med': g.limb([h(-r, 6.8), h(r + 1, 6.8)], 4.4, col).flush(); g.limb([h(1, 13.2), h(8, 13.2)], 2.6, RED).limb([h(4.5, 10), h(4.5, 16.4)], 2.6, RED).flush(0)
    elif who == 'sec': g.limb([h(-r - 1, 6.8), h(r + 2, 6.8)], 5.4, dark).flush(); g.limb([h(2, 6.8), h(r + 1, 6.8)], 2.6, (176, 222, 244)).flush(0)
    elif who == 'you': g.limb([h(-r, 7), h(r, 7)], 5, dark).limb([h(6, 5.8), h(r + 8, 5.2)], 3.6, dark).flush(); g.disc(*h(5, 13.4), 3.1, AMBER).flush(0)
    else: g.limb([h(-r - .5, 7), h(r + .5, 7)], 5.4, pale).disc(*h(0, r + 5.5), 4.4, pale).flush()


def crawler(p, x, y, k=1.0, face=1, turn=0.0, t=0.0, bite=False, hurt=False):
    """A sea monster of our own: about 150 units long, its head at x, y."""
    g = Rig(p, x, y, k, face, turn, line=2.6)
    skin, back, pale = ((236, 150, 140), (196, 90, 90), (250, 206, 190)) if hurt else ((120, 156, 132), (70, 104, 96), (182, 206, 172))
    spine = [(-13 * i, 7 * math.sin(t * 7 - i * .62) * min(1, i / 3)) for i in range(12)]
    size = [19, 21, 20, 18.5, 17, 15, 12.5, 10, 7.5, 5.5, 4, 2.6]
    for i in (3, 5, 7):  # the legs
        u, v = spine[i]; w = 8 * math.sin(t * 9 + i)
        g.limb([(u, v - 6), (u + 6 + w, v - size[i] - 11), (u + 15 + w, v - size[i] - 20)], 5.4, back)
    for i in range(1, 10):  # the fins on its back
        u, v = spine[i]; s = size[i]; g.shape([(u - 8, v + s * .7), (u + 6, v + s * .7), (u - 9, v + s + 9)], back, .6)
    u, v = spine[-1]; g.shape([(u + 5, v), (u - 18, v + 15), (u - 11, v), (u - 18, v - 13)], back, 1)
    for (u, v), s in reversed(list(zip(spine, size))): g.disc(u, v, s, skin)
    g.flush()
    for (u, v), s in list(zip(spine, size))[1:9]: g.disc(u - 1, v - s * .5, s * .5, pale, s * .34)
    for (u, v), s in list(zip(spine, size))[2:9:2]: g.disc(u, v + s * .42, s * .22, back)
    g.flush(0)
    gape = 13 if bite else 5 + 2 * math.sin(t * 9)
    g.shape([(0, 14), (27, 12), (36, 3 + gape * .5), (4, 1)], skin, 3).shape([(0, -13), (24, -13 - gape * .5), (32, -4 - gape * .7), (4, -1)], skin, 3).flush()
    g.shape([(5, 2), (33, 3 + gape * .5), (30, -4 - gape * .6), (5, -2)], (92, 26, 40), .5).flush(0)
    for i in range(4):
        u = 13 + 6 * i
        g.shape([(u - 2.6, 3 + gape * .11 * i), (u + 2.6, 3.4 + gape * .11 * i), (u + .6, -4 + gape * .1 * i)], PAPER)
        g.shape([(u - 2.4, -3.4 - gape * .13 * i), (u + 2.4, -3.6 - gape * .13 * i), (u + .8, 3 - gape * .16 * i)], PAPER)
    g.flush(0); a, b = g.at(10, 11)
    p.glow(a, b, 16 * k, AMBER, .75); g.disc(10, 11, 5, AMBER).flush(1.6); g.disc(12, 11, 2, (60, 16, 20), 4.2).flush(0)
    if hurt:
        for a in (.4, 1.5, 2.6): g.limb([(8 + 27 * math.cos(a), 6 + 27 * math.sin(a)), (8 + 39 * math.cos(a), 6 + 39 * math.sin(a))], 4, FLAME)
        g.flush(0)
    return g


def leviathan(p, x, y, k=1.0, face=1, t=0.0):
    """The huge one, also our own: its head about 300 units long at x, y, the rest is behind in the dark."""
    g = Rig(p, x, y, k, face, 4 * math.sin(t * 1.5), line=4)
    skin, back, pale = (128, 74, 104), (82, 44, 74), (182, 122, 140)
    for i, (v, n) in enumerate(((62, 250), (20, 300), (-28, 280), (-66, 230))):  # arms trailing behind
        pts = [(-90 - n * j / 9, v * (1 + j * .09) + 20 * math.sin(t * 2 + j * .8 + i * 1.7) * j / 9) for j in range(10)]
        for j in range(9): g.limb([pts[j], pts[j + 1]], 38 - 3.6 * j, back)
    g.flush()
    for i in range(6): g.shape([(-128 + 34 * i, 74 + 4 * i - (i == 5) * 10), (-100 + 34 * i, 74 + 4 * i - (i == 5) * 10), (-134 + 34 * i, 122 + 3 * i - (i > 3) * 14)], back, 2)
    g.shape(smooth([(-150, 40), (-110, 84), (-20, 98), (70, 82), (150, 34), (164, 14), (60, 8), (-6, 0), (60, -22), (146, -46), (124, -72), (40, -92), (-60, -88), (-130, -56)]), skin, 8).flush()
    g.shape(smooth([(-140, -20), (-60, -58), (40, -66), (124, -56), (40, -82), (-60, -80), (-128, -48)]), pale, 3).flush(0)
    g.shape([(-12, 0), (62, 14), (164, 16), (142, -44), (62, -22)], (70, 18, 36), 2).flush(0)
    for i in range(9):
        u = 40 + 13.4 * i
        g.shape([(u - 6, 14), (u + 6, 15), (u + 1, -8 - (i % 2) * 5)], PAPER, .6)
        if i < 8: g.shape([(u - 6, -20 - 2.6 * i), (u + 6, -22 - 2.6 * i), (u + 1, 0 - 2 * i)], PAPER, .6)
    g.flush(0)
    for u, v, r in ((60, 56, 13), (92, 44, 9), (30, 62, 9)):
        a, b = g.at(u, v); p.glow(a, b, r * 3.6 * k, RED, .8); g.disc(u, v, r, FLAME).flush(3); g.disc(u + 3, v, r * .3, (60, 10, 20), r * .8).flush(0)
    for u, v, r in ((-60, 40, 13), (-20, 62, 9), (-96, 10, 10), (-40, 0, 11), (-84, 56, 7)): g.disc(u, v, r, mix(skin, back, .55))
    g.flush(0)
    return g


# ---- the sea and the ship ----

def sea(p, x0, y0, x1, y1, t=0.0, seed=1, top=(16, 74, 104), bottom=(6, 24, 44), rays=True):
    """Open water with light from above, floating specks and bubbles."""
    p.fade(x0, y0, x1, y1, top, bottom); r = random.Random(seed); w, h = x1 - x0, y1 - y0
    if rays:
        for i in range(5):
            a = x0 + w * (i + .4 * r.random()) / 4.6; n = w * (.03 + .05 * r.random())
            p.shade([(a, y0), (a + n, y0), (a + n * 2.4 - h * .5, y1), (a - h * .5 - n, y1)], (120, 210, 220), .055)
    for i in range(int(w * h / 9000)):
        a, b, s = x0 + w * r.random(), r.random(), .6 + 1.6 * r.random()
        p.dot(a, y0 + h * ((b - t * .01 * s) % 1), s, fill=mix(top, (170, 226, 232), .35 + .3 * r.random()))


def bubbles(p, x, y, t, n=7, high=90, seed=3):
    r = random.Random(seed)
    for i in range(n):
        u = (t * (.35 + .3 * r.random()) + r.random()) % 1; a = x + 14 * (r.random() - .5) + 5 * math.sin(u * 9 + i); s = 1.8 + 3.4 * r.random()
        p.dot(a, y - high * u, s, line=(168, 222, 236), w=1.3)


def room(p, x0, y0, x1, y1, tint=ROOM, name=None, lamp=True, seams=True):
    """A room seen from the side: back wall, a pipe under the ceiling, a lamp, the floor."""
    p.fade(x0, y0, x1, y1, mix(tint, (90, 170, 184), .2), mix(tint, BG, .25)); w = x1 - x0
    if seams:
        for i in range(1, max(2, round(w / 74))): a = x0 + w * i / max(2, round(w / 74)); p.line([(a, y0 + 8), (a, y1 - 8)], mix(tint, BG, .35), 1.6)
    p.line([(x0, y0 + 17), (x1, y0 + 17)], mix(tint, LINE, .75), 6); p.line([(x0, y0 + 15), (x1, y0 + 15)], mix(tint, SOFT, .42), 1.6)
    for a in range(int(x0) + 30, int(x1) - 10, 96): p.box(a, y0 + 11, a + 9, y0 + 23, fill=mix(tint, LINE, .95), r=2)
    if lamp:
        a = (x0 + x1) / 2
        p.shade([(a - 13, y0 + 26), (a + 13, y0 + 26), (a + 74, y1), (a - 74, y1)], (255, 236, 180), .07); p.glow(a, y0 + 28, 46, (255, 226, 160), .55); p.box(a - 15, y0 + 20, a + 15, y0 + 27, fill=FLAME, r=3)
    p.box(x0, y1 - 7, x1, y1, fill=mix(HULL, BG, .2)); p.line([(x0, y1 - 7), (x1, y1 - 7)], mix(HULL, LINE, .7), 2)
    if name: p.text(x0 + 12, y0 + 37, name, 15, mix(tint, SOFT, .8))


def rivets(p, x0, x1, y, col=LINE, gap=26):
    for a in range(int(x0), int(x1), gap): p.dot(a, y, 2.2, fill=col)


def door(p, x, y0, y1, shut=1.0, light=GREEN):
    """A sliding door in a wall: shut 1 closed, 0 up in the ceiling."""
    p.box(x - 11, y0, x + 11, y1, fill=mix(HULL, BG, .45)); b = y0 + (y1 - y0) * shut
    if shut > .05:
        p.box(x - 7, y0, x + 7, b, fill=mix(STEEL, HULL, .45), line=mix(STEEL, BG, .5), w=1.6, r=2)
        for v in range(int(y0) + 18, int(b) - 8, 26): p.line([(x - 6, v), (x + 6, v + 5)], mix(AMBER, HULL, .35), 4)
    p.dot(x, y0 - 9, 4, fill=light); p.glow(x, y0 - 9, 15, light, .6)


def turret(p, x, y, aim=-20.0, k=1.0, flash=0.0, up=1, col=STEEL):
    """A deck gun on the hull at x, y; aim in degrees (0 to the right, negative upwards). Returns the muzzle."""
    a = math.radians(aim); ux, uy = math.cos(a), math.sin(a); cy = y - 21 * k * up
    back = -7 * k * max(0, flash); n = 78 * k
    at = lambda s, o=0: (x + ux * (s + back) - uy * o, cy + uy * (s + back) + ux * o)
    for w, c in ((22 * k, BG), (17 * k, col)): p.line([at(4 * k), at(n)], c, w)
    p.line([at(6 * k, -5 * k), at(n, -5 * k)], mix(col, PAPER, .45), 3 * k); p.line([at(n - 13 * k), at(n + 3 * k)], BG, 25 * k); p.line([at(n - 11 * k), at(n + 1 * k)], mix(col, BG, .3), 21 * k)
    p.dot(x, cy, 25 * k, fill=BG); p.dot(x, cy, 22 * k, fill=mix(col, HULL, .35)); p.dot(x, cy, 13 * k, fill=mix(col, BG, .45)); p.dot(x - 4 * k, cy - 5 * k, 4 * k, fill=mix(col, PAPER, .4))
    lo, hi = sorted((y - 4 * k * up, y + 9 * k * up)); p.box(x - 33 * k, lo, x + 33 * k, hi, fill=mix(col, HULL, .55), line=BG, w=2.2 * k, r=4 * k)
    mx, my = at(n + 4 * k)
    if flash > 0:
        p.glow(mx, my, 84 * k * flash, FLAME, .85)
        for r, c in ((40, FIRE), (27, FLAME), (13, PAPER)): star(p, mx + ux * 13 * k, my + uy * 13 * k, r * k * flash, c, 9, aim)
    return mx, my


def star(p, x, y, r, col, n=8, turn=0.0, inner=.45):
    p.poly([(x + (r if i % 2 == 0 else r * inner) * math.cos(math.radians(turn) + i * math.pi / n), y + (r if i % 2 == 0 else r * inner) * math.sin(math.radians(turn) + i * math.pi / n)) for i in range(2 * n)], col)


def tracer(p, a, b, u, col=FLAME, n=.16):
    """A shot on its way from a to b, u of the way there."""
    at = lambda s: (a[0] + (b[0] - a[0]) * s, a[1] + (b[1] - a[1]) * s); u0 = max(0, u - n)
    p.glow(*at(u), 20, col, .7); p.line([at(u0), at(u)], mix(col, WATER, .5), 7); p.line([at((u0 + u) / 2), at(u)], PAPER, 4)


def flood(p, x0, x1, y0, y1, t=0.0, a=.62):
    """Water standing in a room up to y0."""
    if y1 - y0 < 1: return
    top = [(x0 + (x1 - x0) * i / 30, y0 + 2.6 * math.sin(i * .8 + t * 6)) for i in range(31)]
    p.shade(top + [(x1, y1), (x0, y1)], WATER, a); p.line(top, SPRAY, 2.6)


def spout(p, pts, t=0.0, w=15.0):
    """Water shooting in through a hole along pts."""
    p.line(pts, mix(WATER, SPRAY, .4), w); p.line(pts, SPRAY, w * .62); p.line(pts, PAPER, w * .2); x, y = pts[-1]
    for i in range(9): p.dot(x + 25 * math.cos(i * 2.4 + t * 9), y - 5 - 13 * abs(math.sin(i * 1.7 + t * 11)), 2 + i % 3, fill=(176, 220, 246))


def sparks(p, x, y, t, r=26, n=11):
    p.glow(x, y, r * 1.9, (190, 226, 255), .8)
    for i in range(n):
        a = i * 2.399 + t * 5; d = r * (.35 + .65 * ((i * .37 + t * 2.6) % 1)); p.line([(x + d * .5 * math.cos(a), y + d * .5 * math.sin(a)), (x + d * math.cos(a), y + d * math.sin(a))], FLAME, 2.4)
    star(p, x, y, 9, PAPER, 6, t * 200)
