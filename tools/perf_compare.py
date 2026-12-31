"""Compare two cumulative [CWP 量測] snapshots from Perf.Table.cs, without the game.

python -I tools/perf_compare.py before.log after.log --before 1 --after 1
python -I tools/perf_compare.py --check
"""
import argparse
from dataclasses import dataclass
from decimal import Decimal
from pathlib import Path
import re
import sys


TAG = '[CWP 量測]'
OPEN = re.compile(r'\[CWP 回合\] 開始：CWP ([^｜]+)｜船 ([^｜]+)｜bot (\d+)、玩家 (\d+)')
HEADER = re.compile(
    r'第 (\d+) 到 (\d+) 秒｜功能 ([\d.,]+) 毫秒/秒｜自檢 ([\d.,]+)、工作追蹤 ([\d.,]+)、事件紀錄 ([\d.,]+)'
    r'｜抽樣的補丁 ([\d.,]+)（不在功能內）｜配置 ([\d.,]+) MB/秒、回收停頓 ([\d.,]+) 毫秒/秒｜')
FRAMES = re.compile(r'畫格：超過 8 毫秒 (\d+)、超過 16.7 毫秒 (\d+)、超過 250 毫秒 (\d+)')
DIAGNOSTICS = {'自檢', '工作追蹤紀錄', '事件紀錄'}


@dataclass
class Snapshot:
    number: int
    line: int
    context: tuple
    start: int
    end: int
    totals: tuple
    features: dict
    settings: str = ""
    mixed: bool = False
    skipped: int = 0


def value(text):
    # C# interpolation uses the host's decimal separator.
    if not re.fullmatch(r'\d+(?:[.,]\d+)?', text):
        raise ValueError('數值不完整')
    return Decimal(text.replace(',', '.'))


def parse(block, number, line, context):
    head = HEADER.match(block[0])
    frames = FRAMES.match(block[1]) if len(block) >= 5 else None
    if not head or not frames or not block[2].startswith('前 ') or not block[3].startswith('功能｜毫秒/秒｜'):
        raise ValueError('表頭或資料列不完整')
    start, end = map(int, head.group(1, 2))
    if end <= start:
        raise ValueError('量測時間不足一秒')
    totals = tuple(map(value, head.groups()[2:]))
    # FrameMark.Round excludes the warm-up. Compare rates even for different round lengths.
    totals += tuple(Decimal(n) * 60 / (end - start) for n in frames.groups())
    features = {}
    other = 0
    for row in block[4:]:
        fields = row.split('｜')
        name = fields[0]
        if re.fullmatch(r'其他 \d+ 項', name) and len(fields) == 2:
            other = value(fields[1])
            break
        if len(fields) != 8 or not name or name in features:
            raise ValueError('資料列不完整或重複')
        if name.startswith('└') or name in DIAGNOSTICS:
            continue
        cost = value(fields[1])
        calls = value(fields[2]) / (end - start)
        peak = value(fields[4].split('（')[0])
        value(fields[-1])
        features[name] = cost, calls, peak

    # Header and rows are independent rounded views of the same feature time.
    # Detect a block cut off after a valid row, including a missing "other" line.
    tolerance = Decimal('0.005') + Decimal('0.0005') * (len(features) + 1)
    if abs(sum(row[0] for row in features.values()) + other - totals[0]) > tolerance:
        raise ValueError('各列加總與功能總計不符，可能截斷')
    settings = re.search(r'patchclock=[01] record=[01]', block[0])
    return Snapshot(number, line, context, start, end, totals, features, settings[0] if settings else "")


def blocks(lines):
    """LogFile.Write indents continuations. Keep at most one table, not entire logs."""
    context = ()
    mixed = False
    block = []
    for line, raw in enumerate(lines, 1):
        text = raw.strip()
        if block:
            row = '｜' in text and '[CWP' not in text and not re.match(r'\[|\d\d:\d\d:', text)
            if text.startswith(('畫格：', '前 ')) or row:
                block.append(text)
                if not text.startswith('其他 '):
                    continue
            yield first, context, block, mixed
            block = []
        if '[CWP 回合] 開始' in text:
            opened = OPEN.search(text)
            context = opened.groups() if opened else ()
            mixed = False
        if '[CWP 測試] > cwp:cpu' in text or '[CWP 測試] cpu：' in text:
            mixed = True
        if TAG in text:
            block = [text.partition(TAG)[2].strip()]
            first = line
    if block:
        yield first, context, block, mixed


def select(path, wanted=None):
    latest = None
    problem = f'找不到第 {wanted} 份量測' if wanted else f'找不到 {TAG}'
    with path.open(encoding='utf-8-sig', errors='replace') as stream:
        for number, (first, context, block, mixed) in enumerate(blocks(stream), 1):
            if wanted and number != wanted:
                continue
            try:
                latest = parse(block, number, first, context)
                latest.mixed = mixed
            except ValueError as exc:
                problem = f'第 {number} 份（第 {first} 行）{exc}'
                if wanted:
                    break
                if latest:
                    latest.skipped += 1
            else:
                if wanted:
                    break
    if not latest:
        raise ValueError(f'{path}　{problem}')
    return latest


def change(a, b):
    return f'{a:.3f} → {b:.3f}（{b - a:+.3f}）'


def report(before, after, top):
    for label, snap in [('前', before), ('後', after)]:
        version, _, bots, players = snap.context or ('?', '', '?', '?')
        yield (f'{label}　第 {snap.number} 份，第 {snap.line} 行｜CWP {version}，bot {bots}、玩家 {players}'
               f'｜第 {snap.start} 到 {snap.end} 秒')
        if snap.settings:
            yield f'{label}檔取樣設定　{snap.settings}'
        if snap.mixed:
            yield f'注意　{label}檔包含交替開關 CWP 的 CPU 測試，不能當作正常遊玩的基準'
        if snap.skipped:
            yield f'注意　{label}檔末尾另有 {snap.skipped} 份無法使用的量測，已略過'
    if not before.settings or not after.settings:
        yield '注意　舊紀錄缺少計時或錄製設定，請另行核對'
    elif before.settings != after.settings:
        yield '注意　逐次計時或工作板錄製設定不同'
    if (before.start, before.end) != (after.start, after.end):
        yield '注意　量測區間不同，請用 --before 與 --after 選取相同區間'
    if not before.context or not after.context:
        yield '注意　缺少開局資料，無法核對船和人數'
    elif before.context[1:] != after.context[1:]:
        yield '注意　船或人數不同'
    labels = ['功能 ms/s', '自檢 ms/s', '工作追蹤 ms/s', '事件紀錄 ms/s', '抽樣補丁 ms/s',
              '配置 MB/s', '回收停頓 ms/s', '>8 ms 格/分', '>16.7 ms 格/分', '>250 ms 格/分']
    for label, a, b in zip(labels, before.totals, after.totals):
        yield f'{label}　{change(a, b)}'
    left, right = before.features, after.features
    both = sorted(left.keys() & right.keys(), key=lambda k: (-abs(right[k][0] - left[k][0]), k))
    yield f'共同列出的功能 {len(both)} 項，依每秒耗時差異大小排序（後減前，已排除細項與診斷）'
    for name in both[:top]:
        a, b = left[name], right[name]
        yield f'{name}｜ms/s {change(a[0], b[0])}｜次/s {a[1]:.2f} → {b[1]:.2f}｜最長 ms {a[2]} → {b[2]}'
    for label, here, there in [('前', left, right), ('後', right, left)]:
        names = sorted(here.keys() - there.keys(), key=lambda k: (-here[k][0], k))
        if names:
            shown = '、'.join(f'{k} {here[k][0]}' for k in names[:top])
            yield f'僅{label}表列出 {len(names)} 項（另一表可能併入其他，ms/s）　{shown}'


def check():
    sample = Path(__file__).with_name('samples') / 'perf-compare.txt'
    expected = sample.with_suffix('.expected.txt').read_text(encoding='utf-8').splitlines()
    actual = list(report(select(sample, 1), select(sample), 5))
    if actual != expected:
        import difflib
        print('\n'.join(difflib.unified_diff(expected, actual, lineterm='')))
        return 1
    print('PERF COMPARE OK')
    return 0


def main():
    sys.stdout.reconfigure(encoding='utf-8')
    sys.stderr.reconfigure(encoding='utf-8')
    parser = argparse.ArgumentParser(description='比較兩份 CWP 量測表。請使用相同的船、人數、任務與設定。')
    parser.add_argument('logs', type=Path, nargs='*', metavar='LOG', help='前後兩個紀錄檔，可用同一檔案兩次')
    parser.add_argument('--before', type=int, help='前檔第幾份量測（從 1 起，預設最後一份完整表）')
    parser.add_argument('--after', type=int, help='後檔第幾份量測（從 1 起，預設最後一份完整表）')
    parser.add_argument('--top', type=int, default=5, help='每組最多幾項（預設 5）')
    parser.add_argument('--check', action='store_true', help='核對內附範例')
    args = parser.parse_args()
    try:
        if args.check:
            return check()
        if len(args.logs) != 2 or any(x is not None and x < 1 for x in (args.before, args.after, args.top)):
            parser.error('需要兩個紀錄檔，表號與項數須為正整數')
        first = select(args.logs[0], args.before)
        last = select(args.logs[1], args.after)
        for line in report(first, last, args.top):
            print(line)
    except (ValueError, OSError) as exc:
        parser.error(str(exc))
    return 0


if __name__ == '__main__':
    sys.exit(main())
