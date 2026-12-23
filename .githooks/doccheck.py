"""The pre-commit hook's document checks TEXTS, HISTORY, STEAM (2.22.10, SPEC-2.22.10 §3.13; K4) and DIAGRAMS. Imported by
.githooks/precommit.py, which selects them; Python 3.8+, standard library only (keep it free of newer syntax, as precommit.py).

Each check takes `get(path)`: the bytes of a file as the hook checks it (the staged text for a staged file, else the working
tree; None when the file does not exist), and returns (good, summary, details).

  TEXTS    the complete languages of Texts/Languages.xml have the same keys in every text file (Texts/*.xml, Texts/Lines/<Pkg>.<Lang>.xml,
           Texts/Settings/<Name>.<Lang>.xml); a bot line's English and Simplified Chinese [placeholders] are among the
           Traditional Chinese ones (the code's own default text names the values it passes, so a placeholder only a
           translation has would be shown raw; a translation may leave one out), unless tools/texts-families.txt lists the
           id as "literal" (brackets that are text, such as a command's [n]); every literal line id the code
           asks for (Lines.Get("id"), Lines.GetIn(lang, "id"), Lines.Free(text, "id")) is defined; every defined line id is
           used: a string literal in the code, inside a family of tools/texts-families.txt, or listed there as unused with a
           reason (a listed id that is used or no longer defined is stale and fails); every WorkKind has its
           board.kind.<WorkKinds.Id> line.
  HISTORY  every "## [x]" section in docs/history/CHANGELOG-*.md (and .zh-TW) is the same text (newlines normalised, trailing
           blank lines dropped) as that section of CHANGELOG.md (.zh-TW.md) at the newest v* tag whose changelog still had it
           (Constitution Art. 13: a published section is moved, never rewritten); every version is once across CHANGELOG.md
           and docs/history/, per language.
  STEAM    workshop/description.bbcode and workshop/changenote.txt at most 7,800 UTF-8 bytes each (Steam's limit is 8,000;
           A-10.3), the description's [tags] balanced; CrewWorkPriorities/PreviewImage.png a PNG of at most 1 MiB (the game's
           own MaxThumbnailSize); workshop/github-about.txt a description of at most 350 characters and at most 20 valid
           topics. Ref R140 (the game's publish tab sets no length, MaxThumbnailSize, the tag ids), Ref R141 (Steam's 8,000).
  DIAGRAMS every docs/diagrams/<name>.mmd has its row in docs/images/diagrams.tsv (written by tools/render-diagrams.ps1)
           with the render key (SHA-256 over the hashes of the source, tools/diagrams/theme.json and the renderer, each
           text UTF-8 without a BOM, CRLF -> LF), the bytes and size of docs/images/<name>.png, which exists, and the
           Mermaid scale; every card docs/images/cards/<name>.png (tools/make-cards.ps1) is 1920x1080 and has its row in
           docs/images/cards/cards.tsv with the card key (the same inputs and make-cards.ps1); no row without its source or
           card; every picture story docs/images/scenes/<name>.png|gif (tools/make-scenes.py) has its row in
           docs/images/scenes/scenes.tsv with the key of what draws it, its bytes and its size (a PNG is 1920x1080); every
           PNG and GIF under docs/images is one, of at most 1 MiB (Workshop images and the README's). It compares hashes and
           never renders (no browser in a hook): a changed source, theme or tool is rendered again by hand and committed with
           its pictures.
"""
import hashlib
import os
import re
import struct
import subprocess
import xml.etree.ElementTree as ET

TEXTS = 'CrewWorkPriorities/Texts/'
LANGUAGES = TEXTS + 'Languages.xml'
SOURCE = 'TraditionalChinese'
CODE = 'CrewWorkPriorities/CSharp/'
FAMILIES = 'tools/texts-families.txt'
WORK_KEY = 'CrewWorkPriorities/CSharp/Shared/Domain/Scheduling/WorkKey.cs'
STEAM_BYTES = 7800
PREVIEW_BYTES = 1024 * 1024
ABOUT_CHARS = 350
ABOUT_TOPICS = 20
SECTION = re.compile(r'^## \[([^\]]+)\]', re.M)


def _text(data):
    return data.decode('utf-8-sig', 'replace') if data is not None else None


def _tracked(prefix):
    """Every tracked or staged path under prefix (git ls-files: the index)."""
    out = subprocess.run(['git', 'ls-files', '-z', '--', prefix], stdout=subprocess.PIPE).stdout
    return [p for p in out.decode('utf-8', 'replace').split('\0') if p]


def _keys(data):
    """{tag: text} of a text XML file, or None when it does not parse."""
    try:
        root = ET.fromstring(data)
    except ET.ParseError:
        return None
    return {el.tag: (el.text or '') for el in root}


# ---- TEXTS ----


def _families(text):
    """(family regexes, {unused id: reason}, {literal id: reason}, problems) of tools/texts-families.txt."""
    fams, unused, literal, problems = [], {}, {}, []
    for n, line in enumerate((text or '').splitlines(), 1):
        line = line.strip()
        if not line or line.startswith('#'):
            continue
        parts = line.split(None, 2)
        if len(parts) < 3 or parts[0] not in ('family', 'unused', 'literal'):
            problems.append(f'{FAMILIES}:{n}: "family <glob> <why>", "unused <id> <why>" or "literal <id> <why>" expected')
        elif parts[0] == 'family':
            fams.append((parts[1], re.compile('^' + re.escape(parts[1]).replace('\\*', '[^ ]*') + '$')))
        elif parts[0] == 'literal':
            literal[parts[1]] = parts[2]
        else:
            unused[parts[1]] = parts[2]
    return fams, unused, literal, problems


def _work_kind_ids(text):
    """Every WorkKind but None as WorkKinds.Id names it (2.22.10 recheck 3, r3b-1: the backlog line and the ordered ask say
    "board.kind." + WorkKinds.Id(kind)): the Id switch's own words, else the member in lower case. Returns (ids, problems):
    2.22.10 recheck 4 (r4a-5): a missing file, an enum or an Id switch the patterns no longer read is a problem, so the
    rule never turns itself off (or guesses ids) without saying so."""
    if not text:
        return [], [f'{WORK_KEY}: not found (moved or renamed?): the board.kind line rule cannot run; update WORK_KEY']
    enum = re.search(r'enum WorkKind\s*\{(.*?)\}', text, re.S)
    switch = re.search(r'string Id\(WorkKind kind\) => kind switch\s*\{(.*?)\};', text, re.S)
    problems = []
    if not enum:
        problems.append(f'{WORK_KEY}: "enum WorkKind {{ ... }}" not found: the board.kind line rule cannot read the kinds')
    if not switch:
        problems.append(f'{WORK_KEY}: "string Id(WorkKind kind) => kind switch {{ ... }};" not found: '
                        'the board.kind rule cannot read the ids')
    if problems:
        return [], problems
    named = dict(re.findall(r'WorkKind\.(\w+)\s*=>\s*"([^"]+)"', switch.group(1)))
    body = re.sub(r'//[^\n]*', '', enum.group(1))
    members = [m for m in re.findall(r'\b([A-Z]\w*)\s*(?:=\s*\d+\s*)?,', body) if m != 'None']
    if not members:
        return [], [f'{WORK_KEY}: enum WorkKind has no members the board.kind rule can read']
    return [named.get(m, m.lower()) for m in members], []


def check_texts(get, strict=True):
    """TEXTS: key parity, placeholders, literal ids defined, defined ids used. Not strict (a commit): what a language with
    complete="lines" lacks is only counted; the release gate asks for it."""
    problems = []
    fams, unused, literal, fam_problems = _families(_text(get(FAMILIES)))
    # 2.24.0: the languages are the rows of Texts/Languages.xml. A complete one has every text; one with complete="lines" all but
    # the console's (Texts/Log); of another one the missing texts are only counted (its players read English). What is there is
    # held to the same rules.
    table = ET.fromstring(_text(get(LANGUAGES))).findall('language')
    langs = [e.get('file') for e in table if e.get('complete') == 'true']
    partial = [e.get('file') for e in table if e.get('complete') != 'true']
    lines_only = {e.get('file') for e in table if e.get('complete') == 'lines'}
    lacking = {l: [0, 0] for l in partial}
    files = [p for p in _tracked(TEXTS) if p.endswith('.xml') and p != LANGUAGES]
    groups = {}
    for p in files:
        m = re.match(r'^(.*?)(?:\.)?(' + '|'.join(langs + partial) + r')\.xml$', p)
        if m:
            groups.setdefault(m.group(1), {})[m.group(2)] = p
        else:
            problems.append(f'{p}: no language of {LANGUAGES} is called that')
    line_ids = {}
    for base, by_lang in sorted(groups.items()):
        missing = [l for l in langs if l not in by_lang]
        if missing:
            problems.append(f'{base}*: no {", ".join(missing)} file')
            continue
        keys = {}
        for lang in langs:
            data = get(by_lang[lang])
            k = _keys(data) if data is not None else None
            if k is None:
                problems.append(f'{by_lang[lang]}: does not parse')
                break
            keys[lang] = k
        else:
            union = set().union(*(set(k) for k in keys.values()))
            for lang in partial:
                k = _keys(get(by_lang[lang])) if lang in by_lang else {}
                if k is None:
                    problems.append(f'{by_lang[lang]}: does not parse')
                    continue
                gap = sorted(union - set(k))
                console = '/Texts/Log/' in base
                lacking[lang][console] += len(gap)
                if gap and strict and not console and lang in lines_only:
                    problems.append(f'{base}.{lang}.xml: missing {len(gap)} key(s) the other languages have: {", ".join(gap[:4])}')
                extra = sorted(set(k) - union)
                if extra:
                    problems.append(f'{by_lang[lang]}: {len(extra)} key(s) no other language has: {", ".join(extra[:4])}')
                for tag in sorted(set(k) & union):
                    own, theirs = set(re.findall(r'\[[^\]\s]+\]', k[tag])), set(re.findall(r'\[[^\]\s]+\]', keys[SOURCE].get(tag, '')))
                    if tag.startswith(('cwpline.', 'cwptext.')) and tag[len('cwpline.'):] not in literal and own - theirs:
                        problems.append(f'{by_lang[lang]}: <{tag}> has [placeholders] the source does not: {", ".join(sorted(own - theirs))}')
            for lang in langs:
                gap = sorted(union - set(keys[lang]))
                if gap:
                    problems.append(f'{by_lang[lang]}: missing {len(gap)} key(s) the other languages have: {", ".join(gap[:4])}')
            for tag in sorted(t for t in union if t.startswith('cwpline.') and all(t in keys[l] for l in langs)):
                line_id = tag[len('cwpline.'):]
                line_ids.setdefault(line_id, base)
                if line_id in literal:
                    continue
                holes = {l: set(re.findall(r'\[[^\]\s]+\]', keys[l][tag])) for l in langs}
                for lang in langs:
                    extra = sorted(holes[lang] - holes[SOURCE])
                    if extra:
                        problems.append(f'{by_lang[lang]}: <{tag}> has [placeholders] the Traditional Chinese text (the '
                                        f'code\'s default) does not: {", ".join(extra)}; they would show raw')
    code = []
    for p in _tracked(CODE):
        if p.endswith('.cs'):
            t = _text(get(p))
            if t is not None:
                code.append((p, t))
    literals = set()
    asked = {}
    for p, t in code:
        literals.update(re.findall(r'"([^"\s\\]+)"', t))
        for rx in (r'Lines\.Get\(\s*"([^"]+)"', r'Lines\.(?:GetIn|Free)\([^,()]*(?:\([^()]*\))?[^,()]*,\s*"([^"]+)"'):
            for i in re.findall(rx, t):
                if not i.endswith('.'):
                    asked.setdefault(i, p)
    problems += [f'{p}: Lines id "{i}" is not defined in Texts/Lines' for i, p in sorted(asked.items()) if i not in line_ids]
    kind_ids, kind_problems = _work_kind_ids(dict(code).get(WORK_KEY))
    problems += kind_problems
    problems += [f'{WORK_KEY}: board kind "{k}" has no line board.kind.{k} (spoken as "board.kind." + WorkKinds.Id)'
                 for k in kind_ids if 'board.kind.' + k not in line_ids]
    problems += fam_problems
    problems += [f'{FAMILIES}: literal "{i}" is not defined any more: remove the line' for i in sorted(literal) if i not in line_ids]
    for i in sorted(line_ids):
        used = i in literals or any(rx.match(i) for _, rx in fams)
        if i in unused and used:
            problems.append(f'{FAMILIES}: "{i}" is listed as unused but the code uses it: remove the line')
        elif not used and i not in unused:
            problems.append(f'{line_ids[i]}*: line id "{i}" is used nowhere (no literal, no family in {FAMILIES}); '
                            'delete it or list it there with a reason')
    problems += [f'{FAMILIES}: unused "{i}" is not defined any more: remove the line' for i in sorted(unused) if i not in line_ids]
    summary = (f'TEXTS files={len(files)} groups={len(groups)} line_ids={len(line_ids)} asked={len(asked)} '
               f'families={len(fams)} unused={len(unused)} literal={len(literal)}'
               + ''.join(f' {l} lacks {n}' + (f' (and {c} of the console)' if c else '') for l, (n, c) in lacking.items()) + f' problems={len(problems)}')
    return not problems, summary, problems


# ---- HISTORY ----


def _sections(text):
    """[(version, section text)] of a changelog: each from its "## [" line to the next, newlines normalised."""
    text = (text or '').replace('\r\n', '\n')
    marks = [(m.start(), m.group(1)) for m in SECTION.finditer(text)]
    out = []
    for i, (start, version) in enumerate(marks):
        end = marks[i + 1][0] if i + 1 < len(marks) else len(text)
        out.append((version, text[start:end].rstrip('\n') + '\n'))
    return out


def _tags():
    """The v* tags, newest first (by version)."""
    out = subprocess.run(['git', 'tag', '--list', 'v*', '--sort=-v:refname'], stdout=subprocess.PIPE).stdout
    return [t for t in out.decode('utf-8', 'replace').split() if t]


def _at(rev, path, cache):
    key = (rev, path)
    if key not in cache:
        p = subprocess.run(['git', 'show', f'{rev}:{path}'], stdout=subprocess.PIPE, stderr=subprocess.DEVNULL)
        cache[key] = dict(_sections(p.stdout.decode('utf-8-sig', 'replace'))) if p.returncode == 0 else {}
    return cache[key]


def check_history(get):
    """HISTORY: moved sections verbatim against the newest tag that still had them; each version once per language; every
    version of the newest tag's changelog still somewhere (CHANGELOG or docs/history), and a published section still in the
    changelog unchanged against that tag (2.22.10 review docs-8)."""
    problems, moved, cache = [], 0, {}
    tags = _tags()
    for lang, top in (('en', 'CHANGELOG.md'), ('zh-TW', 'CHANGELOG.zh-TW.md')):
        seen = {}
        newest = _at(tags[0], top, cache) if tags else {}
        for version, body in _sections(_text(get(top))):
            seen.setdefault(version, []).append(top)
            if version in newest and newest[version] != body:
                problems.append(f'{top}: [{version}] differs from {top} at {tags[0]} (a published section is never '
                                'rewritten; a correction is a new entry)')
        suffix = '.zh-TW.md' if lang == 'zh-TW' else '.md'
        for path in sorted(p for p in _tracked('docs/history/') if re.match(r'^docs/history/CHANGELOG-[^/]+$', p)):
            if (lang == 'zh-TW') != path.endswith('.zh-TW.md') or not path.endswith(suffix):
                continue
            for version, body in _sections(_text(get(path))):
                seen.setdefault(version, []).append(path)
                moved += 1
                source = next((t for t in tags if version in _at(t, top, cache)), None)
                if source is None:
                    problems.append(f'{path}: [{version}] is in no tagged {top} (a moved section must come from a release)')
                elif _at(source, top, cache)[version] != body:
                    problems.append(f'{path}: [{version}] differs from {top} at {source} (move published sections verbatim; '
                                    'a correction is a new entry)')
        problems += [f'[{v}] appears {len(w)} times in the {lang} changelogs: {", ".join(w)}' for v, w in sorted(seen.items()) if len(w) > 1]
        problems += [f'[{v}] of {top} at {tags[0]} is in neither {top} nor docs/history (a published section is moved, '
                     'never dropped)' for v in sorted(newest) if v not in seen]
    return not problems, f'HISTORY moved_sections={moved} tags={len(tags)} problems={len(problems)}', problems


# ---- STEAM ----


def _bbcode_balance(text):
    """Problems of the [tag]...[/tag] nesting ([*] needs no close)."""
    stack, problems = [], []
    for m in re.finditer(r'\[(/?)([a-z0-9]+)(?:=[^\]]*)?\]', text):
        closing, tag = m.group(1) == '/', m.group(2)
        if tag == '*':
            continue
        if not closing:
            stack.append(tag)
        elif not stack or stack[-1] != tag:
            problems.append(f'[/{tag}] at offset {m.start()} closes {("[" + stack[-1] + "]") if stack else "nothing"}')
            if tag in stack:
                while stack and stack.pop() != tag:
                    pass
        else:
            stack.pop()
    problems += [f'[{t}] is never closed' for t in stack]
    return problems


def check_steam(get):
    """STEAM: the Workshop texts within Steam's limit, the preview within the game's, the GitHub about file within GitHub's."""
    problems, parts = [], []
    for path in ('workshop/description.bbcode', 'workshop/changenote.txt'):
        data = get(path)
        if data is None:
            problems.append(f'{path} is missing')
            continue
        size = len(data.decode('utf-8-sig', 'replace').encode('utf-8'))
        parts.append(f'{path.split("/")[-1]} {size} B')
        if size > STEAM_BYTES:
            problems.append(f'{path}: {size} UTF-8 bytes, over {STEAM_BYTES} (Steam takes 8,000)')
        if path.endswith('.bbcode'):
            problems += [f'{path}: {p}' for p in _bbcode_balance(_text(data))]
    png = get('CrewWorkPriorities/PreviewImage.png')
    if png is None:
        problems.append('CrewWorkPriorities/PreviewImage.png is missing')
    else:
        parts.append(f'PreviewImage.png {len(png)} B')
        if not png.startswith(b'\x89PNG\r\n\x1a\n'):
            problems.append('CrewWorkPriorities/PreviewImage.png is not a PNG')
        if len(png) > PREVIEW_BYTES:
            problems.append(f'CrewWorkPriorities/PreviewImage.png: {len(png)} bytes, over 1 MiB (the game refuses it)')
    gif = get('workshop/preview.gif')
    if gif is not None:
        parts.append(f'preview.gif {len(gif)} B')
        if not gif.startswith(b'GIF89a'):
            problems.append('workshop/preview.gif is not a GIF')
        if len(gif) > PREVIEW_BYTES:
            problems.append(f'workshop/preview.gif: {len(gif)} bytes, over 1 MiB (the game refuses it)')
    about = _text(get('workshop/github-about.txt'))
    if about is None:
        problems.append('workshop/github-about.txt is missing')
    else:
        fields = dict(re.findall(r'^(description|topics):[ \t]*(.*)$', about, re.M))
        desc, topics = fields.get('description', '').strip(), [t.strip() for t in fields.get('topics', '').split(',') if t.strip()]
        parts.append(f'github-about {len(desc)} chars, {len(topics)} topics')
        if not desc:
            problems.append('workshop/github-about.txt: no "description:" line')
        elif len(desc) > ABOUT_CHARS:
            problems.append(f'workshop/github-about.txt: description {len(desc)} characters, over {ABOUT_CHARS}')
        if not topics or len(topics) > ABOUT_TOPICS:
            problems.append(f'workshop/github-about.txt: {len(topics)} topics (1 to {ABOUT_TOPICS})')
        problems += [f'workshop/github-about.txt: topic "{t}" is not lower-case letters, digits and hyphens (at most 50)'
                     for t in topics if not re.match(r'^[a-z0-9][a-z0-9-]{0,49}$', t)]
    return not problems, 'STEAM ' + ', '.join(parts) + f' problems={len(problems)}', problems


# ---- DIAGRAMS ----

DIAGRAM_SOURCES = 'docs/diagrams/'
IMAGES = 'docs/images/'
DIAGRAM_MANIFEST = 'docs/images/diagrams.tsv'
CARDS = 'docs/images/cards/'
CARD_MANIFEST = 'docs/images/cards/cards.tsv'
CARD_SIZE = (1920, 1080)
IMAGE_BYTES = 1024 * 1024
DIAGRAM_THEME = 'tools/diagrams/theme.json'
RENDERER = 'tools/render-diagrams.ps1'
CARD_MAKER = 'tools/make-cards.ps1'
SCENES = 'docs/images/scenes/'
SCENE_MANIFEST = 'docs/images/scenes/scenes.tsv'
# What the picture stories are drawn from, in the order tools/make-scenes.py hashes it (its SOURCES).
SCENE_SOURCES = ('tools/make-scenes.py', 'tools/drawing.py', 'tools/scenes/replay.tsv', 'tools/replay/boats/played.tsv')


def source_hash(data):
    """The diagram source's hash as tools/render-diagrams.ps1 writes it: SHA-256 of the UTF-8 text without a BOM, CRLF -> LF."""
    return hashlib.sha256(data.decode('utf-8-sig', 'replace').replace('\r\n', '\n').encode('utf-8')).hexdigest()


def _key(datas):
    """The render or card key as the two tools write it: SHA-256 of the inputs' source_hash hex digests, each followed by LF
    (an input that does not exist counts as empty text)."""
    return hashlib.sha256(''.join(source_hash(d or b'') + '\n' for d in datas).encode('ascii')).hexdigest()


def _png_size(data):
    """(width, height) from a PNG's IHDR chunk, or None when data is not a PNG."""
    if data is None or len(data) < 24 or not data.startswith(b'\x89PNG\r\n\x1a\n') or data[12:16] != b'IHDR':
        return None
    return struct.unpack('>II', data[16:24])


def _image_size(path, data):
    """(width, height) of a PNG or, for a .gif path, a GIF; None when data is not one."""
    if not path.lower().endswith('.gif'):
        return _png_size(data)
    return struct.unpack('<HH', data[6:10]) if data is not None and len(data) > 10 and data[:4] == b'GIF8' else None


def _manifest(get, path, problems, scale=False):
    """{name: (sha256, bytes, 'WxH')} of a tab-separated manifest (diagrams.tsv has a fifth column, the Mermaid scale); a
    malformed row is a problem."""
    rows = {}
    for n, line in enumerate((_text(get(path)) or '').splitlines(), 1):
        if not line.strip() or line.lstrip().startswith('#'):
            continue
        cols = line.split('\t')
        if (len(cols) != (5 if scale else 4) or not re.match(r'^[0-9a-f]{64}$', cols[1]) or not cols[2].isdigit()
                or not re.match(r'^\d+x\d+$', cols[3]) or (scale and not re.match(r'^\d+(\.\d+)?$', cols[4]))):
            problems.append(f'{path}:{n}: expected name<TAB>sha256<TAB>bytes<TAB>WxH' + ('<TAB>scale' if scale else ''))
            continue
        if cols[0] in rows:
            problems.append(f'{path}:{n}: {cols[0]} is listed twice')
        rows[cols[0]] = (cols[1], int(cols[2]), cols[3])
    return rows


def check_diagrams(get):
    """DIAGRAMS: every docs/diagrams/<name>.mmd rendered and committed with its PNG (docs/images/diagrams.tsv has its row,
    the source's hash, the PNG's bytes and size); every card in docs/images/cards made from the current source
    (cards.tsv) and 1920x1080; every picture story the one its row in scenes.tsv says, drawn by the current tools; every
    PNG and GIF under docs/images one of at most 1 MiB. Compares hashes only, never renders."""
    problems = []
    sources = {p[len(DIAGRAM_SOURCES):-4]: p for p in _tracked(DIAGRAM_SOURCES)
               if p.endswith('.mmd') and '/' not in p[len(DIAGRAM_SOURCES):]}
    images = [p for p in _tracked(IMAGES) if p.lower().endswith(('.png', '.gif'))]
    rows = _manifest(get, DIAGRAM_MANIFEST, problems, scale=True) if (sources or get(DIAGRAM_MANIFEST) is not None) else {}
    theme, renderer, maker = get(DIAGRAM_THEME), get(RENDERER), get(CARD_MAKER)
    if sources and get(DIAGRAM_MANIFEST) is None:
        problems.append(f'{DIAGRAM_MANIFEST} is missing: run tools/render-diagrams.ps1 and commit what it writes')
    rerender = 'powershell.exe -NoProfile -File tools\\render-diagrams.ps1 -Only '
    current = {}
    for name in sorted(sources):
        src = get(sources[name])
        if src is None:
            continue
        sha = _key([src, theme, renderer])
        current[name] = _key([src, theme, renderer, maker])
        png_path = f'{IMAGES}{name}.png'
        row = rows.get(name)
        if row is None:
            problems.append(f'{sources[name]}: not in {DIAGRAM_MANIFEST}: never rendered ({rerender}{name})')
            continue
        if row[0] != sha:
            problems.append(f'{sources[name]}: it, {DIAGRAM_THEME} or {RENDERER} changed since its PNG was rendered '
                            f'({rerender}{name}, commit the PNG and the manifest)')
        png = get(png_path)
        if png is None:
            problems.append(f'{png_path} is missing ({rerender}{name})')
            continue
        size = _png_size(png)
        if size is None:
            continue  # reported below with every image
        if len(png) != row[1] or '%dx%d' % size != row[2]:
            problems.append(f'{png_path}: {len(png)} bytes {size[0]}x{size[1]}, the manifest says {row[1]} bytes {row[2]} '
                            f'(the PNG is not the one rendered with this manifest: {rerender}{name})')
    problems += [f'{DIAGRAM_MANIFEST}: {name} has no docs/diagrams/{name}.mmd (render again to drop the row)'
                 for name in sorted(rows) if name not in sources]
    cards = {p[len(CARDS):-4]: p for p in images if p.startswith(CARDS) and '/' not in p[len(CARDS):]}
    card_rows = _manifest(get, CARD_MANIFEST, problems) if (cards or get(CARD_MANIFEST) is not None) else {}
    remake = 'powershell.exe -NoProfile -File tools\\make-cards.ps1 -Only '
    for name in sorted(cards):
        row = card_rows.get(name)
        if row is None:
            problems.append(f'{cards[name]}: not in {CARD_MANIFEST} (made by hand? {remake}{name})')
        elif name not in current:
            problems.append(f'{cards[name]}: no docs/diagrams/{name}.mmd (delete the card, or add the source back)')
        elif row[0] != current[name]:
            problems.append(f'{cards[name]}: made from an older docs/diagrams/{name}.mmd, theme or tool ({remake}{name})')
        size = _png_size(get(cards[name]))
        if size is not None and size != CARD_SIZE:
            problems.append(f'{cards[name]}: {size[0]}x{size[1]}, a card is {CARD_SIZE[0]}x{CARD_SIZE[1]}')
    problems += [f'{CARD_MANIFEST}: {name} has no card PNG (make it again to drop the row)' for name in sorted(card_rows) if name not in cards]
    scenes = {p[len(SCENES):]: p for p in images if p.startswith(SCENES)}
    scene_rows = _manifest(get, SCENE_MANIFEST, problems) if (scenes or get(SCENE_MANIFEST) is not None) else {}
    drawn = _key([get(p) for p in SCENE_SOURCES])
    for name in sorted(scenes):
        row, data, again = scene_rows.get(name), get(scenes[name]), f'python tools/make-scenes.py {name[:-4]}'
        size = _image_size(name, data)
        if data is None or size is None:
            continue  # deleted, or reported below with every image
        if row is None:
            problems.append(f'{scenes[name]}: not in {SCENE_MANIFEST} (made by hand? {again})')
        elif row[0] != drawn:
            problems.append(f'{scenes[name]}: {", ".join(SCENE_SOURCES)}: one of them changed since it was drawn ({again})')
        elif (len(data), '%dx%d' % size) != row[1:]:
            problems.append(f'{scenes[name]}: {len(data)} bytes {size[0]}x{size[1]}, the manifest says {row[1]} bytes {row[2]} ({again})')
        if name.endswith('.png') and size != CARD_SIZE:
            problems.append(f'{scenes[name]}: {size[0]}x{size[1]}, a gallery picture is {CARD_SIZE[0]}x{CARD_SIZE[1]}')
    problems += [f'{SCENE_MANIFEST}: {name} has no picture (make them again to drop the row)' for name in sorted(scene_rows) if name not in scenes]
    total = 0
    for path in images:
        data = get(path)
        if data is None:
            continue
        total += len(data)
        if _image_size(path, data) is None:
            problems.append(f'{path} is not a ' + ('GIF' if path.lower().endswith('.gif') else 'PNG'))
        if len(data) > IMAGE_BYTES:
            problems.append(f'{path}: {len(data)} bytes, over 1 MiB (Steam and the game refuse larger images)')
    return (not problems, f'DIAGRAMS sources={len(sources)} rendered={len([n for n in sources if n in rows])} cards={len(cards)} '
            f'scenes={len(scenes)} images={len(images)} ({total // 1024} KiB) problems={len(problems)}', problems)
