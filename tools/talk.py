#!/usr/bin/env python3
"""The talk meter: how the crew talked in a played log, in numbers, so a change of its texts can be measured.

    python -I tools/talk.py <log> [<log> ...]     one column per log (the mod's own log file or a server log)
    python -I tools/talk.py --lines 20 <log>      also the most repeated lines, masked
    python -I tools/talk.py --names <log>         speakers by name (else "speaker 1", so the output can be passed on)

Reads the "[CWP 對話] name（kind・topic）（等了 n 秒）：text" lines and the ship's mode. A line is masked before it is compared:
people's names and numbers become signs, so "I treat A" and "I treat B" are the same line said twice.
  repeats        lines whose masked text was said before in the round (by whom doesn't matter)
  near repeats   not the same, but alike: at least NEAR of the text matches an earlier line of the same topic
                 (mostly one sentence with another item or room in it)
  soon again     the same or nearly the same within ten minutes: what a player hears as a machine
  distinct       different masked texts per hundred lines; the higher, the more there is to hear
Standard library only; a report, never a check.
"""
import collections
import difflib
import re
import statistics
import sys

STAMP = re.compile(r'^(?:\[\d+/\d+/\d+ )?(\d\d):(\d\d):(\d\d)(?:\.(\d+))?\]?\s+(?:[A-Z] \w+ )?(.*)$')
SAID = re.compile(r'^\[CWP 對話\] (.+?)（([^（）・]+)・([^（）]+)）(?:（等了 (\d+) 秒）)?：(.*)$')
NEAR, SOON = 0.72, 600.0
FIGHT = ('戰鬥', '進水')
OPTIONS = {'--names': 0, '--lines': 1}


class Line:
    def __init__(self, t, who, kind, topic, text, fight):
        self.t, self.who, self.kind, self.topic, self.text, self.fight = t, who, kind, topic, text, fight
        self.masked, self.first, self.near = text, None, None


class Log:
    def __init__(self, path):
        self.lines, self.seconds, self.fight = [], 0.0, 0.0
        self.rounds = []
        # The round going on (None: the lobby, nothing counts), its lines, the ship's mode and since when.
        self.start, self.now, self.mode, self.mode_at = None, [], '', 0.0
        names, day, last = set(), 0, -1.0
        for raw in open(path, encoding='utf-8-sig', errors='replace'):
            m = STAMP.match(raw.rstrip('\n'))
            if not m:
                continue
            t = int(m[1]) * 3600 + int(m[2]) * 60 + int(m[3]) + float('0.' + (m[4] or '0')) + day
            if t < last - 43200:
                day, t = day + 86400, t + 86400
            last, text = t, m[5]
            if text.startswith('[CWP 回合] 開始'):
                self.close(t)
                self.start = self.mode_at = t
            elif text.startswith('[CWP 回合] 結束'):
                self.close(t)
            elif text.startswith('[CWP 船況] 船況 全船：'):
                found = re.search(r'(?:→|開始) ?([^（ ]+)', text)
                self.turn(t, found[1] if found else '')
            elif text.startswith('[CWP 追蹤] ') or text.startswith('[CWP 名冊] 船員 '):
                who = re.match(r'(?:船員 )?([^\[：（]+)', text[9:])
                if who:
                    names.add(who[1].strip())
            # A player is named in the events: "name[job,玩家]".
            player = re.search(r'([^\s：（]+)\[\w+,玩家\]', text)
            if player:
                names.add(player[1])
            m = SAID.match(text)
            if m and self.start is not None:
                names.add(m[1])
                self.now.append(Line(t, m[1], m[2], m[3], m[5].strip(), self.mode in FIGHT))
        self.close(last)
        self.names = sorted((n for n in names if len(n) > 1), key=len, reverse=True)
        for lines in self.rounds:
            self.compare(lines)

    def turn(self, t, mode):
        """The ship's mode changes, or the round ends in it: a fight's time is counted up to here."""
        if self.mode in FIGHT and self.start is not None:
            self.fight += t - self.mode_at
        self.mode, self.mode_at = mode, t

    def close(self, t):
        """The round is over: by its own line, by the next one's, or with the log."""
        self.turn(t, '')
        if self.start is not None:
            self.seconds += t - self.start
            self.rounds.append(self.now)
            self.lines += self.now
        self.start, self.now = None, []

    def mask(self, text):
        for n in self.names:
            text = text.replace(n, '●')
            first = n.split()[0].split('·')[0]
            if len(first) > 2:
                text = text.replace(first, '●')
        return re.sub(r'\d+(?:\.\d+)?', '#', text)

    def compare(self, lines):
        """Each line against the earlier ones of its round: the same masked text, else the most alike of its topic."""
        said, by_topic = {}, collections.defaultdict(list)
        for x in lines:
            x.masked = self.mask(x.text)
            if x.masked in said:
                x.first = said[x.masked]
            else:
                match = difflib.SequenceMatcher(autojunk=False)
                match.set_seq2(x.masked)
                for y in reversed(by_topic[x.topic]):
                    match.set_seq1(y.masked)
                    if match.real_quick_ratio() >= NEAR and match.quick_ratio() >= NEAR and match.ratio() >= NEAR:
                        x.near = y
                        break
                by_topic[x.topic].append(x)
            said[x.masked] = x


def share(part, whole):
    return f'{100 * part / whole:.0f} %' if whole else '-'


def figures(log):
    n = len(log.lines)
    minutes = log.seconds / 60
    again = [x for x in log.lines if x.first or x.near]
    gaps = [x.t - (x.first or x.near).t for x in again]
    fight = [x for x in log.lines if x.fight]
    windows = collections.Counter(int(x.t // 60) for x in log.lines)
    burst = sum(1 for a, b in zip(log.lines, log.lines[1:]) if 0 <= b.t - a.t < 3)
    speakers = collections.Counter(x.who for x in log.lines)
    yield 'rounds, minutes', f'{len(log.rounds)}, {minutes:.0f}'
    yield 'lines', str(n)
    yield 'lines per minute', f'{n / minutes:.1f}' if minutes else '-'
    yield '  in a fight', f'{len(fight) / (log.fight / 60):.1f}' if log.fight > 60 else '-'
    yield '  the fullest minute', str(max(windows.values(), default=0))
    yield 'said within 3 s of another', share(burst, n)
    yield 'repeats', share(sum(bool(x.first) for x in log.lines), n)
    yield 'near repeats', share(sum(bool(x.near) for x in log.lines), n)
    yield 'soon again (10 min)', share(sum(g < SOON for g in gaps), n)
    yield 'until said again, s (half)', f'{statistics.median(gaps):.0f}' if gaps else '-'
    yield 'distinct per 100 lines', f'{100 * len({x.masked for x in log.lines}) / n:.0f}' if n else '-'
    yield 'signs per line (half)', f'{statistics.median(len(x.text) for x in log.lines):.0f}' if n else '-'
    yield 'the most talkative', share(max(speakers.values(), default=0), n)


def counted(logs, key, title, names=str, top=12):
    all_ = collections.Counter(key(x) for log in logs for x in log.lines)
    rows = [(title, ['lines  again' for _ in logs])]
    for k, _ in all_.most_common(top):
        cells = []
        for log in logs:
            mine = [x for x in log.lines if key(x) == k]
            cells.append(f'{share(len(mine), len(log.lines)):>5}  {share(sum(bool(x.first or x.near) for x in mine), len(mine)):>5}')
        rows.append((names(k), cells))
    return rows


def table(rows):
    width = max(sum(2 if ord(c) > 0x2E7F else 1 for c in r[0]) for r in rows) + 2
    for name, cells in rows:
        pad = width - sum(2 if ord(c) > 0x2E7F else 1 for c in name)
        print('  ' + name + ' ' * pad + ''.join(f'{c:>16}' for c in cells))


def main(args):
    if not args or args[0] in ('-h', '--help'):
        print(__doc__)
        return 2
    paths, given, rest = [], {}, list(args)
    while rest:
        a = rest.pop(0)
        if not a.startswith('-'):
            paths.append(a)
        elif a not in OPTIONS or len(rest) < OPTIONS[a]:
            print(f'TALK no such option, or its number is missing: {a}\n{__doc__}')
            return 2
        else:
            given[a] = rest.pop(0) if OPTIONS[a] else '1'
    if not paths or not given.get('--lines', '0').isdigit():
        print(f'TALK a log, please, and a number after --lines\n{__doc__}')
        return 2
    names, lines = '--names' in given, int(given.get('--lines', '0'))
    logs = [Log(p) for p in paths]
    if not any(log.lines for log in logs):
        print('TALK no [CWP 對話] line in a round (the console leaves them out: read the mod\'s own log file, ConsoleLogs/cwp_*.log)')
        return 1
    cols = [dict(figures(log)) for log in logs]
    print(f"TALK {len(logs)} log{'s' if len(logs) > 1 else ''}, in the order given")
    table([(k, [c[k] for c in cols]) for k in cols[0]])
    print()
    table(counted(logs, lambda x: x.kind, 'kind'))
    fights = [[x for x in log.lines if x.fight] for log in logs]
    chat = [share(sum(x.kind == '閒聊' for x in f), len(f)) for f in fights]
    print(f"  small talk (閒聊) among the lines of a fight: {', '.join(chat)} (only useful talk belongs there)")
    print()
    table(counted(logs, lambda x: x.topic, 'topic'))
    print()
    order = {w: i + 1 for i, (w, _) in enumerate(collections.Counter(x.who for log in logs for x in log.lines).most_common())}
    table(counted(logs, lambda x: x.who, 'speaker', (lambda w: w) if names else (lambda w: f'speaker {order[w]}')))
    if lines:
        print('\n  said most often (masked: ● a name, # a number)')
        for text, count in collections.Counter(x.masked for log in logs for x in log.lines).most_common(lines):
            if count > 1:
                print(f'  {count:>4}  {text}')
    return 0


if __name__ == '__main__':
    sys.stdout.reconfigure(encoding='utf-8')
    sys.exit(main(sys.argv[1:]))
