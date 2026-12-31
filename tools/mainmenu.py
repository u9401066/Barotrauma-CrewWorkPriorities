"""The settings the main menu shows (2.25.0 S1), made from the schema; imported by docgen.py, never run alone.

CWP's code doesn't run in the main menu, but LuaCs lists the settings a package declares there (Settings > Mod Settings).
`inspect.ps1 docs [-Check]` writes or compares:

  CrewWorkPriorities/Config/MainMenu.xml            the declared settings, named by ModConfig.xml's <Config>
  CrewWorkPriorities/Texts/MainMenu/MainMenu.<Lang>.xml   their names and tooltips under the tokens LuaCs asks for,
                                                    `<encoded package name>.<setting>.DisplayName` (`.Tooltip`, `.<choice>.DisplayName`,
                                                    `.Category.<id>.DisplayName`), from Texts/Settings/Labels.<Lang>.xml, one per
                                                    language that has a Labels file

It also checks that CrewWorkPriorities/ModConfig.xml names every folder of the mod that has code: with that file in place LuaCs
runs only what it names.

Declared: the settings a player changes most, SHOWN below and at most MOST of them: vanilla builds the page of the first mod in
its list every time the main menu's Settings open, and LuaCs reads its file once per setting. The first row (NOTE) is no
setting: it says where the full window is. Free text and word lists can't be declared (LuaCs has one narrow text box). The
order is the settings window's: tab, then section. The value is the shipped one (priorities.xml, else the code's
default); App/Settings/MainMenuStore.cs carries the player's changes into settings.xml, and `cwp_board check` compares these
values with the ones the running game ships. LuaCs's format: docs/REFERENCES.md R262.
"""
import math
import os
import re
import xml.etree.ElementTree as ET
from xml.sax.saxutils import escape, quoteattr

CONFIG = 'CrewWorkPriorities/Config/MainMenu.xml'
TEXTS = 'CrewWorkPriorities/Texts/MainMenu/MainMenu.{}.xml'
SETTINGS_TEXTS = ('CrewWorkPriorities', 'Texts', 'Settings')
# The published long title (Workshop page): a copy uploaded under it is a package of that name, and LuaCs asks for its texts by it.
ALSO_NAMED = ('Crew Work Priorities — coordinated AI crew｜會分工的 AI 船員',)
MOST = 100
# The first row: its name, and the one choice it has (MainMenuStore.Note: never read as a setting).
NOTE, NOTE_VALUE = 'fullmenu', 'where'
# What the main menu shows: the "Your call" tab whole, and of the others what a player would know by name.
WHOLE_TABS = {'choices'}
SHOWN = """
enabled
minds.refuse minds.orders minds.lines teamwork.enabled teamwork.stretcher partners.medic partners.spotter partners.asks
awareness.enabled boardfixes.idlewalk
shipfixes.ascend shipfixes.pressuredoors shipfixes.powerfeed incidentfixes.recovery reactorfuel.enabled weldreach.enabled
sealguard.enabled firesafety.enabled meltdown.enabled hazards.enabled upkeep.enabled outsiderescue.enabled doorways.closebehind
doorways.idlespread selfrescue.cutdoors selfrescue.cutwalls
surgery.enabled surgery.operate surgery.players surgery.outsiders medical.craft medical.safeblood bloodbank.enabled
bloodbank.players bloodbank.passengers husks.enabled husks.craft husks.prevent buddyaid.enabled buddyaid.players passengers.care
passengers.dwellers rounds.enabled resuscitation.cpr carefixes.clinic
sidearm.enabled sidearm.peace sidearm.guards armory.enabled closecombat.enabled closecombat.discipline closecombat.warn
battledoors.enabled kills.enabled gunnery.watch gunnery.callouts ammostock.enabled incidentfixes.salvage
incidentfixes.salvagewrecks
escort.enabled escort.collect escort.mine escort.reinforce mining.enabled departure.enabled departure.recall empties.enabled
storage.enabled tidy.enabled floorsweep.enabled refuel.enabled helm.enabled lending.askplayers homefixes.requests
homefixes.cleaning homefixes.stationdefence homefixes.stationhands homefixes.stock homefixes.craft homefixes.deconbin
homefixes.summary homefixes.outposthands stockfixes.bulkhaul stockfixes.assign stockfixes.seakeep
speech.enabled speech.perplayer runtimefixes.logfile runtimefixes.settingsmenu
safetyfixes.backups
""".split()
MADE = 'Made by tools/inspect.ps1 docs (tools/mainmenu.py) from the settings schema. Do not edit by hand.'


def _number(text):
    """The number a schema or XML value holds, or None."""
    try:
        f = float(text)
    except (TypeError, ValueError):
        return None
    return f if math.isfinite(f) else None


def _show(f):
    """A number as the file writes it."""
    return str(int(f)) if f == int(f) else repr(round(f, 6))


def _encode(name):
    """XmlConvert.EncodeLocalName, for the characters a package name has here."""
    return ''.join(c if re.match('[A-Za-z0-9_.\\-\u4e00-\u9fa5]', c) else f'_x{ord(c):04X}_' for c in name)


def _step(lo, hi, value, whole):
    """The settings window's step (SettingsWindow.Rows.cs AddNumber, Step): the range / 100 rounded to 1, 2, 5; a count by 1."""
    raw = (hi - lo) / 100.0
    power = 10 ** math.floor(math.log10(raw))
    m = raw / power
    step = (1 if m < 1.5 else 2 if m < 3.5 else 5 if m < 7.5 else 10) * power
    counts = all(f == int(f) for f in (lo, hi, value)) and hi - lo >= 3
    return max(1.0, round(step)) if whole else max(1.0, step) if counts else step


def _shipped(repo):
    """key -> the value priorities.xml ships (a section's last element, as SettingsService reads it)."""
    root = ET.parse(os.path.join(repo, 'CrewWorkPriorities', 'priorities.xml')).getroot()
    out = {a.lower(): v for a, v in root.attrib.items()}
    last = {el.tag.lower(): el for el in root}
    for tag, el in last.items():
        out.update({f'{tag}.{a.lower()}': v for a, v in el.attrib.items()})
    return out


def _setting(r, raw):
    """(the <Setting> element without its indent, the shown default, the range words or None), or None when it isn't declared."""
    lo, hi = _number(r['min']), _number(r['max'])
    head = f'<Setting Name={quoteattr(r["key"])}'
    tail = ' AllowChangesWhileExecuting="false"'
    if r['type'] == 'bool':
        value = (raw or r['default']).strip().lower()
        if value not in ('true', 'false'):
            value = r['default']
        return f'{head} Type="bool" Value="{value}"{tail} />', value, None
    if r['type'] == 'choice':
        words = r['choices'].split(',')
        value = (raw or r['default']).strip().lower()
        value = value if value in words else r['default']
        body = ''.join(f'<Value Value={quoteattr(w)} />' for w in words)
        return f'{head} Type="listString" Value={quoteattr(value)}{tail}><Values>{body}</Values></Setting>', value, None
    if r['type'] not in ('int', 'float'):
        return None
    value = _number(raw)
    value = _number(r['default']) if value is None else value
    if value is None:
        return None
    if hi is not None:
        value = min(value, hi)
    if lo is not None:
        value = max(value, lo)
    whole = r['type'] == 'int'
    shown = str(int(value)) if whole else _show(value)
    # A slider needs both ends; a whole number whose shipped value isn't on the slider's steps (3000 of 0-1000000) is typed.
    step = None if lo is None or hi is None or hi <= lo else _step(lo, hi, value, whole)
    if step is None or whole and (value - lo) % step:
        return f'{head} Type="{r["type"]}" Value="{shown}"{tail} />', shown, (lo, hi) if lo is not None or hi is not None else None
    steps = max(2, int(round((hi - lo) / step)) + 1)
    kind = 'rangeInt' if whole else 'rangeFloat'
    return f'{head} Type="{kind}" Value="{shown}" Min="{_show(lo)}" Max="{_show(hi)}" Steps="{steps}"{tail} />', shown, (lo, hi)


def _undeclared(repo):
    """Problems: code of the mod that ModConfig.xml doesn't name (LuaCs runs only what it names)."""
    mod = os.path.join(repo, 'CrewWorkPriorities')
    root = ET.parse(os.path.join(mod, 'ModConfig.xml')).getroot()
    named = [(el.tag, (el.get('Folder') or el.get('File') or '').replace('%ModDir%/', '')) for el in root]
    problems = []
    if [f for t, f in named if t == 'Config'] != [CONFIG.split('/', 1)[1]]:
        problems.append(f'CrewWorkPriorities/ModConfig.xml: its one <Config> must name {CONFIG}')
    for folder, _, files in os.walk(mod):
        rel = os.path.relpath(folder, mod).replace(os.sep, '/')
        for ext, tag in (('.cs', 'Assembly'), ('.dll', 'Assembly'), ('.lua', 'Lua')):
            if any(f.endswith(ext) for f in files) and not any(t == tag and (rel + '/').startswith(f + '/') for t, f in named):
                problems.append(f'CrewWorkPriorities/ModConfig.xml: no <{tag}> names {rel}, so LuaCs would not run its {ext} files')
    return problems


def outputs(repo, tabs, rows, layout):
    """[(path, text)] of the declared settings and their texts in every language of Texts/Settings, and the problems."""
    problems = _undeclared(repo)
    name = ET.parse(os.path.join(repo, 'CrewWorkPriorities', 'filelist.xml')).getroot().get('name', '')
    packages = [_encode(n.strip()) for n in (name, *ALSO_NAMED)]
    shipped = _shipped(repo)
    groups = {}  # (tab, section) -> its rows, sections in the order of their first row
    for r in rows:
        tab = layout.tab(r, layout.kind(r))
        if tab not in WHOLE_TABS and r['key'] not in SHOWN:
            continue
        made = _setting(r, shipped.get(r['key']))
        if made:
            groups.setdefault((tab, r['section']), []).append((r, *made))
        elif r['type'] in ('int', 'float'):
            problems.append(f'{CONFIG}: {r["key"]} has no literal default and priorities.xml ships none')
    count = sum(len(g) for g in groups.values())
    declared = {r['key'] for g in groups.values() for r, *_ in g}
    problems += [f'tools/mainmenu.py SHOWN: {k} is no setting the main menu can show' for k in SHOWN if k not in declared]
    if count > MOST:
        problems.append(f'{CONFIG}: {count} settings, at most {MOST} (tools/mainmenu.py SHOWN)')
    order = sorted(groups, key=lambda g: tabs.index(g[0]))  # stable: the sections keep their order within a tab
    config = ['<?xml version="1.0" encoding="utf-8"?>\n', f'<!-- {MADE}\n',
              '     What the main menu (Settings > Mod Settings) shows of CWP; see App/Settings/MainMenuStore.cs. -->\n',
              '<Configuration>\n  <Settings>\n', f'    <Category Name="{NOTE}">\n',
              f'      <Setting Name="{NOTE}" Type="listString" Value="{NOTE_VALUE}" AllowChangesWhileExecuting="false">'
              f'<Values><Value Value="{NOTE_VALUE}" /></Values></Setting>\n', '    </Category>\n']
    for tab, section in order:
        config.append(f'    <Category Name="{tab}.{section or "root"}">\n')
        config += [f'      {xml}\n' for _, xml, _, _ in groups[(tab, section)]]
        config.append('    </Category>\n')
    config.append('  </Settings>\n</Configuration>\n')
    out = [(CONFIG, ''.join(config))]
    folder = os.path.join(repo, *SETTINGS_TEXTS)
    langs = sorted(m.group(1) for m in (re.match(r'^Labels\.(\w+)\.xml$', f) for f in os.listdir(folder)) if m)
    for lang in langs:
        out.append((TEXTS.format(lang), _texts(folder, lang, packages, order, groups, layout)))
    return out, problems


def _read(folder, name):
    """(the language attribute, lower-case tag -> text) of a settings text file; ('', {}) when it is missing."""
    path = os.path.join(folder, name)
    if not os.path.exists(path):
        return '', {}
    root = ET.parse(path).getroot()
    return root.get('language', ''), {el.tag.lower(): (el.text or '').strip() for el in root}


def _texts(folder, lang, packages, order, groups, layout):
    """One language's names and tooltips, under each name the package may have; what its Labels or Menu file lacks is taken from the English one."""
    language, own = _read(folder, f'Labels.{lang}.xml')
    words = {**_read(folder, 'Menu.English.xml')[1], **_read(folder, 'Labels.English.xml')[1], **_read(folder, f'Menu.{lang}.xml')[1], **own}
    out = ['<?xml version="1.0" encoding="utf-8"?>\n', f'<!-- {MADE} -->\n', f'<infotexts language={quoteattr(language)} nowhitespace="false">\n']

    def put(token, text):
        out.extend(f'  <{package}.{token}>{escape(text)}</{package}.{token}>\n' for package in packages)

    def bound(f):
        return '…' if f is None else _show(f)

    put(f'Category.{NOTE}.DisplayName', words.get('cwpmenu.main.title', 'Crew Work Priorities'))
    put(f'{NOTE}.DisplayName', words.get('cwpmenu.main.full', 'All settings'))
    put(f'{NOTE}.{NOTE_VALUE}.DisplayName', words.get('cwpmenu.main.where', 'Lobby, or ESC in a round'))
    put(f'{NOTE}.Tooltip', words.get('cwpmenu.main.desc', ''))
    for tab, section in order:
        title = words.get(f'cwp.section.{section.lower()}', section) if section else words.get('cwpmenu.section.root', 'CWP')
        put(f'Category.{tab}.{section or "root"}.DisplayName', f'{words.get(f"cwp.tab.{tab}", tab)} › {title}')
        for r, _, shown, span in groups[(tab, section)]:
            label = r['label'].lower()
            # The capped page points to the individual cargo switches without displacing a saved main-menu key.
            title = words.get(label, r['key'])
            if r['key'] == 'storage.enabled':
                title = words.get('cwpmenu.main.storage', title)
            put(f'{r["key"]}.DisplayName', title)
            line = r['key']
            if span:
                line += '　' + words.get('cwpmenu.tip.range', '[min]–[max]').replace('[min]', bound(span[0])).replace('[max]', bound(span[1]))
            line += '　' + words.get('cwpmenu.tip.shipped', '[v]').replace('[v]', shown)
            when = {'nextround': 'cwpmenu.nextround', 'nextlaunch': 'cwpmenu.nextlaunch'}.get(layout.applies(r))
            put(f'{r["key"]}.Tooltip', '\\n'.join(t for t in (words.get(label + '.desc'), words.get(when) if when else None, line) if t))
            for word in filter(None, r['choices'].split(',')):
                if r['type'] == 'choice' and re.match(r'^[\w.\-]+$', word):
                    put(f'{r["key"]}.{word}.DisplayName', words.get('cwp.choice.' + word, word))
    out.append('</infotexts>\n')
    return ''.join(out)
