"""2.23.1, 2.24.0 (L1): the texts of the lines that are written as Traditional Chinese literals at their call.

The code keeps its literals; their translations are files keyed by the literal's own words. `inspect.ps1 texts` lists every
literal that reaches a player (tools/inspect/Texts.cs: key, kinds, area, place, template, values), and this script keeps the
files in step with that list. The words the mod reads from its own data files (DATA below: an operation's name, a step's label)
are put into lines too, so they are in the first set as well. Two sets:

  Texts/Lines/Said.<Language>.xml   what the crew says, and the reasons and conditions inside (kind say)
  Texts/Log/<Area>.<Language>.xml   what F3 and the log file show as a problem or a key line (kinds problem and key, at most
                                    LOG_DEPTH steps from the call); detail lines have no files yet and stay as written

  python tools/texts.py update            writes the TraditionalChinese files anew from the list (the source's own texts), keeps
                                          the other languages' texts of the keys that are still there, drops the others, and
                                          makes the missing Simplified Chinese ones (characters and the words that differ).
  python tools/texts.py fill <Language> <file.tsv>
                                          takes texts from a file of "key<TAB>text" lines (a translator's work), then updates.
  python tools/texts.py missing <Language> [said|log] [all]
                                          "key<TAB>Traditional Chinese<TAB>place<TAB>values<TAB>English" of what has no text yet
                                          (all: of everything), to hand to a translator or to fill.
  python tools/texts.py check [--server]  the pre-commit hook's SAID: every literal of the list is in the files, no file has one
                                          the code no longer has (not asked with --server: that list lacks the client's), every
                                          complete language (Texts/Languages.xml) has every text, and no text has a [number] its
                                          source lacks. What a language that is not complete lacks is only counted.
  python tools/texts.py pack <mod folder> 2.27.0, for an INSTALLED copy only (install-to-game.ps1 calls it): the Text files its
                                          filelist.xml names become one per language, Texts/<Language>.xml. The game prints a white
                                          console line for every English text file it reads late, before any mod runs, and CWP had
                                          half of them. Read back and compared tag for tag first; with one difference, a tag that
                                          comes twice, a file that is missing or something nested nothing is changed. The
                                          repository keeps its split files and is refused.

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
TEXTS = os.path.join(HERE, '..', 'CrewWorkPriorities', 'Texts')
FILELIST = os.path.join(HERE, '..', 'CrewWorkPriorities', 'filelist.xml')
LOG_DEPTH = 3
HOLE = re.compile(r'\[\d+\]')
IDEOGRAPH = re.compile('[\u3400-\u9fff\uf900-\ufaff]')
TAG = re.compile(r'\[CWP[^\]]*\]')

# What Windows's character map leaves, and the words the two write differently (as in the hand-made SimplifiedChinese files).
CHARS = str.maketrans('後麼麽於乾徵帳著', '后么么于干征账着')
WORDS = (('公尺', '米'), ('反应炉', '反应堆'), ('潜水衣', '潜水服'), ('潜水装', '潜水服'), ('伺服器', '服务器'), ('主控台', '控制台'), ('主控室', '指挥室'),
         ('伤患', '伤员'), ('资料夹', '文件夹'), ('设定', '设置'), ('预设', '默认'), ('视窗', '窗口'), ('程式', '程序'), ('起子', '刀'), ('介面', '界面'),
         ('氧气瓶', '氧气罐'), ('「', '“'), ('」', '”'))


class Language:
    def __init__(self, e):
        self.name, self.file = e.get('name'), e.get('file')
        self.cjk, self.complete = e.get('cjk') == 'true', e.get('complete') == 'true'
        self.lines = self.complete or e.get('complete') == 'lines'  # every text but the console's

    def asked(self, s):
        return self.complete or (self.lines and s.name == 'said')


LANGUAGES = {l.file: l for l in (Language(e) for e in ET.parse(os.path.join(TEXTS, 'Languages.xml')).getroot())}
SOURCE = next(l.file for l in LANGUAGES.values() if l.name == 'Traditional Chinese')


# The attributes of the data files (medical.xml of the mod and of its integrations) whose Chinese text can go into a line. The
# others (Treat/Procedure/Salvage note, Ignore why) are only printed by the cwp_* commands.
DATA = {('Treat', 'then'), ('Bed', 'reason'), ('SurgeryRules', 'closelabel'), ('Open', 'label'), ('Do', 'label'), ('Never', 'label'),
        ('Operation', 'name'), ('Hold', 'why'), ('Avoid', 'why'), ('Watch', 'why'), ('Chronic', 'note')}


class Set:
    """One group of files: a name, the keys that belong in it, and which file each key is in."""

    def __init__(self, name, folder, prefix, title):
        self.name, self.folder, self.prefix, self.title = name, os.path.join(TEXTS, folder), prefix, title
        self.rows = {}  # key -> (template, place, values)

    def group(self, key):
        return 'Said' if self.name == 'said' else re.sub(r'\W', '', self.rows[key][1].split('/')[0])

    def path(self, group, language):
        return os.path.join(self.folder, f'{group}.{language}.xml')

    def files(self, language):
        end = f'.{language}.xml'
        names = sorted(f for f in os.listdir(self.folder) if f.endswith(end)) if os.path.isdir(self.folder) else []
        return [os.path.join(self.folder, f) for f in names if self.name == 'log' or f == 'Said' + end]

    def read(self, language):
        texts = {}
        for path in self.files(language):
            for e in ET.parse(path).getroot():
                if isinstance(e.tag, str) and e.tag.startswith(self.prefix):
                    texts[e.tag[len(self.prefix):]] = (e.text or '').replace('\\n', '\n')
        return texts

    def there(self):
        return [l for l in LANGUAGES if self.files(l)]


def key_of(words):
    """A literal's key: FNV-1a over its UTF-16 characters, as Phrase.Key and tools/inspect/Texts.cs make it."""
    h = 2166136261
    data = words.encode('utf-16-le')
    for b in data:
        h = ((h ^ b) * 16777619) & 0xffffffff
    return f'{h:08x}'


def data_rows():
    """The Chinese texts of the DATA attributes: (key, text, place)."""
    root = os.path.normpath(os.path.join(TEXTS, '..'))
    for folder, _, names in sorted(os.walk(root)):
        for name in sorted(names):
            if name.startswith('medical') and name.endswith('.xml'):
                path = os.path.join(folder, name)
                place = os.path.relpath(path, root).replace(os.sep, '/')
                for e in ET.parse(path).getroot().iter():
                    for tag, attribute in DATA:
                        text = e.get(attribute) if e.tag == tag else None
                        if text and IDEOGRAPH.search(text):
                            yield key_of(text), text, f'{place}:<{tag} {attribute}>'


def unescape(s):
    return re.sub(r'\\(.)', lambda m: {'t': '\t', 'n': '\n'}.get(m.group(1), m.group(1)), s)


def sets():
    """The two sets with the literals the list gives them; a text the crew says is in the first only."""
    said, log = Set('said', 'Lines', 'cwptext.', "the crew's lines"), Set('log', 'Log', 'cwplog.', "F3's problem and key lines")
    with open(LIST, encoding='utf-8') as f:
        for line in f:
            key, kinds, _area, place, template, values = line.rstrip('\n').split('\t')
            depth = dict((k.split(':')[0], int(k.split(':')[1])) for k in kinds.split(','))
            template = unescape(template)
            if TAG.fullmatch(template):  # a tag alone: searched for in logs, the same in every language
                continue
            row = (template, place, unescape(values))
            if 'say' in depth:
                said.rows[key] = row
            elif min(depth.get('problem', 99), depth.get('key', 99)) <= LOG_DEPTH:
                log.rows[key] = row
    for key, text, place in data_rows():
        said.rows.setdefault(key, (text, place, ''))
        log.rows.pop(key, None)
    return said, log


def simplified(text):
    """Traditional to Simplified Chinese: Windows's character map, the rest by the tables above; None on another system."""
    if not hasattr(ctypes, 'windll'):
        return None
    parts = TAG.split(text)
    if len(parts) > 1:  # a [CWP tag] inside stays as it is searched for
        tags = TAG.findall(text)
        return ''.join(simplified(p) + t if p else t for p, t in zip(parts, tags + ['']))
    buffer = ctypes.create_unicode_buffer(len(text) * 2 + 4)
    n = ctypes.windll.kernel32.LCMapStringEx('zh-CN', 0x02000000, text, len(text), buffer, len(buffer), None, None, 0)
    text = buffer[:n].translate(CHARS)
    for a, b in WORDS:
        text = text.replace(a, b)
    return text


def write(s, language, texts):
    """Writes a set's files of one language, and takes away those with nothing left in them."""
    groups = {}
    for key in s.rows:
        if key in texts:
            groups.setdefault(s.group(key), []).append(key)
    l = LANGUAGES[language]
    kept = '' if language == SOURCE else ' and keeps its texts'
    for group, keys in groups.items():
        out = ['<?xml version="1.0" encoding="utf-8"?>',
               f'<!-- 2.24.0: {s.title} written as Traditional Chinese literals in the code, by the source file they are in. The tag is a key made of the',
               f'     literal\'s own words; [0], [1]... are its values (any order, each may be left out). tools/texts.py writes this file{kept}. -->',
               f'<infotexts language="{l.name}" nowhitespace="{"true" if l.cjk else "false"}">']
        place = None
        for key in sorted(keys, key=lambda k: (s.rows[k][1].rsplit(':', 1)[0], k)):
            file = s.rows[key][1].rsplit(':', 1)[0]
            if file != place:
                place = file
                out.append(f'  <!-- {file} -->')
            text = escape(texts[key]).replace('\n', '\\n')
            out.append(f'  <{s.prefix}{key}>{text}</{s.prefix}{key}>')
        out.append('</infotexts>')
        os.makedirs(s.folder, exist_ok=True)
        with open(s.path(group, language), 'w', encoding='utf-8', newline='\n') as f:
            f.write('\n'.join(out) + '\n')
    for path in s.files(language):
        if os.path.basename(path).split('.')[0] not in groups:
            os.remove(path)


def register():
    """The files this script writes, in filelist.xml: a line for each that is there, none for one that is gone."""
    with open(FILELIST, encoding='utf-8') as f:
        text = f.read()
    lines = text.split('\n')
    mine = re.compile(r'<Text file="%ModDir%/Texts/(Lines/Said\.|Log/)')
    keep = [l for l in lines if not mine.search(l)]
    files = [f'  <Text file="%ModDir%/Texts/Lines/Said.{l}.xml" />' for l in LANGUAGES if os.path.exists(os.path.join(TEXTS, 'Lines', f'Said.{l}.xml'))]
    log = os.path.join(TEXTS, 'Log')
    if os.path.isdir(log):
        files += [f'  <Text file="%ModDir%/Texts/Log/{f}" />' for f in sorted(os.listdir(log)) if f.endswith('.xml')]
    end = next(i for i, l in enumerate(keep) if '</contentpackage>' in l)
    out = '\n'.join(keep[:end] + files + keep[end:])
    if out != text:
        with open(FILELIST, 'w', encoding='utf-8', newline='\n') as f:
            f.write(out)


def update(filled=None):
    filled = filled or {}
    for s in sets():
        write(s, SOURCE, {k: v[0] for k, v in s.rows.items()})
        for language, l in LANGUAGES.items():
            if language == SOURCE:
                continue
            old = s.read(language)
            texts = dict(old)
            texts.update((k, t) for k, t in filled.get(language, {}).items() if k in s.rows)
            if not texts and not l.complete:
                continue
            if language == 'SimplifiedChinese':
                for key, (template, _, _) in s.rows.items():
                    if key not in texts:
                        made = simplified(template)
                        if made is not None:
                            texts[key] = made
            write(s, language, texts)
            print(f'TEXTS {s.name} {language}: {sum(k in texts for k in s.rows)} of {len(s.rows)}, dropped {sum(k not in s.rows for k in old)}')
    register()
    return 0


def fill(language, path):
    if language not in LANGUAGES:
        print(f'no language "{language}" in Texts/Languages.xml (its file="..."): {", ".join(LANGUAGES)}')
        return 2
    texts = {}
    with open(path, encoding='utf-8') as f:
        for line in f:
            if '\t' in line:
                key, text = line.rstrip('\r\n').split('\t')[:2]
                texts[key] = unescape(text)
    known = {k for s in sets() for k in s.rows}
    for key in [k for k in texts if k not in known]:
        print(f'  {key} is no line of the code: left out')
        del texts[key]
    return update({language: texts})


def missing(language, which, everything):
    for s in sets():
        if which and s.name != which:
            continue
        have, english = {} if everything else s.read(language), s.read('English')
        for key, (template, place, values) in sorted(s.rows.items(), key=lambda r: (r[1][1], r[0])):
            if key not in have:
                print('\t'.join(x.replace('\\', '\\\\').replace('\n', '\\n').replace('\t', '\\t') for x in (key, template, place, values, english.get(key, ''))))
    return 0


def check(server):
    problems, counts = [], []
    for s in sets():
        source = s.read(SOURCE)
        lost = [k for k in s.rows if k not in source]
        stale = [] if server else [k for k in source if k not in s.rows]
        for key in lost[:20]:
            problems.append(f'{s.rows[key][1]}: "{s.rows[key][0][:60]}" is not in the {s.name} files')
        for key in stale[:20]:
            problems.append(f'{s.name} files: {s.prefix}{key} "{source[key][:60]}" is no longer in the code')
        if lost or stale:
            problems.append(f'{len(lost)} new, {len(stale)} gone ({s.name}): run tools\\inspect.ps1 texts, then python tools/texts.py update, missing English, translate, fill')
        counts.append(f'{s.name}={len(s.rows)}')
        for language, l in LANGUAGES.items():
            texts = s.read(language)
            if language == SOURCE or (not texts and not l.asked(s)):
                continue
            gap = [k for k in source if k not in texts]
            counts.append(f'{language}={len(texts)}' + (f'(-{len(gap)})' if gap else ''))
            if gap and l.asked(s):
                problems.append(f'{s.name} {language}: {len(gap)} text(s) missing: {", ".join(gap[:6])}')
            for key, text in texts.items():
                holes = set(HOLE.findall(text)) - set(HOLE.findall(source.get(key, '')))
                if key not in source:
                    problems.append(f'{s.name} {language}: {s.prefix}{key} has no source text')
                elif holes:
                    problems.append(f'{s.name} {language}: {s.prefix}{key} has {", ".join(sorted(holes))}, its source does not')
                elif not text.strip() or (not l.cjk and IDEOGRAPH.search(TAG.sub('', text))):
                    problems.append(f'{s.name} {language}: {s.prefix}{key} is empty or still Chinese: "{text[:40]}"')
    for p in problems[:40]:
        print('  ' + p)
    print(f'SAID {" ".join(counts)} problems={len(problems)}')
    return 1 if problems else 0


def packed_rows(folder, filelist, renamed=None):
    """The Text files of a filelist.xml's text: ({language: {tag: text}} as the game would read them, their paths, problems)."""
    texts, paths, problems = {}, [], []
    known, names = {l.name for l in LANGUAGES.values()}, {}
    for row in ET.fromstring(filelist).iter('Text'):
        path = row.get('file').replace('%ModDir%', folder)
        paths.append(os.path.normpath(path))
        path = (renamed or {}).get(os.path.normpath(path), path)
        try:
            root = ET.parse(path).getroot()
        except (OSError, ET.ParseError) as e:
            problems.append(f'{row.get("file")}: {e}')
            continue
        language = root.get('language')
        if root.tag != 'infotexts' or language not in known:
            problems.append(f'{row.get("file")}: <{root.tag} language="{language}"> is no language of Texts/Languages.xml')
            continue
        for e in root:
            if len(e) or e.attrib:
                problems.append(f'{row.get("file")}: <{e.tag}> has something inside or an attribute')
            # The game's identifiers don't tell capitals from small letters.
            elif (language, e.tag.lower()) in names:
                problems.append(f'{row.get("file")}: <{e.tag}> is in {names[language, e.tag.lower()]} already')
            else:
                names[language, e.tag.lower()] = row.get('file')
                texts.setdefault(language, {})[e.tag] = e.text or ''
    return texts, paths, problems


def pack(folder):
    """One text file per language in an installed copy of the mod; nothing is touched unless both sides say the same."""
    folder = os.path.abspath(folder)
    listed = os.path.join(folder, 'filelist.xml')
    if os.path.exists(FILELIST) and os.path.exists(listed) and os.path.samefile(listed, FILELIST):
        print('PACK refused: this is the repository, its texts stay split')
        return 2
    with open(listed, encoding='utf-8', newline='') as f:
        before = f.read()
    texts, paths, problems = packed_rows(folder, before)
    row = re.compile(r'[ \t]*<Text file="[^"]*"\s*/>\r?\n')
    if len(row.findall(before)) != len(paths):
        problems.append(f'filelist.xml: {len(paths)} Text entries, but {len(row.findall(before))} written as one line each')
    order = [l for l in LANGUAGES.values() if l.name in texts]
    made = {os.path.normpath(os.path.join(folder, 'Texts', f'{l.file}.xml')): l for l in order}
    if not problems and set(paths) == set(made):
        print(f'PACK nothing to do: one file for each of {len(made)} languages')
        return 0
    parts = {path: path + '.new' for path in made}
    try:
        if not problems:
            newline = '\r\n' if '\r\n' in before else '\n'
            rows = iter([''.join(f'  <Text file="%ModDir%/Texts/{l.file}.xml" />{newline}' for l in order)])
            after = row.sub(lambda m: next(rows, ''), before)
            for path, l in made.items():
                out = ['<?xml version="1.0" encoding="utf-8"?>',
                       f'<!-- All of CWP\'s texts in this language, put together at the install by tools/texts.py pack. The source has them in',
                       f'     several files (Texts/ in the repository): a change made here is lost at the next install. -->',
                       f'<infotexts language="{l.name}" nowhitespace="{"true" if l.cjk else "false"}">']
                out += [f'  <{tag}>{escape(text)}</{tag}>' for tag, text in texts[l.name].items()] + ['</infotexts>']
                with open(parts[path], 'w', encoding='utf-8', newline='\n') as f:
                    f.write('\n'.join(out) + '\n')
            # The other side, read from the disk through the new filelist.xml.
            again, _, problems = packed_rows(folder, after, parts)
            for l in order:
                old, new = texts[l.name], again.get(l.name, {})
                problems += [f'{l.name}: {tag} is not the same' for tag in old if new.get(tag) != old[tag]]
                if list(old) != list(new):
                    problems.append(f'{l.name}: {len(old)} tags became {len(new)}, or their order changed')
        if problems:
            for p in problems[:20]:
                print('  ' + p)
            print(f'PACK refused, nothing changed: problems={len(problems)}')
            return 1
        for path in paths:
            if path not in made:
                os.remove(path)
        for path, part in parts.items():
            os.replace(part, path)
        with open(listed, 'w', encoding='utf-8', newline='') as f:
            f.write(after)
    finally:
        for part in parts.values():
            if os.path.exists(part):
                os.remove(part)
    for place in sorted({os.path.dirname(p) for p in paths}, key=len, reverse=True):
        if os.path.isdir(place) and not os.listdir(place):
            os.rmdir(place)
    print(f'PACK {len(paths)} text files -> {len(made)}: ' + ' '.join(f'{l.file}={len(texts[l.name])}' for l in order) + ', every text the same')
    return 0


def main(argv):
    sys.stdout.reconfigure(encoding='utf-8')
    if argv[:1] == ['update']:
        return update()
    if argv[:1] == ['fill'] and len(argv) == 3:
        return fill(argv[1], argv[2])
    if argv[:1] == ['missing'] and len(argv) >= 2:
        return missing(argv[1], next((a for a in argv[2:] if a in ('said', 'log')), None), 'all' in argv[2:])
    if argv[:1] == ['check']:
        return check('--server' in argv)
    if argv[:1] == ['pack'] and len(argv) == 2:
        return pack(argv[1])
    print(__doc__)
    return 2


if __name__ == '__main__':
    sys.exit(main(sys.argv[1:]))
