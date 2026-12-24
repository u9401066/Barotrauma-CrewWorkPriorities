"""Digest of CWP console or server logs: one short summary per round, at most 80 lines in all.

What it reads (only lines CWP writes, plus vanilla's round markers):
  - rounds: split at "[CWP 回合] 開始" (2.21.1+); in older logs at vanilla's "Round started." line; else one round.
  - perf: every "[CWP 效能]" line, and "單次最長 X 毫秒（「slot」" in it or in the round report's perf line: the
    longest single call per slot.
  - problems: red or problem lines ([CWP 稽核] except its lines="all" counters, [CWP 例外], a failed live check also in the
    round report, a broken invariant, a strike, a module error, "出錯"; 2.22.0: a binding that failed at load
    "[CWP 相容] 紅：…" and the Lua sentinel's "C# 沒有載入"), counted and the most frequent quoted.
  - exceptions by call site: "[CWP 例外] where（第 n 次）" (2.21.1+: CWP prints only the 1st-3rd and every 100th, so a
    site counts its largest n, and a round's "[CWP RESULT] exc=" is the total when there is one), "[CWP] 模組「X」…出錯"
    and 2.20.7's "[CWP] where: msg" (one per line). The audit's "【例外】" copy of a first exception isn't a second problem.
  - counts: journal lines (交班 leases, 人手 backlog, 名冊, 心智: lines that start with the tag), [CWP 稽核] lines, and from the trace ([CWP 追蹤]) the
    A->B->A flips within 10 s with idle (idle<->X).
  - "[CWP RESULT]" as it stands (2.22.2: perf_avg/perf_slow/log_peak in it); its "inv=" (2.22.0: the round's distinct
    invariant violations) is summed. Since 2.27.0 a counter that isn't in the line was 0.
  - 2.22.2: CWP's own log file (ModConfigs/CrewWorkPriorities/logs/cwp_<yyyyMMdd_HHmmss>.log, every level, also the detail
    lines the quiet console hides): its "HH:mm:ss.fff L area text" lines are read like console lines (the date from the
    file name). Counted per round: dead letters (死信), incident lines ([CWP 事故]), the actuator's outcomes and the
    damage-control regressions, the board-vs-old-dispatch comparison (派工比對), the speech and console counts.
  - 2.22.9 / 2.22.10: the RESULT fields of RESULT_FIELDS (summed per round, the 2.22.10 timers_peak as a maximum), and the
    round report's parts (ROUND_TITLES; "[CWP 回合] 報告：…｜…" and "[CWP 回合] 效能：…"): 手術 (leases, closes, none),
    留船 (budget cuts), 潛水裝 (held swaps), 駕駛 (no grant), 出港 (recalls, back, missing with the seven reasons, left
    outside), 效能's 計時器 (staggered, the most due in one frame), 庫存's 重算 (average and slowest recount, ms).

Usage (Python 3, standard library only; run with python -I):
  python -I tools/digest.py LOG [LOG ...]
  python -I tools/digest.py --latest        (the newest cwp_*.log in this Windows user's ModConfigs/CrewWorkPriorities/logs)
  python -I tools/digest.py --selftest LOG EXPECTED.json   (asserts the numbers in EXPECTED; exit 1 on a mismatch)
"""
import datetime
import glob
import json
import os
import re
import sys

MAX_LINES = 80
TS = re.compile(r'^﻿?\[(\d\d)/(\d\d)/(\d{4}) (\d\d):(\d\d):(\d\d)\] ?(.*)$')
PERF_MAX = re.compile(r'單次最長 ([\d.]+) 毫秒（「([^」]+)」')
TRACE = re.compile(r'\[CWP 追蹤\] (.+?)\[(\w+)\]：(.+?) p=[\d.\-]+')
EXC_NEW = re.compile(r'\[CWP 例外\] (.+?)（第 (\d+) 次')
RESULT_EXC = re.compile(r' exc=(\d+)')
RESULT_INV = re.compile(r' inv=(\d+)')
EXC_MODULE = re.compile(r'\[CWP\] (模組「[^」]+」\S*?)出錯')
EXC_OLD = re.compile(r'\[CWP\] ([^：:]{1,80}?): ')
START = '[CWP 回合] 開始'
VERSION = re.compile(r'\[CWP 回合\] 開始：CWP (\S+?)｜|\[CWP RESULT\] v=(\S+)')
PROBLEM_KEYS = ('[CWP 稽核]', '[CWP 例外]', '不變量', '出錯', '失敗：', '[CWP 相容] 紅：', 'C# 沒有載入')
JOURNAL = {'交班': '[CWP 交班]', '人手': '[CWP 人手]', '名冊': '[CWP 名冊]', '心智': '[CWP 心智]', '稽核': '[CWP 稽核]'}
FLIP_WINDOW = 10.0
# 2.22.2: a line of CWP's own log file, and the date in its name.
FILE_LINE = re.compile(r'^(\d\d):(\d\d):(\d\d)\.\d{3} [PKDT] \S+ (.*)$')
FILE_DATE = re.compile(r'cwp_(\d{4})(\d\d)(\d\d)_\d{6}\.log$')
# 2.22.2: the lines counted per round ("2.22.2：" in the digest), each by a word or tag in the line.
V2222 = {'死信': '死信', '事故': '[CWP 事故]', '執行器': '執行器：', '損管回歸': '損管回歸：', '派工比對': '派工比對', '台詞': '台詞：', '主控台': '主控台：'}
# 2.22.9 (board_vanilla … suit_held) and 2.22.10 (recalls … dock_scoped, SPEC-2.22.10 §10.2): RESULT fields, summed per
# round; the ones in RESULT_PEAKS are a maximum instead (a peak, not a count).
RESULT_FIELDS = ('board_vanilla', 'surgery_leases', 'surgery_none', 'keepaboard_cut', 'helm_none', 'retired_keys', 'suit_held',
                 'recalls', 'recall_back', 'recall_missing', 'recall_left', 'recall_unknown', 'timers_peak', 'why_none',
                 'invariant_fail', 'dock_scoped')
RESULT_PEAKS = ('timers_peak',)
RESULT_FIELD = re.compile(r' (' + '|'.join(RESULT_FIELDS) + r')=(\d+)')
# The round report's parts this digest reads (docs/generated/F3-TAGS.md lists them): each part starts with its title and
# "：" inside "[CWP 回合] 報告：…｜…", or is its own "[CWP 回合] <title>：" line.
ROUND_TITLES = ('報告', '效能', '自檢', '手術', '留船', '潛水裝', '駕駛', '出港', '庫存')
# (key, regex) per round-report number; a part may give several. Counts are summed over the rounds, the "max" keys kept
# as a maximum (毫秒 and a frame's peak are not counts).
ROUND_NUMBERS = (
    ('surgery_leases', re.compile(r'手術：開刀租約 (\d+)')),
    ('surgery_closes', re.compile(r'手術：開刀租約 \d+、縫合 (\d+)')),
    ('surgery_none', re.compile(r'手術：開刀租約 \d+、縫合 \d+、沒人能做 (\d+)')),
    ('keepaboard_cut', re.compile(r'留船：出水預算削掉 (\d+) 次')),
    ('suit_held', re.compile(r'抱傷患時延後換裝 (\d+) 次')),
    ('helm_none', re.compile(r'駕駛沒派到人 (\d+) 次')),
    ('recalls', re.compile(r'出港：召回 (\d+) 次')),
    ('recall_back', re.compile(r'出港：召回 \d+ 次、回船 (\d+) 人')),
    ('recall_missing', re.compile(r'出港：召回 \d+ 次、回船 \d+ 人、沒回 (\d+) 人')),
    ('recall_downed', re.compile(r'沒回 \d+ 人（倒下 (\d+)')),
    ('recall_hurt', re.compile(r'沒回 \d+ 人（[^）]*受傷 (\d+)')),
    ('recall_ordered', re.compile(r'沒回 \d+ 人（[^）]*命令 (\d+)')),
    ('recall_unreachable', re.compile(r'沒回 \d+ 人（[^）]*走不到 (\d+)')),
    ('recall_danger', re.compile(r'沒回 \d+ 人（[^）]*太危險 (\d+)')),
    ('recall_rescuing', re.compile(r'沒回 \d+ 人（[^）]*在救人 (\d+)')),
    ('recall_busy', re.compile(r'沒回 \d+ 人（[^）]*在忙 (\d+)')),
    ('recall_players', re.compile(r'沒回 \d+ 人（[^）]*玩家 (\d+)')),
    ('recall_ontheway', re.compile(r'沒回 \d+ 人（[^）]*在路上 (\d+)')),
    ('recall_unknown', re.compile(r'沒回 \d+ 人（[^）]*不明 (\d+)')),
    ('recall_left', re.compile(r'離港時在外面 (\d+) 人')),
    ('timers_staggered', re.compile(r'計時器：錯開 (\d+) 個')),
    ('timers_peak_max', re.compile(r'計時器：錯開 \d+ 個、同一幀最多 (\d+) 個')),
    ('recount_avg_ms_max', re.compile(r'重算 平均 ([\d.]+) 毫秒')),
    ('recount_slowest_ms_max', re.compile(r'重算 平均 [\d.]+ 毫秒、最慢 ([\d.]+) 毫秒')),
)


class Round:
    """One round's numbers."""

    def __init__(self, index, first_line):
        self.index = index
        self.first_line = first_line
        self.last_line = first_line
        self.start = None
        self.end = None
        self.version = ''
        self.perf_lines = 0
        self.perf_max = {}
        self.problems = {}
        self.exceptions = {}
        self.journal = {k: 0 for k in JOURNAL}
        self.trace = {}
        self.result = ''
        self.result_exc = None
        self.result_inv = 0
        self.v2222 = {k: 0 for k in V2222}
        self.fields = {}
        self.report = {}
        self.lines = 0

    def exception_total(self):
        """The round's exceptions: the RESULT line's exc= when there is one, else the sum over the call sites."""
        return self.result_exc if self.result_exc is not None else sum(self.exceptions.values())

    def flips(self):
        """A->B->A within FLIP_WINDOW s per bot, counted for pairs with idle: {X: n} for idle<->X."""
        counts = {}
        for events in self.trace.values():
            for i in range(len(events) - 2):
                (t0, a), (_, b), (t2, c) = events[i], events[i + 1], events[i + 2]
                if a == c and a != b and t2 is not None and t0 is not None and (t2 - t0).total_seconds() <= FLIP_WINDOW:
                    if a == 'idle' or b == 'idle':
                        other = b if a == 'idle' else a
                        counts[other] = counts.get(other, 0) + 1
        return counts

    def top_perf(self):
        """(ms, slot) of the longest single call, or (0, '')."""
        if not self.perf_max:
            return 0.0, ''
        slot = max(self.perf_max, key=lambda s: self.perf_max[s])
        return self.perf_max[slot], slot


def category(objective):
    """The trace objective's category: the word before '(' or ' →'."""
    m = re.match(r'^(\S+?)\(', objective)
    return (m.group(1) if m else objective.split(' →')[0]).strip()


def stamp(m):
    mo, da, yr, hh, mi, ss = (int(x) for x in m.group(1, 2, 3, 4, 5, 6))
    return datetime.datetime(yr, mo, da, hh, mi, ss)


def read(paths):
    lines = []
    for path in paths:
        day = FILE_DATE.search(os.path.basename(path))
        with open(path, encoding='utf-8-sig', errors='replace') as f:
            for line in f:
                line = line.rstrip('\r\n')
                m = FILE_LINE.match(line)
                if m:
                    # 2.22.2: the log file's line in the console's form ("[MM/DD/YYYY HH:MM:SS] text").
                    yr, mo, da = day.group(1, 2, 3) if day else ('2000', '01', '01')
                    line = f'[{mo}/{da}/{yr} {m.group(1)}:{m.group(2)}:{m.group(3)}] {m.group(4)}'
                lines.append(line)
    return lines


def latest():
    """The newest cwp_*.log in this user's save folder's ModConfigs/CrewWorkPriorities/logs (None: none)."""
    base = os.environ.get('LOCALAPPDATA', '')
    folder = os.path.join(base, 'Daedalic Entertainment GmbH', 'Barotrauma', 'ModConfigs', 'CrewWorkPriorities', 'logs')
    files = sorted(glob.glob(os.path.join(folder, 'cwp_*.log')))
    return files[-1] if files else None


def split_rounds(lines):
    """Round starts: the 2.21.1 opening line when present, else vanilla's 'Round started.'."""
    marker = (lambda s: START in s) if any(START in s for s in lines) else (lambda s: s.strip() == 'Round started.')
    rounds = [Round(0, 0)]
    for i, line in enumerate(lines):
        if marker(line):
            rounds.append(Round(len(rounds), i))
        rounds[-1].last_line = i
    return rounds


def digest(lines):
    rounds = split_rounds(lines)
    r_iter = iter(rounds)
    current = next(r_iter)
    following = next(r_iter, None)
    for i, raw in enumerate(lines):
        while following is not None and i >= following.first_line:
            current, following = following, next(r_iter, None)
        current.lines += 1
        m = TS.match(raw)
        when = stamp(m) if m else None
        text = m.group(7) if m else raw.strip()
        if when is not None:
            current.start = current.start or when
            current.end = when
        if '[CWP' not in text:
            continue
        v = VERSION.search(text)
        if v and not current.version:
            current.version = v.group(1) or v.group(2)
        if '[CWP 效能]' in text:
            current.perf_lines += 1
        if '[CWP 效能]' in text or '[CWP 回合] 效能' in text:
            p = PERF_MAX.search(text)
            if p:
                ms, slot = float(p.group(1)), p.group(2)
                current.perf_max[slot] = max(current.perf_max.get(slot, 0.0), ms)
        if text.startswith('[CWP RESULT]'):
            current.result = text
            r = RESULT_EXC.search(text)
            # 2.27.0: a counter that is 0 isn't written; every RESULT line before it has exc=.
            current.result_exc = int(r.group(1)) if r else 0
            i = RESULT_INV.search(text)
            if i:
                current.result_inv = int(i.group(1))
            for name, value in RESULT_FIELD.findall(text):
                current.fields[name] = int(value)
        if text.startswith('[CWP 回合] '):
            # 2.22.9 / 2.22.10: the report's parts (the last report line of the round wins: it is printed once).
            for key, rx in ROUND_NUMBERS:
                hit = rx.search(text)
                if hit:
                    current.report[key] = float(hit.group(1)) if key.endswith('_ms_max') else int(hit.group(1))
        for key, word in V2222.items():
            if word in text:
                current.v2222[key] += 1
        for key, tag in JOURNAL.items():
            # Only a line of that journal (a round report quoting a provider's tagged line isn't one).
            if text.startswith(tag):
                current.journal[key] += 1
        site = None
        e = EXC_NEW.search(text)
        if e:
            # "第 n 次": the site's count is its largest n (only the 1st-3rd and every 100th are printed).
            site = e.group(1)
            current.exceptions[site] = max(current.exceptions.get(site, 0), int(e.group(2)))
        else:
            e = EXC_MODULE.search(text)
            if e:
                site = e.group(1)
            elif text.startswith('[CWP] '):
                e = EXC_OLD.match(text)
                if e and '：' not in e.group(1):
                    site = e.group(1)
            if site is not None:
                current.exceptions[site] = current.exceptions.get(site, 0) + 1
        # The live check's line, also as the round report's "[CWP 回合] 自檢：…" line.
        failed_check = ('[CWP 自檢]' in text or '[CWP 回合] 自檢' in text) and '失敗' in text and '失敗 0' not in text
        # lines="all" prints every counter as "[CWP 稽核] 計數 …": a count, not a problem.
        counter = text.startswith('[CWP 稽核] 計數')
        # The audit's 【例外】 line repeats a first exception already counted by its [CWP 例外] line.
        echo = text.startswith('[CWP 稽核]【例外】')
        if site is not None or failed_check or (not counter and not echo and any(k in text for k in PROBLEM_KEYS)):
            key = re.sub(r'\d+(\.\d+)?', '#', text)[:90]
            current.problems[key] = current.problems.get(key, 0) + 1
        t = TRACE.search(text)
        if t:
            current.trace.setdefault(t.group(1) + '[' + t.group(2) + ']', []).append((when, category(t.group(3))))
    return [r for r in rounds if r.lines > 0 and (r.index > 0 or r.perf_lines or r.problems or r.exceptions or r.trace)]


def numbers(rounds):
    """The numbers the self-test can assert."""
    out = {
        'rounds': sum(1 for r in rounds if r.index > 0),
        'perf_lines': sum(r.perf_lines for r in rounds),
        'exceptions': sum(r.exception_total() for r in rounds),
        'problems': sum(sum(r.problems.values()) for r in rounds),
        'results': sum(1 for r in rounds if r.result),
        'invariants': sum(r.result_inv for r in rounds),
    }
    best = max(((r.top_perf(), r.index) for r in rounds), default=((0.0, ''), 0))
    out['perf_max_ms'] = best[0][0]
    out['perf_max_slot'] = best[0][1]
    flips = {}
    for r in rounds:
        for k, n in r.flips().items():
            flips[k] = flips.get(k, 0) + n
    out['idle_flips'] = flips
    out['per_round_perf_lines'] = [r.perf_lines for r in rounds if r.index > 0]
    out['journal'] = {k: sum(r.journal[k] for r in rounds) for k in JOURNAL}
    out['v2222'] = {k: sum(r.v2222[k] for r in rounds) for k in V2222}
    fields = {}
    for r in rounds:
        for k, v in r.fields.items():
            fields[k] = max(fields.get(k, 0), v) if k in RESULT_PEAKS else fields.get(k, 0) + v
    out['result_fields'] = fields
    report = {}
    for r in rounds:
        for k, v in r.report.items():
            report[k] = max(report.get(k, 0), v) if k.endswith('_max') else report.get(k, 0) + v
    out['round_report'] = report
    return out


def minutes(r):
    if r.start is None or r.end is None:
        return '?'
    return f'{(r.end - r.start).total_seconds() / 60:.0f} 分'


def render(rounds):
    out = []
    n = numbers(rounds)
    out.append(f'CWP digest：{n["rounds"]} 回合｜[CWP 效能] {n["perf_lines"]} 行｜單次最長 {n["perf_max_ms"]:.1f} 毫秒「{n["perf_max_slot"]}」｜'
               f'問題行 {n["problems"]}｜例外 {n["exceptions"]}｜RESULT {n["results"]}｜不變式 {n["invariants"]}')
    for r in rounds:
        label = f'回合 {r.index}' if r.index > 0 else '開局前'
        when = f'{r.start:%m/%d %H:%M}–{r.end:%H:%M}（{minutes(r)}）' if r.start else '沒有時間戳'
        out.append(f'{label}｜{when}｜{("CWP " + r.version) if r.version else "版本不明"}｜行 {r.first_line + 1}–{r.last_line + 1}')
        ms, slot = r.top_perf()
        per_slot = '、'.join(f'{s} {v:.1f}' for s, v in sorted(r.perf_max.items(), key=lambda kv: -kv[1])[:3])
        if r.perf_lines or r.perf_max:
            out.append(f'  效能：{r.perf_lines} 行｜單次最長 {ms:.1f} 毫秒「{slot}」｜各功能最長：{per_slot}')
        problems = sum(r.problems.values())
        exc = '、'.join(f'{s}×{c}' for s, c in sorted(r.exceptions.items(), key=lambda kv: -kv[1])[:3])
        out.append(f'  問題：{problems} 行{("｜例外：" + exc) if exc else ""}' +
                   (f'｜最多：{max(r.problems, key=lambda k: r.problems[k])} ×{max(r.problems.values())}' if r.problems else ''))
        flips = sorted(r.flips().items(), key=lambda kv: -kv[1])[:2]
        journal = '、'.join(f'{k} {v}' for k, v in r.journal.items() if v)
        flip_words = '、'.join(f'idle↔{k} {v}' for k, v in flips)
        if journal or flip_words:
            out.append(f'  計數：{journal or "沒有日誌行"}{("｜來回：" + flip_words) if flip_words else ""}')
        news = '、'.join(f'{k} {v}' for k, v in r.v2222.items() if v)
        if news:
            out.append(f'  2.22.2：{news}')
        if r.report:
            out.append('  回合報告：' + '、'.join(f'{k} {v:g}' for k, v in r.report.items()))
        if r.result:
            out.append(f'  {r.result}')
    if len(out) > MAX_LINES:
        cut = len(out) - (MAX_LINES - 1)
        out = out[:MAX_LINES - 1] + [f'…（還有 {cut} 行，略；用較少的檔案再跑一次）']
    return out


def selftest(log, expected_path):
    with open(expected_path, encoding='utf-8') as f:
        expected = json.load(f)
    got = numbers(digest(read([log])))
    ok = fail = 0
    for key, want in expected.items():
        have = got.get(key)
        if isinstance(want, float) or isinstance(have, float):
            good = have is not None and abs(float(have) - float(want)) < 0.05
        elif isinstance(want, dict):
            good = isinstance(have, dict) and all(have.get(k) == v for k, v in want.items())
        else:
            good = have == want
        if good:
            ok += 1
        else:
            fail += 1
            print(f'DIGEST FAIL {key}: expected {want!r}, got {have!r}')
    print(f'DIGEST SELFTEST ok={ok} fail={fail}')
    return 0 if fail == 0 and ok > 0 else 1


def main(argv):
    sys.stdout.reconfigure(encoding='utf-8')
    if len(argv) >= 1 and argv[0] == '--selftest':
        if len(argv) != 3:
            print('usage: digest.py --selftest LOG EXPECTED.json')
            return 2
        return selftest(argv[1], argv[2])
    if argv == ['--latest']:
        path = latest()
        if path is None:
            print('digest.py --latest: 找不到 cwp_*.log')
            return 2
        print(path)
        argv = [path]
    if not argv:
        print(__doc__)
        return 2
    for line in render(digest(read(argv))):
        print(line)
    return 0


if __name__ == '__main__':
    sys.exit(main(sys.argv[1:]))
