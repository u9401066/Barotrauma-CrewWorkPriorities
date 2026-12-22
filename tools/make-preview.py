# Draws the Workshop preview: workshop/preview.gif (an animated diagram, 640x640) and CrewWorkPriorities/PreviewImage.png
# (one frame of the same scene beside the title, 1280x720). Both say that they are a diagram, not gameplay
# (Constitution Art. 24). It never writes into the game folder.
#
#   python tools/make-preview.py            both
#   python tools/make-preview.py --frame 5  only one frame of the animation (second 5) as tools/work/preview-frame.png
#
# Needs Python 3.9+ with Pillow (pip install pillow) and Windows' fonts. The game and Steam take a preview of at most 1 MiB.
import math, os, re, sys
from PIL import Image, ImageDraw, ImageFont

REPO = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
FONTS = os.path.join(os.environ.get('WINDIR', 'C:/Windows'), 'Fonts')
SS, W, H, FPS, LOOP = 2, 640, 640, 8, 12.0
BG, HULL, ROOM, LINE = (7, 20, 33), (20, 48, 66), (13, 34, 50), (58, 110, 128)
INK, SOFT, MINT = (240, 248, 252), (160, 200, 208), (108, 236, 202)
RED, GREEN, AMBER, WATER = (240, 92, 84), (92, 214, 128), (250, 184, 72), (48, 120, 190)
CREW = {  # name: colour, English, Chinese, home (x, deck)
    'mec': ((244, 146, 66), 'Mechanic', '技工', 262, 1),
    'eng': ((246, 214, 80), 'Engineer', '工程師', 384, 0),
    'med': ((238, 110, 130), 'Medic', '醫官', 312, 0),
    'ast': ((120, 206, 120), 'Assistant', '助手', 392, 1),
    'sec': ((96, 150, 246), 'Security', '保全', 540, 0),
}
FLOOR = (236, 376)
LADDER = 346
# job: start, bot, spot x, deck, work seconds, English, Chinese
JOBS = [
    (1.6, 'mec', 508, 1, 3.4, 'Breach', '破洞進水'),
    (2.0, 'med', 520, 0, 3.4, 'Wounded', '傷患'),
    (2.4, 'ast', 128, 1, 2.8, 'Fire', '火災'),
    (2.8, 'eng', 120, 0, 2.6, 'Reactor', '反應爐'),
]
CHORES = [('mec', 'Repairs', '保養'), ('med', 'Medical stock', '補藥品'), ('ast', 'Haul the empties', '空罐裝箱搬'), ('eng', 'Refuel', '加燃料')]
CLEAR, SPEED = 9.0, 150.0
CAPTIONS = [(0.0, 'Calm: the crew keeps house', '平時：船員顧家'), (1.6, 'Trouble: every job goes on one board', '出事：工作都上同一塊板'),
            (4.0, 'One job, one bot. Lives first.', '一件事一個人，人命優先'), (CLEAR, 'Done: back to the chores', '處理完，回去做家務')]


def font(size, bold=False, cjk=False):
    name = ('msjhbd.ttc' if bold else 'msjh.ttc') if cjk else ('segoeuib.ttf' if bold else 'segoeui.ttf')
    return ImageFont.truetype(os.path.join(FONTS, name), int(size * SS))


class Pen:
    """Draws in 640-wide units on a supersampled image."""
    def __init__(self, img): self.d = ImageDraw.Draw(img)
    def box(self, x0, y0, x1, y1, fill=None, line=None, w=1, r=0):
        self.d.rounded_rectangle([v * SS for v in (x0, y0, x1, y1)], radius=r * SS, fill=fill, outline=line, width=int(w * SS))
    def dot(self, x, y, r, fill=None, line=None, w=1): self.d.ellipse([(x - r) * SS, (y - r) * SS, (x + r) * SS, (y + r) * SS], fill=fill, outline=line, width=int(w * SS))
    def line(self, pts, fill, w=1): self.d.line([(x * SS, y * SS) for x, y in pts], fill=fill, width=int(w * SS), joint='curve')
    def poly(self, pts, fill): self.d.polygon([(x * SS, y * SS) for x, y in pts], fill=fill)
    def text(self, x, y, s, size, fill=INK, bold=False, anchor='lm'):
        """Latin and Chinese runs each in their font; returns the width."""
        runs = [(m.group(0), m.group(0)[0] > '\u2e7f') for m in re.finditer(r'[\u2e80-\uffff]+|[^\u2e80-\uffff]+', s)]
        total = sum(self.d.textlength(t, font=font(size, bold, c)) for t, c in runs) / SS
        x -= total / 2 if anchor[0] == 'm' else total if anchor[0] == 'r' else 0
        for t, c in runs:
            f = font(size, bold, c)
            self.d.text((x * SS, y * SS), t, font=f, fill=fill, anchor='lm')
            x += self.d.textlength(t, font=f) / SS
        return total


def route(x0, d0, x1, d1):
    return [(x0, FLOOR[d0]), (x1, FLOOR[d1])] if d0 == d1 else [(x0, FLOOR[d0]), (LADDER, FLOOR[d0]), (LADDER, FLOOR[d1]), (x1, FLOOR[d1])]


def length(p): return sum(math.dist(a, b) for a, b in zip(p, p[1:]))


def along(p, s):
    for a, b in zip(p, p[1:]):
        n = math.dist(a, b)
        if s <= n: return (a[0] + (b[0] - a[0]) * s / n, a[1] + (b[1] - a[1]) * s / n) if n else a
        s -= n
    return p[-1]


def times(job):
    """When the bot arrives, and when the job is done."""
    t0, who, x, deck, work = job[:5]
    arrive = t0 + 0.5 + length(route(CREW[who][3], CREW[who][4], x, deck)) / SPEED
    return arrive, arrive + work


def where(who, t):
    """Position, walking, working."""
    home = (CREW[who][3], CREW[who][4])
    job = next((j for j in JOBS if j[1] == who), None)
    if job:
        way = route(*home, job[2], job[3]); arrive, done = times(job)
        if t >= CLEAR:
            s = (t - CLEAR) * SPEED
            back = route(job[2], job[3], *home)
            return (*along(back, s), s < length(back), False)
        if t >= arrive: return (job[2], FLOOR[job[3]], False, t < done)
        if t > job[0] + 0.5: return (*along(way, (t - job[0] - 0.5) * SPEED), True, False)
    x, y = home[0], FLOOR[home[1]]
    # Pottering about at home, back in place when the loop closes.
    calm = t if t < 1.5 else 0
    return (x + 8 * math.sin(calm / 1.5 * math.tau), y, 0 < calm < 1.5, False)


def figure(p, x, y, col, t, walking=False, working=False, down=False):
    if down:
        p.box(x - 20, y - 11, x + 8, y - 2, fill=col, r=4); p.dot(x + 15, y - 7, 6.5, fill=(245, 214, 188)); return
    swing = 5 * math.sin(t * 14) if walking else 0
    p.line([(x - 3, y - 14), (x - 4 + swing, y - 1)], (34, 50, 66), 4.5); p.line([(x + 3, y - 14), (x + 4 - swing, y - 1)], (34, 50, 66), 4.5)
    p.box(x - 8, y - 33, x + 8, y - 12, fill=col, r=5)
    arm = 3 * math.sin(t * 18) if working else 0
    p.line([(x + 5, y - 28), (x + (15 if working else 11), y - (24 if working else 16) + arm)], col, 4.5)
    p.dot(x, y - 41, 8, fill=(245, 214, 188)); p.box(x - 8.5, y - 50, x + 8.5, y - 42, fill=col, r=4)


def scene(p, t):
    p.box(16, 100, 624, 388, fill=HULL, line=LINE, w=2, r=34)
    names = [['Reactor 反應爐', 'Command 指揮室', 'Weapons 砲塔'], ['Storage 倉庫', 'Med bay 醫療艙', 'Engine 引擎室']]
    xs = [(30, 216), (222, 418), (424, 610)]
    for d in (0, 1):
        for i, (a, b) in enumerate(xs):
            p.box(a, FLOOR[d] - 124, b, FLOOR[d], fill=ROOM, r=8); p.text(a + 9, FLOOR[d] - 111, names[d][i], 12, SOFT)
    done = {j[1]: times(j)[1] for j in JOBS}; arrive = {j[1]: times(j)[0] for j in JOBS}
    # furniture
    glow = AMBER if 2.8 <= t < done['eng'] and int(t * 5) % 2 else MINT
    p.box(44, FLOOR[0] - 62, 96, FLOOR[0], fill=(36, 74, 92), line=glow, w=2, r=6); p.dot(70, FLOOR[0] - 34, 13, fill=glow)
    p.box(226, FLOOR[0] - 26, 262, FLOOR[0], fill=(36, 74, 92), r=4); p.box(230, FLOOR[0] - 46, 258, FLOOR[0] - 28, fill=(40, 96, 104), line=MINT, r=3)
    p.box(576, FLOOR[0] - 58, 604, FLOOR[0], fill=(36, 74, 92), r=4); p.line([(590, FLOOR[0] - 50), (606, FLOOR[0] - 66)], SOFT, 5)
    for k in range(3): p.box(40 + 20 * k, FLOOR[1] - 18, 57 + 20 * k, FLOOR[1], fill=(86, 104, 112), r=2)
    p.box(228, FLOOR[1] - 18, 252, FLOOR[1] - 10, fill=(214, 228, 232), r=2); p.line([(232, FLOOR[1] - 10), (232, FLOOR[1])], SOFT, 2); p.line([(248, FLOOR[1] - 10), (248, FLOOR[1])], SOFT, 2)
    p.box(560, FLOOR[1] - 52, 604, FLOOR[1], fill=(36, 74, 92), r=6); p.dot(582, FLOOR[1] - 26, 15, line=SOFT, w=3); a = t * 5
    for k in range(3): p.line([(582, FLOOR[1] - 26), (582 + 13 * math.cos(a + k * 2.094), FLOOR[1] - 26 + 13 * math.sin(a + k * 2.094))], SOFT, 3)
    p.line([(LADDER - 8, FLOOR[0]), (LADDER - 8, FLOOR[1])], LINE, 2.5); p.line([(LADDER + 8, FLOOR[0]), (LADDER + 8, FLOOR[1])], LINE, 2.5)
    for y in range(FLOOR[0] + 8, FLOOR[1], 13): p.line([(LADDER - 8, y), (LADDER + 8, y)], LINE, 2)
    # the player: counted, never assigned
    figure(p, 254 + 14, FLOOR[0], (190, 130, 236), t); p.box(251, FLOOR[0] - 76, 285, FLOOR[0] - 57, fill=(190, 130, 236), r=5); p.text(268, FLOOR[0] - 67, 'YOU 你', 9.5, BG, True, 'mm')
    # breach and water
    if 1.6 <= t < CLEAR:
        end = done['mec']; level = 44 * min(1, (t - 1.6) / 2.2) if t < arrive['mec'] else 44 * max(0, 1 - (t - arrive['mec']) / (end - arrive['mec']))
        if level > 1:
            top = [(424 + k * 6.2, FLOOR[1] - level + 2 * math.sin(k * .8 + t * 6)) for k in range(31)]
            p.poly(top + [(610, FLOOR[1]), (424, FLOOR[1])], WATER)
        if t < end:
            p.poly([(534, FLOOR[1] - 124), (546, FLOOR[1] - 116), (556, FLOOR[1] - 124)], BG)
            p.line([(545, FLOOR[1] - 118), (538, FLOOR[1] - 80), (536, FLOOR[1] - level)], (110, 180, 236), 5)
    # fire
    if 2.4 <= t < done['ast']:
        k = min(1, (t - 2.4) / 1.0) if t < arrive['ast'] else max(.15, 1 - (t - arrive['ast']) / (done['ast'] - arrive['ast']))
        for i in range(4):
            x = 46 + 14 * i; h = k * (34 + 9 * math.sin(t * 13 + i * 2))
            p.poly([(x - 8, FLOOR[1] - 16), (x + 1, FLOOR[1] - 16 - h), (x + 9, FLOOR[1] - 16)], (244, 120, 50)); p.poly([(x - 4, FLOOR[1] - 16), (x + 1, FLOOR[1] - 16 - h * .55), (x + 5, FLOOR[1] - 16)], (252, 214, 90))
    # crew
    for who, (col, *_rest) in CREW.items():
        if who == 'sec' and 2.0 <= t < done['med']: figure(p, 552, FLOOR[0], col, t, down=True); continue
        x, y, walking, working = where(who, t)
        figure(p, x, y, col, t, walking, working)
        if working and who == 'mec':
            for i in range(5): p.dot(x + 20 + 9 * math.cos(t * 23 + i * 1.3), y - 30 + 9 * math.sin(t * 29 + i * 2), 1.8, fill=(255, 236, 150))
        if working and who == 'ast':
            for i in range(5): p.dot(x - 20 - 9 * i, y - 26 + 3 * math.sin(t * 20 + i), 3 + i, fill=(206, 224, 232))
        if working and who == 'med': p.box(x + 6, y - 62, x + 26, y - 56, fill=GREEN, r=2); p.box(x + 13, y - 69, x + 19, y - 49, fill=GREEN, r=2)
        if working and who == 'eng': p.line([(x - 14, y - 26), (x - 24, y - 34 + 3 * math.sin(t * 16))], SOFT, 3)


def board(p, t, y0=398):
    p.box(16, y0, 624, y0 + 168, fill=(11, 29, 43), line=MINT, w=1.5, r=12)
    p.text(30, y0 + 17, 'WORK BOARD 工作板', 15, MINT, True)
    chores = t < 1.6 or t >= CLEAR
    p.text(610, y0 + 17, 'chores 家務' if chores else 'priced in lives 以人命計價', 12.5, SOFT, False, 'rm')
    for row in range(4):
        y = y0 + 34 + row * 32.5
        if chores: who, en, zh = CHORES[row]; col, state, on = SOFT, 'doing 進行中', True
        else:
            j = JOBS[row]; who, en, zh = j[1], j[5], j[6]; on = t >= j[0]
            if not on: continue
            arrive, done = times(j)
            col, state = (GREEN, 'done 完成') if t >= done else (AMBER, 'working 處理中') if t >= arrive else (RED, 'on the way 趕過去') if t > j[0] + .5 else (RED, 'who? 派誰？')
        p.box(26, y, 614, y + 28, fill=(18, 44, 60), r=7); p.box(26, y, 32, y + 28, fill=col, r=3)
        p.text(42, y + 14, f'{en} {zh}', 15, INK, True)
        if chores or t > j[0] + .5:
            c, name, cn = CREW[who][:3]; p.line([(262, y + 14), (300, y + 14)], c, 2.5); p.poly([(300, y + 9), (308, y + 14), (300, y + 19)], c)
            p.dot(324, y + 14, 8.5, fill=c); p.text(340, y + 14, f'{name} {cn}', 14, INK)
        p.text(604, y + 14, state, 13, col, True, 'rm')


def frame(t):
    img = Image.new('RGB', (W * SS, H * SS), BG); p = Pen(img)
    p.text(W / 2, 34, 'Crew Work Priorities', 37, INK, True, 'mm'); p.text(W / 2, 74, '會分工的 AI 船員 · A coordinated AI crew', 19, MINT, True, 'mm')
    scene(p, t); board(p, t)
    en, zh = [c[1:] for c in CAPTIONS if t >= c[0]][-1]
    p.text(W / 2, 587, f'{en}　{zh}', 17.5, INK, True, 'mm')
    p.text(W / 2, 617, 'Animated diagram, not gameplay　示意動畫，不是遊戲畫面', 11.5, SOFT, False, 'mm')
    return img.resize((W, H), Image.LANCZOS)


def still(version):
    img = Image.new('RGB', (1280 * SS, 720 * SS), BG); p = Pen(img)
    p.box(56, 78, 63, 214, fill=MINT); p.text(84, 106, 'Crew Work Priorities', 45, INK, True); p.text(85, 156, 'A coordinated AI crew for Barotrauma', 23, SOFT); p.text(85, 194, '會分工的 AI 船員：一個工作板，用人命計價', 22, MINT, True)
    rows = [('One work board: one job, one bot', '一個工作板：一件事一個人'), ('Breaches, fire, power and the reactor', '破洞、火災、電力、反應爐'), ('Medical care, surgery, Neurotrauma', '急救、手術，支援 Neurotrauma'),
            ('Battle stations, boarding, escorts outside', '戰鬥崗位、登艦、陪同出艙'), ('Your station kept like a home', '把哨站當家照顧'), ('Your orders always win. Off = vanilla.', '你的命令永遠優先，關掉就是原版')]
    for i, (en, zh) in enumerate(rows):
        y = 262 + i * 62; p.dot(72, y + 14, 6, fill=MINT); p.text(92, y + 2, en, 20, INK, True); p.text(92, y + 28, zh, 17.5, SOFT)
    p.text(56, 676, f'v{version} · needs LuaCs, C# enabled · English / 繁中 / 简中 / 日本語 / Русский', 15, SOFT)
    pic = Image.new('RGB', (W * SS, H * SS), BG); q = Pen(pic); scene(q, 5.0); board(q, 5.0)
    img.paste(pic.crop((0, 92 * SS, W * SS, 574 * SS)).resize((int(700 * SS), int(700 * SS * 482 / 640)), Image.LANCZOS), (566 * SS, 84 * SS))
    p.text(916, 640, 'A diagram, not gameplay　示意圖，不是遊戲畫面', 14, SOFT, False, 'mm')
    return img.resize((1280, 720), Image.LANCZOS)


def palette():
    row, dark = (18, 44, 60), (36, 74, 92)
    crew = [c[0] for c in CREW.values()] + [(190, 130, 236)]
    flat = [BG, HULL, ROOM, LINE, INK, SOFT, MINT, RED, GREEN, AMBER, WATER, row, (11, 29, 43), dark, (86, 104, 112), (245, 214, 188), (244, 120, 50), (252, 214, 90), (110, 180, 236), (34, 50, 66), (214, 228, 232)] + crew
    mix = lambda a, b, k: tuple(round(x + (y - x) * k) for x, y in zip(a, b))
    out = list(flat)
    for c in crew + [MINT, RED, GREEN, AMBER]: out += [mix(ROOM, c, .5), mix(row, c, .5)]
    for c in (INK, SOFT): out += [mix(BG, c, k) for k in (.25, .5, .75)] + [mix(row, c, k) for k in (.33, .66)]
    out += [mix(BG, MINT, k) for k in (.3, .65)] + [mix(HULL, LINE, .5), mix(ROOM, dark, .5), mix(ROOM, WATER, .5), mix(crew[-1], BG, .5)]
    return list(dict.fromkeys(out))[:256]


def main():
    if '--frame' in sys.argv:
        out = os.path.join(REPO, 'tools', 'work', 'preview-frame.png'); frame(float(sys.argv[sys.argv.index('--frame') + 1])).save(out); print(out); return
    version = re.search(r'modversion="([^"]+)"', open(os.path.join(REPO, 'CrewWorkPriorities', 'filelist.xml'), encoding='utf-8').read()).group(1)
    png = os.path.join(REPO, 'CrewWorkPriorities', 'PreviewImage.png'); still(version).save(png, optimize=True)
    frames = [frame(i / FPS) for i in range(int(LOOP * FPS))]
    # One fixed palette for all frames, no dithering: the drawing's own colours, each also half blended with what lies behind it
    # for the smoothed edges, so the crew's colours stay apart and flat areas pack well.
    pal = Image.new('P', (1, 1)); pal.putpalette([v for c in palette() for v in c])
    flat = [f.quantize(palette=pal, dither=Image.Dither.NONE) for f in frames]
    gif = os.path.join(REPO, 'workshop', 'preview.gif'); flat[0].save(gif, save_all=True, append_images=flat[1:], duration=int(1000 / FPS), loop=0, optimize=False, disposal=1)
    for f in (png, gif): print(f'preview: {os.path.relpath(f, REPO)} {os.path.getsize(f) // 1024} KB' + ('  OVER 1 MiB' if os.path.getsize(f) > 1048576 else ''))


main()
