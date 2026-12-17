"""2.22.3 (K4): the settings window's labels against the static key list.

Reads tools/work/settings.tsv (written by `inspect.ps1 settings`) and the three
CrewWorkPriorities/Texts/Settings/Labels.*.xml files, and checks that:
  - every key has cwp.setting.<key> (root attributes: cwp.setting.root.<attr>) in all three languages;
  - every Bool and every root attribute also has cwp.setting.<key>.desc;
  - every section has cwp.section.<section>, every tab cwp.tab.<tab>, and every Choice value
    cwp.choice.<value> (a space in a value is written as _, which is not allowed in an XML tag);
  - no tag in those namespaces is an orphan (a .desc on a known key is allowed for any type);
  - no tag is empty, doubled, or present in one language and missing in another;
  - the [placeholder] sets of a tag are the same in all three languages.
Prints `labels: N/N/N, orphans K` and exits 1 on any gap.

Usage: python tools/settings_labels.py [settings.tsv] [labels dir]
"""
import os
import re
import sys
import xml.etree.ElementTree as ET

HERE = os.path.dirname(os.path.abspath(__file__))
TSV = sys.argv[1] if len(sys.argv) > 1 else os.path.join(HERE, 'work', 'settings.tsv')
DIR = sys.argv[2] if len(sys.argv) > 2 else os.path.join(HERE, '..', 'CrewWorkPriorities', 'Texts', 'Settings')
LANGS = [('en', 'Labels.English.xml'), ('zh-TW', 'Labels.TraditionalChinese.xml'), ('zh-CN', 'Labels.SimplifiedChinese.xml')]
SPACES = ('cwp.setting.', 'cwp.section.', 'cwp.tab.', 'cwp.choice.')
PLACEHOLDER = re.compile(r'\[[^\]\s]+\]')
SHOW = 40


def read_tsv(path):
    """Returns (tabs, rows) from settings.tsv; rows are dicts by the header line."""
    if not os.path.exists(path):
        print(f'labels: no key list at {path} (run: tools\\inspect.ps1 settings ..\\CrewWorkPriorities\\CSharp\\Shared work\\settings.tsv)')
        sys.exit(1)
    lines = [l for l in open(path, encoding='utf-8').read().splitlines() if l.strip()]
    if not lines or not lines[0].startswith('#tabs\t'):
        print(f'labels: {path} has no #tabs line')
        sys.exit(1)
    tabs = [t for t in lines[0].split('\t')[1].split(',') if t]
    head = lines[1].split('\t')
    return tabs, [dict(zip(head, l.split('\t'))) for l in lines[2:]]


def read_labels(path):
    """Returns (tag -> text, problems) for one label file."""
    problems = []
    try:
        root = ET.parse(path).getroot()
    except (ET.ParseError, OSError) as e:
        return {}, [f'{os.path.basename(path)}: {e}']
    texts = {}
    for el in root:
        tag = el.tag.lower()
        text = (el.text or '').strip()
        if tag in texts:
            problems.append(f'{os.path.basename(path)}: <{el.tag}> twice')
        if not text:
            problems.append(f'{os.path.basename(path)}: <{el.tag}> is empty')
        texts[tag] = text
    return texts, problems


def main():
    tabs, rows = read_tsv(TSV)
    names = []
    required = set()
    known = set()
    for r in rows:
        label = r['label'].lower()
        names.append(label)
        required.add(label)
        known.add(label)
        if r['type'] == 'bool' or r['source'] == 'root':
            required.add(label + '.desc')
        for c in filter(None, r.get('choices', '').split(',')):
            required.add('cwp.choice.' + c.replace(' ', '_').lower())
        if r['section']:
            required.add('cwp.section.' + r['section'].lower())
    for t in tabs:
        required.add('cwp.tab.' + t.lower())

    gaps = []
    orphans = []
    files = {}
    for lang, name in LANGS:
        texts, problems = read_labels(os.path.join(DIR, name))
        gaps += problems
        files[lang] = texts
        for tag in sorted(required - set(texts)):
            gaps.append(f'{lang}: missing <{tag}>')
        for tag in sorted(texts):
            if not tag.startswith(SPACES) or tag in required:
                continue
            if tag.endswith('.desc') and tag[:-5] in known:
                continue
            orphans.append(f'{lang}: orphan <{tag}>')

    every = set().union(*(set(t) for t in files.values()))
    for tag in sorted(every):
        have = [lang for lang, _ in LANGS if tag in files[lang]]
        if len(have) != len(LANGS) and tag not in required:
            gaps.append(f'<{tag}> only in {", ".join(have)}')
        if len(have) == len(LANGS):
            sets = {lang: sorted(set(PLACEHOLDER.findall(files[lang][tag]))) for lang, _ in LANGS}
            if len({tuple(s) for s in sets.values()}) > 1:
                gaps.append(f'<{tag}> placeholders differ: ' + '; '.join(f'{l} {s}' for l, s in sets.items()))

    counts = [sum(1 for n in names if n in files[lang] and files[lang][n]) for lang, _ in LANGS]
    print('labels: ' + '/'.join(str(c) for c in counts) + f', orphans {len(orphans)}')
    for line in (gaps + orphans)[:SHOW]:
        print('  ' + line)
    if len(gaps) + len(orphans) > SHOW:
        print(f'  ... {len(gaps) + len(orphans) - SHOW} more')
    sys.exit(1 if gaps or orphans or any(c != len(names) for c in counts) else 0)


if __name__ == '__main__':
    main()
