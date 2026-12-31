"""2.22.3 (K4): the settings window's labels against the static key list.

Reads tools/work/settings.tsv (written by `inspect.ps1 settings`) and the
CrewWorkPriorities/Texts/Settings/Labels.*.xml files (the languages of Texts/Languages.xml), and checks that:
  - every key has cwp.setting.<key> (root attributes: cwp.setting.root.<attr>) in every complete language;
  - every setting, including numbers, choices and lists, also has cwp.setting.<key>.desc;
  - every section has cwp.section.<section>, every tab cwp.tab.<tab>, and every Choice value
    cwp.choice.<value> (a space in a value is written as _, which is not allowed in an XML tag);
  - no tag in those namespaces is an orphan (a .desc on a known key is allowed for any type);
  - no tag is empty, doubled, or present in one language and missing in another;
  - the [placeholder] sets of a tag are the same in every language;
  - 2.22.9 (SPEC-2.22.9 §8.5, review spec-4): no live note of priorities.xml (after the release-notes
    block) and no label promises a fallback that no longer exists (cwp_board legacy, 舊路徑, "回到/改回/
    退回/照 2.20.7"); version stamps such as "（2.20.7）" are fine. Self-check 設定 (b) reads the same words.
  - 2.22.10 review (spec-8, SPEC-2.22.10 §3.1): every fix="name" / fix="!name" in a medical XML of the mod
    names a live fix switch (a <CareFixes> attribute, "Section.attr", or any section's attribute, the order
    MedicalKnowledge.FixSwitch reads), never a retired or unknown key.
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
# 2.24.0: the languages are the rows of Texts/Languages.xml: a complete one has every label, of another one's what is missing is
# only counted here (its players read English; the hook's TEXTS asks a complete="lines" language for them before a release), but
# what is there is held to the same rules.
LANGUAGES = ET.parse(os.path.join(HERE, '..', 'CrewWorkPriorities', 'Texts', 'Languages.xml')).getroot().findall('language')
LANGS = [(e.get('file'), f'Labels.{e.get("file")}.xml') for e in LANGUAGES if e.get('complete') == 'true']
PARTIAL = [(e.get('file'), f'Labels.{e.get("file")}.xml') for e in LANGUAGES if e.get('complete') != 'true']
SPACES = ('cwp.setting.', 'cwp.section.', 'cwp.tab.', 'cwp.choice.')
PLACEHOLDER = re.compile(r'\[[^\]\s]+\]')
SHOW = 40
PRIORITIES = os.path.join(HERE, '..', 'CrewWorkPriorities', 'priorities.xml')
MOD = os.path.join(HERE, '..', 'CrewWorkPriorities')
FIX_ATTR = re.compile(r'<(\w+)\b[^>]*?\sfix="([^"]*)"')
COMMENT = re.compile(r'<!--.*?-->', re.S)
STALE = re.compile(r'cwp_board legacy(?! 已在 2\.22\.9 退役)|舊路徑|(?:回到|改回|退回|照) ?2\.20\.7')


def stale_notes(path, label_texts):
    """Returns problems: live priorities.xml notes and labels that promise a deleted fallback."""
    problems = []
    if os.path.exists(path):
        live = False
        for n, line in enumerate(open(path, encoding='utf-8').read().splitlines(), 1):
            if not live:
                live = '<CrewWorkPriorities ' in line
                continue
            if STALE.search(line):
                problems.append(f'priorities.xml:{n}: stale fallback note: {line.strip()[:80]}')
    for lang, texts in label_texts.items():
        for tag, text in texts.items():
            if STALE.search(text):
                problems.append(f'{lang}: <{tag}> promises a deleted fallback')
    return problems


def fix_names(rows):
    """Returns problems: fix= names in the mod's medical XML files that are not a live fix switch.

    Case-sensitive, as MedicalKnowledge.FixSwitch compares (2.22.10 recheck 2, r2a-6): "OutsideRetry" is no switch in game.
    """
    switches = {(r['section'], r['attr']) for r in rows if r['source'] == 'fixes' and r['type'] == 'bool'}
    problems = []
    for folder, _, names in os.walk(MOD):
        for name in names:
            if not (name.lower().startswith('medical') and name.lower().endswith('.xml')):
                continue
            path = os.path.join(folder, name)
            text = COMMENT.sub(lambda m: '\n' * m.group(0).count('\n'), open(path, encoding='utf-8-sig').read())
            for m in FIX_ATTR.finditer(text):
                raw = m.group(2).strip()
                raw = raw[1:].strip() if raw.startswith('!') else raw
                if raw.find('.') > 0:
                    ok = tuple(raw.split('.', 1)) in switches
                else:
                    ok = ('CareFixes', raw) in switches or any(a == raw for _, a in switches)
                if not ok:
                    line = text.count('\n', 0, m.start()) + 1
                    rel = os.path.relpath(path, os.path.join(HERE, '..')).replace(os.sep, '/')
                    problems.append(f'{rel}:{line}: <{m.group(1)} fix="{m.group(2)}"> names no live fix switch (retired or unknown)')
    return problems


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

    partial = []
    for lang, name in PARTIAL:
        if not os.path.exists(os.path.join(DIR, name)):
            continue
        texts, problems = read_labels(os.path.join(DIR, name))
        gaps += problems
        partial.append(f'{lang} {len(required & set(texts))} of {len(required)}')
        # Even an unfinished translation must explain each setting it labels.
        for label in names:
            if label in texts and label + '.desc' not in texts:
                gaps.append(f'{lang}: missing <{label}.desc>')
        for tag in sorted(texts):
            if tag.startswith(SPACES) and tag not in required and not (tag.endswith('.desc') and tag[:-5] in known):
                orphans.append(f'{lang}: orphan <{tag}>')
            ours = files[LANGS[0][0]].get(tag)
            if ours is not None and set(PLACEHOLDER.findall(texts[tag])) != set(PLACEHOLDER.findall(ours)):
                gaps.append(f'<{tag}> placeholders differ: {lang} {PLACEHOLDER.findall(texts[tag])}, {LANGS[0][0]} {PLACEHOLDER.findall(ours)}')
    gaps += stale_notes(PRIORITIES, files)
    gaps += fix_names(rows)

    counts = [sum(1 for n in names if n in files[lang] and files[lang][n]) for lang, _ in LANGS]
    print('labels: ' + '/'.join(str(c) for c in counts) + f', orphans {len(orphans)}' + (' (' + ', '.join(partial) + ')' if partial else ''))
    for line in (gaps + orphans)[:SHOW]:
        print('  ' + line)
    if len(gaps) + len(orphans) > SHOW:
        print(f'  ... {len(gaps) + len(orphans) - SHOW} more')
    sys.exit(1 if gaps or orphans or any(c != len(names) for c in counts) else 0)


if __name__ == '__main__':
    main()
