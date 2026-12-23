#!/usr/bin/env python3
"""What a played evening was made of, in numbers, for the crew simulator (replay/, inspect.ps1 sim).

    python -I tools/evening.py <log> [<log> ...]           a table to read
    python -I tools/evening.py <log> --write <evening.tsv>  the same as the facts file the simulator reads

Reads the mod's own log file (ConsoleLogs/cwp_*.log, or a server log that has the [CWP 交班] lines). Only numbers and the
names of job families leave this script, never a person's name, so the facts file may be committed. Standard library only.

Rows of the facts file (tab separated, a row's first cell says what it is):
  place  <sea|dock> minutes bots idle walk post   time in rounds at that place; shares of the bots' time idle, at a gun or the
                                             helm (the trace), and walking (the estimated way to the jobs that got done; not
                                             measured, a lower bound)
  job    <sea|dock> <family> jobs/h walk25 walk50 walk75 held25 held50 held75 done atonce bid
                                             jobs per hour (the done ones or the different ones given, whichever are more),
                                             estimated seconds to get there, seconds held until "done", the share of grants
                                             that ended done and that failed within 2 s of being given, the points of the
                                             winning bid without its walk
  moves  <sea|dock> parks/h handovers/h expired/h grants/h
  fight  count/h seconds25 seconds50 seconds75 share     every fight, how long one without a vessel took (first shot to last calm), and the
                                             share of the time at sea in a fight or the flooding it brought. Calm for less than
                                             SAME_FIGHT seconds is the same fight
  vessel count/h seconds rooms                     enemy vessels met (out of sight for less than SAME seconds: the same one); of a fight
                                             with one, the seconds from its start to the last room breached, and the rooms breached
  hurt   count/h                                   people in danger of their life; in danger again within SAME seconds: the same wound
  crisis seconds/h                                 the ship in its flooding crisis
  breach count/h holes50 hand50 shut50 shut75      rooms breached (tight and breached again: twice); seconds from "seen" to the first hand
                                             sent and to shut. One still open when the round ends is counted, without a time
  flow   d10 d20 ... d90                           what one hole let in per second, as the damage lines said it (deciles)
  wear   count/h fixed25 fixed50 fixed75 share     devices reported for repair; share: condition left when reported
  arrive ratio count                               the way there as it was against its estimate (the round report's median)
"""
import collections
import re
import statistics
import sys

STAMP = re.compile(r'^(?:\[\d+/\d+/\d+ )?(\d\d):(\d\d):(\d\d)(?:\.(\d+))?\]?\s+(?:[A-Z] \w+ )?(.*)$')
GRANT = re.compile(r'^(.+)：([^：]+) 拿到｜(.*)$')
END = re.compile(r'^(.+)：([^：]+) 結束：(.*)$')
PARK = re.compile(r'^(.+)：([^：]+) 暫停｜')
MOVE = re.compile(r'^(.+)：([^：]+) → ([^：]+?)｜原因：')
# Job families by how their labels begin; the first that fits (a label is "family：what", so what never gets out).
FAMILIES = (
    ('chore', ('掃地', '歸位', '集中', '空罐', '整理口袋', '哨站收納', '帶回', '多的搬去', '打掃', '把', '收潛水衣')),
    ('stock', ('彈藥庫存', '補哨站', '常備', '換電池', '哨站換燃料', '醫療用品', '醫療補給', '借給', '補')),
    ('care', ('救治', '開刀', '巡房', '驗血型', '求醫', '自己治療', '抬')),
    ('look', ('查看',)),
    ('upkeep', ('保養', '整修')),
    ('seal', ('損管：封破洞',)),
    ('damage', ('損管', '關門', '開門', '滅火', '重開')),
    ('helm', ('駕駛',)),
    ('watch', ('值班', '接班')),
    ('reserve', ('待命',)),
    ('keep', ('留船', '反應爐主人', '燃料留守')),
)


# The incidents and the ship's mode end and begin again while the thing itself goes on: a spell isn't another vessel, wound or fight.
# (12-18: one vessel gone from sight for 18 s; one patient's danger noted twice within 5 s; shooting with half a minute of quiet.)
SAME, SAME_FIGHT = 300.0, 60.0


def family(label):
    for name, starts in FAMILIES:
        if label.startswith(starts):
            return name
    if ' → ' in label or label.startswith(('送', '幫忙拿')):
        return 'player'
    return 'gun' if re.search(r'（[上下][左右]?.?）$', label) else 'other'


def quarters(values):
    if not values:
        return [0.0, 0.0, 0.0]
    if len(values) == 1:
        return [round(values[0], 1)] * 3
    return [round(q, 1) for q in statistics.quantiles(values, n=4, method='inclusive')]


class Round:
    """One round: what happened, with the seconds each thing took."""

    def __init__(self, start, bots):
        self.start, self.end, self.bots = start, start, bots
        self.docked = 0.0
        self.mode, self.mode_at = '', start
        self.spoken = {}     # when each enemy vessel and patient was last spoken of
        self.fights = []     # [from, until]
        self.shots = []      # when a vessel opened fire
        self.breaches = []   # (since, holes, hand, lasted)
        self.wear, self.shares, self.arrive, self.flows = [], [], [], []
        self.jobs = []       # (family, label, walk, points, held, done)
        self.counts = collections.Counter()
        self.trace = collections.defaultdict(list)

    @property
    def place(self):
        return 'dock' if self.docked > (self.end - self.start) / 2 else 'sea'

    def turn(self, t, mode):
        """The ship's mode changes, or the round ends in it: what it was until now is counted."""
        lasted, again = t - self.mode_at, bool(self.fights) and self.mode_at - self.fights[-1][1] < SAME_FIGHT
        if self.mode == '靠港':
            self.docked += lasted
        elif self.mode == '戰鬥' or (self.mode == '進水' and again):
            self.counts['alarm'] += lasted
            if again:
                self.fights[-1][1] = t
            else:
                self.fights.append([self.mode_at, t])
        if self.mode == '進水':
            self.counts['crisis'] += lasted
        self.mode, self.mode_at = mode, t

    def incident(self, t, who, what, said):
        """A line about a vessel or a patient; one that begins is another one unless it was spoken of just now."""
        if what == 'vessels' and '→ 交戰中' in said:
            self.shots.append(t)
        if said.startswith('開始') and t - self.spoken.get(who, float('-inf')) >= SAME:
            self.counts[what] += 1
        self.spoken[who] = t

    def close(self, breach):
        """The round is over (its line, the next round's, or the log's end): what still goes on ends here."""
        self.turn(self.end, '')
        self.breaches += [(at, holes, hand, None) for at, holes, hand in breach.values()]

    def against(self, vessel):
        """The fights with an enemy vessel's guns, or the others."""
        return [f for f in self.fights if any(f[0] <= t <= f[1] for t in self.shots) == vessel]


def read(path):
    rounds, now, ended = [], None, None
    held, breach, wear = {}, {}, {}
    day, last = 0, -1.0
    for line in open(path, encoding='utf-8-sig', errors='replace'):
        m = STAMP.match(line.rstrip('\n'))
        if not m:
            continue
        t = int(m[1]) * 3600 + int(m[2]) * 60 + int(m[3]) + float('0.' + (m[4] or '0')) + day
        if t < last - 43200:
            day, t = day + 86400, t + 86400
        last, text = t, m[5]
        if text.startswith('[CWP 回合] 開始'):
            if now:
                now.close(breach)
            bots = re.search(r'bot (\d+)', text)
            now = Round(t, int(bots[1]) if bots else 0)
            rounds.append(now)
            held, breach, wear = {}, {}, {}
            continue
        if now is None:
            # The round's report comes after its "ended" line.
            arrive = re.search(r'到達÷預估 中位 ([\d.]+) 最大 [\d.]+（(\d+) 筆）', text) if ended else None
            if arrive:
                ended.arrive.append((float(arrive[1]), int(arrive[2])))
            continue
        now.end = t
        if text.startswith('[CWP 船況] 船況 全船：'):
            mode = re.search(r'(?:→|開始) ?([^（ ]+)', text)
            now.turn(t, mode[1] if mode else '')
        elif text.startswith('[CWP 交班] '):
            leases(now, held, t, text[9:])
        elif text.startswith('[CWP 事故] 破洞 '):
            breaches(now, breach, t, text[12:])
        elif text.startswith(('[CWP 事故] 敵船', '[CWP 事故] 傷患')):
            who, _, rest = text[9:].partition('：')
            now.incident(t, who, 'vessels' if who.startswith('敵船') else 'hurt', rest)
        elif text.startswith('[CWP 事件] '):
            repairs(now, wear, t, text[9:])
        elif text.startswith('[CWP 損管] '):
            now.flows += [int(f) / int(n) for n, f in re.findall(r'破洞 (\d+)、進水 (\d+)/s', text) if int(n) and int(f)]
        elif text.startswith('[CWP 追蹤] '):
            who = re.match(r'([^\[：]+)\[\w+\]：(\w+)?', text[9:])
            if who:
                now.trace[who[1]].append((t, who[2] or ''))
        elif text.startswith('[CWP 回合] 結束'):
            now.close(breach)
            now, ended = None, now
    if now:
        now.close(breach)
    return rounds


def leases(now, held, t, text):
    m = GRANT.match(text)
    if m:
        walk = re.search(r'（(\d+) 秒到）', m[3])
        bid = re.search(r'出價最高 (-?[\d.]+)', m[3])
        walk = float(walk[1]) if walk else 0.0
        now.counts['grants'] += 1
        held[m[1]] = (t, walk, float(bid[1]) + 0.1 * walk if bid else 0.0)
        return
    m = PARK.match(text)
    if m:
        now.counts['parks'] += 1
        return
    if text.startswith('租約逾時'):
        now.counts['expired'] += 1
        return
    m = END.match(text)
    if m:
        got = held.pop(m[1], None)
        if got:
            done = m[3].startswith('完成')
            now.jobs.append((family(m[1]), m[1], got[1], got[2], t - got[0], done))
        return
    if MOVE.match(text):
        now.counts['handovers'] += 1


def breaches(now, open_, t, text):
    room, _, rest = text.partition('：')
    if rest.startswith('開始'):
        holes = re.search(r'(\d+) 處', rest)
        open_.setdefault(room, [t, int(holes[1]) if holes else 1, None])
        if holes:
            open_[room][1] = max(open_[room][1], int(holes[1]))
    elif room in open_:
        if '→ 已派' in rest and open_[room][2] is None:
            open_[room][2] = t - open_[room][0]
        if '已控制' in rest.split('（')[0].split('→')[-1] or '補好了' in rest:
            at, holes, hand = open_.pop(room)
            now.breaches.append((at, holes, hand, t - at))


def repairs(now, open_, t, text):
    if text.startswith('新增待修'):
        for name, share in re.findall(r'([^、：]+#\d+)(?:@[^、]*?)? (\d+)%', text):
            if name not in open_:
                open_[name] = t
                now.shares.append(int(share))
    elif text.startswith('已修好'):
        for name in re.findall(r'([^、：]+#\d+)', text):
            if name in open_:
                now.wear.append(t - open_.pop(name))


def trace_share(rounds, names):
    mine = total = 0.0
    for r in rounds:
        for steps in r.trace.values():
            for (t, what), (until, _) in zip(steps, steps[1:] + [(r.end, '')]):
                total += until - t
                mine += until - t if what in names else 0.0
    return round(mine / total, 3) if total else 0.0


def rows(rounds):
    out = []
    for place in ('sea', 'dock'):
        here = [r for r in rounds if r.place == place]
        if not here:
            continue
        hours = sum(r.end - r.start for r in here) / 3600
        time = sum((r.end - r.start) * r.bots for r in here)
        jobs = [j for r in here for j in r.jobs]
        walk = sum(j[2] for j in jobs if j[5]) / time if time else 0
        out.append(['place', place, round(hours * 60, 1), round(time / (hours * 3600), 1), trace_share(here, ('idle',)), round(walk, 3),
                    trace_share(here, ('operateweapons', 'steer'))])
        by = collections.defaultdict(list)
        for j in jobs:
            by[j[0]].append(j)
        for name in sorted(by, key=lambda n: -len(by[n])):
            mine = by[name]
            labels = {(id(r), j[1]) for r in here for j in r.jobs if j[0] == name}
            out.append(['job', place, name, round(max(len(labels), sum(j[5] for j in mine)) / hours, 1), *quarters([j[2] for j in mine]),
                        *quarters([j[4] for j in mine if j[5]]), round(sum(j[5] for j in mine) / len(mine), 2),
                        round(sum(not j[5] and j[4] < 2 for j in mine) / len(mine), 2), round(statistics.median(j[3] for j in mine), 1)])
        c = sum((r.counts for r in here), collections.Counter())
        out.append(['moves', place] + [round(c[k] / hours, 1) for k in ('parks', 'handovers', 'expired', 'grants')])
    sea = [r for r in rounds if r.place == 'sea']
    hours = max(1e-9, sum(r.end - r.start for r in sea) / 3600)
    out.append(['fight', round(sum(len(r.fights) for r in sea) / hours, 1), *quarters([until - at for r in sea for at, until in r.against(False)]),
                round(sum(r.counts['alarm'] for r in sea) / hours / 3600, 2)])
    hit = [[b[0] - at for b in r.breaches if at <= b[0] <= until] for r in sea for at, until in r.against(True)]
    out.append(['vessel', round(sum(r.counts['vessels'] for r in sea) / hours, 1), round(statistics.median([max(h, default=0) for h in hit] or [0])),
                round(statistics.median([len(h) for h in hit] or [0]))])
    out.append(['hurt', round(sum(r.counts['hurt'] for r in sea) / hours, 1)])
    out.append(['crisis', round(sum(r.counts['crisis'] for r in sea) / hours)])
    holes = [b for r in sea for b in r.breaches]
    out.append(['breach', round(len(holes) / hours, 1), statistics.median([b[1] for b in holes] or [0]),
                quarters([b[2] for b in holes if b[2] is not None])[1], *quarters([b[3] for b in holes if b[3] is not None])[1:]])
    flows = [f for r in sea for f in r.flows]
    out.append(['flow'] + ([round(d) for d in statistics.quantiles(flows, n=10)] if len(flows) > 9 else [0] * 9))
    wear = [w for r in sea for w in r.wear]
    shares = [s for r in sea for s in r.shares]
    out.append(['wear', round(len(shares) / hours, 1), *quarters(wear), round(statistics.median(shares or [0]) / 100, 2)])
    arrive = [a for r in rounds for a in r.arrive]
    count = sum(n for _, n in arrive)
    out.append(['arrive', round(sum(x * n for x, n in arrive) / count, 2) if count else 1.0, count])
    return out


def main(args):
    if not args or args[0] in ('-h', '--help'):
        print(__doc__)
        return 2
    to = None
    if '--write' in args[:-1]:
        at = args.index('--write')
        to, args = args[at + 1], args[:at] + args[at + 2:]
    if not args or any(a.startswith('-') for a in args):
        print(f"EVENING one or more logs, and --write <file>: {' '.join(args)}")
        return 2
    found = [r for path in args for r in read(path)]
    if not found:
        print('EVENING no round with [CWP 回合] lines in the log')
        return 1
    table = rows(found)
    text = '\n'.join('\t'.join(str(c) for c in row) for row in table) + '\n'
    if to:
        with open(to, 'w', encoding='utf-8', newline='\n') as f:
            f.write('# A played evening in numbers (tools/evening.py describes the rows). No names, no texts.\n' + text)
    else:
        print(text, end='')
    print(f"EVENING rounds={len(found)} sea={sum(r.place == 'sea' for r in found)} rows={len(table)}{' -> ' + to if to else ''}")
    return 0


if __name__ == '__main__':
    sys.stdout.reconfigure(encoding='utf-8')
    sys.exit(main(sys.argv[1:]))
