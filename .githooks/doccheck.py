"""The pre-commit hook's document checks TEXTS, HISTORY and STEAM (2.22.10, SPEC-2.22.10 §3.13; K4). Imported by
.githooks/precommit.py, which selects them; Python 3.8+, standard library only (keep it free of newer syntax, as precommit.py).

Each check takes `get(path)`: the bytes of a file as the hook checks it (the staged text for a staged file, else the working
tree; None when the file does not exist), and returns (good, summary, details).

  TEXTS    the three languages of every text file have the same keys (Texts/*.xml, Texts/Lines/<Pkg>.<Lang>.xml,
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
"""
import os
import re
import subprocess
import xml.etree.ElementTree as ET

LANGS = ('English', 'TraditionalChinese', 'SimplifiedChinese')
TEXTS = 'CrewWorkPriorities/Texts/'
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


def check_texts(get):
    """TEXTS: key parity, placeholders, literal ids defined, defined ids used."""
    problems = []
    fams, unused, literal, fam_problems = _families(_text(get(FAMILIES)))
    files = [p for p in _tracked(TEXTS) if p.endswith('.xml')]
    groups = {}
    for p in files:
        m = re.match(r'^(.*?)(?:\.)?(' + '|'.join(LANGS) + r')\.xml$', p)
        if m:
            groups.setdefault(m.group(1), {})[m.group(2)] = p
    line_ids = {}
    for base, by_lang in sorted(groups.items()):
        missing = [l for l in LANGS if l not in by_lang]
        if missing:
            problems.append(f'{base}*: no {", ".join(missing)} file')
            continue
        keys = {}
        for lang in LANGS:
            data = get(by_lang[lang])
            k = _keys(data) if data is not None else None
            if k is None:
                problems.append(f'{by_lang[lang]}: does not parse')
                break
            keys[lang] = k
        else:
            union = set().union(*(set(k) for k in keys.values()))
            for lang in LANGS:
                gap = sorted(union - set(keys[lang]))
                if gap:
                    problems.append(f'{by_lang[lang]}: missing {len(gap)} key(s) the other languages have: {", ".join(gap[:4])}')
            for tag in sorted(t for t in union if t.startswith('cwpline.') and all(t in keys[l] for l in LANGS)):
                line_id = tag[len('cwpline.'):]
                line_ids.setdefault(line_id, base)
                if line_id in literal:
                    continue
                holes = {l: set(re.findall(r'\[[^\]\s]+\]', keys[l][tag])) for l in LANGS}
                for lang in LANGS[0::2]:
                    extra = sorted(holes[lang] - holes['TraditionalChinese'])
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
               f'families={len(fams)} unused={len(unused)} literal={len(literal)} problems={len(problems)}')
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
