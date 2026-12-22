"""2.23.1 (L1): the texts of the lines that are written as Traditional Chinese literals at their call.

The code keeps its literals; their translations are files keyed by the literal's own words. `inspect.ps1 texts` lists every
literal that reaches a player (tools/inspect/Texts.cs: key, kinds, area, place, template, values), and this script keeps
CrewWorkPriorities/Texts/Lines/Said.<Language>.xml in step with that list:

  python tools/texts.py update            writes Said.TraditionalChinese.xml anew from the list (the source's own texts), keeps the
                                          other languages' texts of the keys that are still there, drops the others, and makes
                                          the missing Simplified Chinese ones (characters and the words that differ). Prints
                                          what a language has no text for.
  python tools/texts.py fill <Language> <file.tsv>
                                          takes texts from a file of "key<TAB>text" lines (a translator's work), then updates.
  python tools/texts.py missing <Language> [all]
                                          "key<TAB>Traditional Chinese<TAB>place<TAB>values" of what has no text yet (all: of
                                          everything), to hand to a translator or to fill.
  python tools/texts.py check [--server]  the pre-commit hook's SAID: every literal of the list is in the files, no file has one
                                          the code no longer has (not asked with --server: that list lacks the client's), every
                                          language of COMPLETE has every text, and no text has a [number] its source lacks.

A changed literal is a new key: its old translations go, so a text can never say something its line no longer says.
"""
import ctypes
import os
import re
import sys
import xml.etree.ElementTree as ET
from xml.sax.saxutils import escape

HERE = os.path.dirname(os.path.abspath(__file__))
LIST = os.path.join(HERE, 'work', 'texts.tsv')
FOLDER = os.path.join(HERE, '..', 'CrewWorkPriorities', 'Texts', 'Lines')
SOURCE = 'TraditionalChinese'
PREFIX = 'cwptext.'
NAMES = {'TraditionalChinese': 'Traditional Chinese', 'SimplifiedChinese': 'Simplified Chinese'}
SPACELESS = ('TraditionalChinese', 'SimplifiedChinese', 'Japanese')
COMPLETE = ('English', 'SimplifiedChinese')
HOLE = re.compile(r'\[\d+\]')
IDEOGRAPH = re.compile('[\u3400-\u9fff\uf900-\ufaff]')

# What Windows's character map leaves, and the words the two write differently (as in the hand-made SimplifiedChinese files).
CHARS = str.maketrans('後麼麽於乾徵帳著', '后么么于干征账着')
WORDS = (('公尺', '米'), ('反应炉', '反应堆'), ('潜水衣', '潜水服'), ('潜水装', '潜水服'), ('伺服器', '服务器'), ('主控台', '控制台'), ('主控室', '指挥室'),
         ('伤患', '伤员'), ('资料夹', '文件夹'), ('设定', '设置'), ('预设', '默认'), ('视窗', '窗口'), ('程式', '程序'), ('起子', '刀'), ('介面', '界面'),
         ('氧气瓶', '氧气罐'), ('「', '“'), ('」', '”'))


def path_of(language):
    return os.path.join(FOLDER, f'Said.{language}.xml')


def unescape(s):
    return re.sub(r'\\(.)', lambda m: {'t': '\t', 'n': '\n'}.get(m.group(1), m.group(1)), s)


def listed():
    """{key: (template, place, values)} of the lines said by the crew."""
    rows = {}
    with open(LIST, encoding='utf-8') as f:
        for line in f:
            key, kinds, _area, place, template, values = line.rstrip('\n').split('\t')
            if any(k.startswith('say:') for k in kinds.split(',')):
                rows[key] = (unescape(template), place, unescape(values))
    return rows


def read(language):
    """{key: text} of a language's file ({} without one)."""
    if not os.path.exists(path_of(language)):
        return {}
    texts = {}
    for e in ET.parse(path_of(language)).getroot():
        if isinstance(e.tag, str) and e.tag.startswith(PREFIX):
            texts[e.tag[len(PREFIX):]] = (e.text or '').replace('\\n', '\n')
    return texts


def languages():
    return sorted(m.group(1) for m in (re.match(r'^Said\.(\w+)\.xml$', f) for f in os.listdir(FOLDER)) if m)


def simplified(text):
    """Traditional to Simplified Chinese: Windows's character map, the rest by the tables above; None on another system."""
    if not hasattr(ctypes, 'windll'):
        return None
    buffer = ctypes.create_unicode_buffer(len(text) * 2 + 4)
    n = ctypes.windll.kernel32.LCMapStringEx('zh-CN', 0x02000000, text, len(text), buffer, len(buffer), None, None, 0)
    text = buffer[:n].translate(CHARS)
    for a, b in WORDS:
        text = text.replace(a, b)
    return text


def write(language, rows, texts):
    out = ['<?xml version="1.0" encoding="utf-8"?>',
           '<!-- 2.23.1: the lines written as Traditional Chinese literals in the code, by the source file they are in. The tag is a key made of the',
           f'     literal\'s own words; [0], [1]... are its values (any order, each may be left out). tools/texts.py writes this file{"" if language == SOURCE else " and keeps its texts"}. -->',
           f'<infotexts language="{NAMES.get(language, language)}" nowhitespace="{"true" if language in SPACELESS else "false"}">']
    place = None
    for key in sorted((k for k in rows if k in texts), key=lambda k: (rows[k][1].rsplit(':', 1)[0], k)):
        file = rows[key][1].rsplit(':', 1)[0]
        if file != place:
            place = file
            out.append(f'  <!-- {file} -->')
        text = escape(texts[key]).replace('\n', '\\n')
        out.append(f'  <{PREFIX}{key}>{text}</{PREFIX}{key}>')
    out.append('</infotexts>')
    with open(path_of(language), 'w', encoding='utf-8', newline='\n') as f:
        f.write('\n'.join(out) + '\n')


def update(filled=None):
    rows = listed()
    known = set(languages()) | set(COMPLETE) | set(filled or {})
    write(SOURCE, rows, {k: v[0] for k, v in rows.items()})
    for language in sorted(known - {SOURCE}):
        texts = read(language)
        texts.update((filled or {}).get(language, {}))
        if language == 'SimplifiedChinese':
            for key, (template, _, _) in rows.items():
                if key not in texts:
                    made = simplified(template)
                    if made is not None:
                        texts[key] = made
        gone = [k for k in texts if k not in rows]
        write(language, rows, texts)
        print(f'TEXTS {language}: {sum(k in texts for k in rows)} of {len(rows)}, dropped {len(gone)}, missing {sum(k not in texts for k in rows)}')
    return 0


def fill(language, path):
    texts = {}
    with open(path, encoding='utf-8') as f:
        for n, line in enumerate(f, 1):
            if '\t' not in line:
                continue
            key, text = line.rstrip('\r\n').split('\t', 1)
            if key in texts and texts[key] != unescape(text):
                print(f'{path}:{n}: {key} twice, the later one is taken')
            texts[key] = unescape(text)
    rows = listed()
    for key in [k for k in texts if k not in rows]:
        print(f'  {key} is no line of the code: left out')
        del texts[key]
    return update({language: texts})


def missing(language, everything):
    have = {} if everything else read(language)
    for key, (template, place, values) in sorted(listed().items(), key=lambda r: (r[1][1], r[0])):
        if key not in have:
            print('\t'.join(x.replace('\\', '\\\\').replace('\n', '\\n').replace('\t', '\\t') for x in (key, template, place, values)))
    return 0


def check(server):
    rows, problems = listed(), []
    source = read(SOURCE)
    lost = [k for k in rows if k not in source]
    stale = [] if server else [k for k in source if k not in rows]
    for key in lost[:20]:
        problems.append(f'{rows[key][1]}: "{rows[key][0][:60]}" is not in Texts/Lines/Said.*.xml')
    for key in stale[:20]:
        problems.append(f'Said.{SOURCE}.xml: {PREFIX}{key} "{source[key][:60]}" is no longer in the code')
    if lost or stale:
        problems.append(f'{len(lost)} new, {len(stale)} gone: run tools\\inspect.ps1 texts, then python tools/texts.py missing English, translate, fill')
    counts = []
    for language in sorted(set(languages()) | set(COMPLETE)):
        texts = read(language)
        gap = [k for k in source if k not in texts]
        counts.append(f'{language}={len(texts)}')
        if gap and language in COMPLETE:
            problems.append(f'Said.{language}.xml: {len(gap)} text(s) missing: {", ".join(gap[:6])}')
        for key, text in texts.items():
            holes = set(HOLE.findall(text)) - set(HOLE.findall(source.get(key, '')))
            if key not in source:
                problems.append(f'Said.{language}.xml: {PREFIX}{key} has no source text')
            elif holes:
                problems.append(f'Said.{language}.xml: {PREFIX}{key} has {", ".join(sorted(holes))}, its source does not')
            elif not text.strip() or (language not in SPACELESS and IDEOGRAPH.search(text) and not IDEOGRAPH.search(''.join(re.findall(r'\[CWP [^\]]*\]', text)))):
                problems.append(f'Said.{language}.xml: {PREFIX}{key} is empty or still Chinese: "{text[:40]}"')
    for p in problems[:40]:
        print('  ' + p)
    print(f'SAID lines={len(rows)} {" ".join(counts)} problems={len(problems)}')
    return 1 if problems else 0


def main(argv):
    sys.stdout.reconfigure(encoding='utf-8')
    if argv[:1] == ['update']:
        return update()
    if argv[:1] == ['fill'] and len(argv) == 3:
        return fill(argv[1], argv[2])
    if argv[:1] == ['missing'] and len(argv) >= 2:
        return missing(argv[1], 'all' in argv[2:])
    if argv[:1] == ['check']:
        return check('--server' in argv)
    print(__doc__)
    return 2


if __name__ == '__main__':
    sys.exit(main(sys.argv[1:]))
