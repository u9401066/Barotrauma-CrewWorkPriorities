"""CWP pre-commit hook (called by .githooks/pre-commit and .githooks/visual-docs; Python 3.8+, standard library only).

Picks the checks the changed files call for and runs only those. The selection table is in tools/README.md ("The
pre-commit hook"); SELECTION below is the same table in code. It never runs tools/check-all.ps1, never starts a test
server, never needs the network, and never claims a full pass: the last line says what was selected and in what scope.

  python -I .githooks/precommit.py [--range A..B] [--dry-run]
  python -I .githooks/precommit.py --visual-docs [--range A..B | --all]

Staged mode (the default) reads the staged text (git show :path) for the checks that read files one by one (lint,
greps, XML, scripts, visual docs); the builds, the inspect tool, the machine checker, the settings labels and the
digest read the working tree, and the hook says so when a staged file also has unstaged changes. Range mode reads the
working tree throughout. It is the release gate (--range <previous release tag>..HEAD): it stops at once when the
working tree is not clean (git status --porcelain not empty), and a skipped check counts as failed, so the gate passes
only with failed=0 and skipped=0.

Python 3.8 is the oldest version this file must run on: no syntax newer than 3.8 (for example no f-string that reuses
its own quote inside a {...}, which only 3.12 accepts). SCRIPTS compiles it with the running Python only, so check an
edit with an older one too, e.g. py -3.11 -c "import ast; ast.parse(open('.githooks/precommit.py', encoding='utf-8').read())".
"""
import os
import re
import shutil
import subprocess
import sys
import tempfile
import xml.etree.ElementTree as ET

for stream in (sys.stdout, sys.stderr):
    try:
        stream.reconfigure(encoding='utf-8', errors='replace')
    except AttributeError:
        pass

# 2.22.10 (K4): the document checks TEXTS, HISTORY and STEAM live in .githooks/doccheck.py (python -I leaves the script's
# folder off sys.path, so it is added by its absolute path, nothing else); DIAGRAMS (the rendered Workshop diagrams) too.
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import doccheck  # noqa: E402

EMPTY_TREE = '4b825dc642cb6eb9a060e54bf8d69288fbee4904'
CSHARP = 'CrewWorkPriorities/CSharp/'
SHARED = 'CrewWorkPriorities/CSharp/Shared/'
# 2.27.0 (R4): the test harness, not part of the mod: build.ps1 -DevTest copies it into Shared/Dev.
HARNESS = 'tools/devtest/'
TSV = '.githooks/visual-docs.tsv'

# ---- git ----


def git(*args, check=True):
    p = subprocess.run(('git',) + args, stdout=subprocess.PIPE, stderr=subprocess.PIPE)
    if check and p.returncode != 0:
        sys.stderr.write(p.stderr.decode('utf-8', 'replace'))
        raise SystemExit(f'PRECOMMIT git {" ".join(args)} failed')
    return p.stdout if p.returncode == 0 else None


ROOT = git('rev-parse', '--show-toplevel').decode('utf-8').strip()
os.chdir(ROOT)


def zlist(data):
    return [x for x in (data or b'').decode('utf-8', 'replace').split('\0') if x]


class Blobs:
    """git cat-file --batch: the bytes of <rev>:<path>, or None when it doesn't exist."""

    def __init__(self):
        self.p = None

    def get(self, spec):
        if '\n' in spec:
            return None
        if self.p is None:
            self.p = subprocess.Popen(['git', 'cat-file', '--batch'], stdin=subprocess.PIPE, stdout=subprocess.PIPE)
        self.p.stdin.write(spec.encode('utf-8') + b'\n')
        self.p.stdin.flush()
        head = self.p.stdout.readline().split()
        if len(head) < 3 or head[-1] == b'missing':
            return None
        size = int(head[2])
        data = self.p.stdout.read(size)
        self.p.stdout.read(1)  # the newline after the object
        return data if head[1] == b'blob' else None


BLOBS = Blobs()


class Scope:
    """Which files changed, and where their old and new versions are read from."""

    def __init__(self, rng=None, everything=False):
        self.rng = rng
        self.staged = rng is None and not everything
        self.notes = []
        if everything:
            self.label, self.old_rev = 'all registered docs', None
            self.files = []
            return
        if rng is None:
            head = git('rev-parse', '--verify', '-q', 'HEAD', check=False)
            self.old_rev = head.decode().strip() if head else EMPTY_TREE
            self.files = zlist(git('diff', '--cached', '--name-only', '--no-renames', '-z'))
            self.label = 'staged'
            unstaged = set(zlist(git('diff', '--name-only', '--no-renames', '-z')))
            self.unstaged = sorted(unstaged & set(self.files))
            return
        if '...' in rng:
            a, b = rng.split('...', 1)
            a = git('merge-base', a or 'HEAD', b or 'HEAD').decode().strip()
        elif '..' in rng:
            a, b = rng.split('..', 1)
        else:
            raise SystemExit('PRECOMMIT --range needs A..B (e.g. --range v2.22.6..HEAD)')
        a, b = a or 'HEAD', b or 'HEAD'
        for ref in (a, b):
            if git('rev-parse', '--verify', '-q', ref + '^{commit}', check=False) is None:
                raise SystemExit(f'PRECOMMIT --range: {ref} is not a commit')
        self.old_rev = git('rev-parse', a + '^{commit}').decode().strip()
        end = git('rev-parse', b + '^{commit}').decode().strip()
        if end != git('rev-parse', 'HEAD').decode().strip():
            self.notes.append(f'NOTE the range ends at {b}, not HEAD: the checks read the working tree')
        self.files = zlist(git('diff', '--name-only', '--no-renames', '-z', self.old_rev, end))
        self.label = f'range {rng}'
        self.unstaged = []
        # Range mode is the release gate and reads the working tree, so the tree must be clean (tracked and untracked).
        self.dirty = [x[3:] for x in zlist(git('status', '--porcelain', '-z', '--untracked-files=normal')) if len(x) > 3]

    def new(self, path):
        """The bytes of the version being committed (staged) or checked (range: the working tree); None if gone."""
        if self.staged:
            return BLOBS.get(':' + path)
        try:
            with open(path, 'rb') as f:
                return f.read()
        except OSError:
            return None

    def old(self, path):
        return None if self.old_rev == EMPTY_TREE or self.old_rev is None else BLOBS.get(f'{self.old_rev}:{path}')


def text(data):
    return data.decode('utf-8-sig', 'replace') if data is not None else None


# ---- running the tools ----

PWSH = shutil.which('pwsh') or shutil.which('powershell.exe') or shutil.which('powershell')
ENV = dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT='1', DOTNET_NOLOGO='1', DOTNET_SKIP_FIRST_TIME_EXPERIENCE='1')


def decode(data):
    for enc in ('utf-8', 'oem', 'mbcs'):
        try:
            return data.decode(enc)
        except (UnicodeDecodeError, LookupError):
            pass
    return data.decode('latin-1')


def tidy(line):
    """Tool output with the repository's absolute path left out (the output may be pasted into an issue)."""
    for form in (ROOT, ROOT.replace('/', '\\')):
        line = re.sub(re.escape(form), '.', line, flags=re.I)
    return line.rstrip()


def run(cmd):
    p = subprocess.run(cmd, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, env=ENV)
    return p.returncode, [tidy(x) for x in decode(p.stdout).splitlines() if x.strip()]


def ps(script):
    """A PowerShell snippet run from the repository root, with tools/env.ps1 loaded ($Game, $Work, $Repo, ...)."""
    body = "[Console]::OutputEncoding = [Text.Encoding]::UTF8; $ErrorActionPreference = 'Continue'; . '.\\tools\\env.ps1'; " + script
    return run([PWSH, '-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'Bypass', '-Command', body])


def py(*args):
    return run([sys.executable, '-I'] + list(args))


PREFLIGHT = r"""
$req = [ordered]@{}
foreach ($n in '0Harmony', 'XNATypes', 'Farseer.NetStandard', 'Lidgren.NetStandard', 'Microsoft.CodeAnalysis', 'MonoGame.Framework.Windows.NetStandard') { $req["tools/work/pub/$n.dll"] = "$Work\pub\$n.dll" }
$pubLuaCs = Join-Path $LuaCsInstalled 'Content\Publicized\Windows'
foreach ($n in 'BarotraumaCore', 'DedicatedServer', 'Barotrauma') { $req["LuaCs publicized $n.dll"] = Join-Path $pubLuaCs "$n.dll" }
$req['LuaCs Windows/Server'] = Join-Path $LuaCsWorkshop 'Windows\Server'
$req['LuaCs Windows/Client'] = Join-Path $LuaCsWorkshop 'Windows\Client'
foreach ($n in 'mscorlib', 'DedicatedServer', 'Barotrauma', 'Mono.Cecil') { $req["game $n.dll"] = "$Game\$n.dll" }
$req['csc.dll (.NET SDK)'] = $Csc
foreach ($k in $req.Keys) { if (-not $req[$k] -or -not (Test-Path -LiteralPath $req[$k])) { "MISSING $k" } }
'PREFLIGHT done'
"""
NEEDS = {
    'build-server': ['tools/work/pub/', 'LuaCs publicized BarotraumaCore.dll', 'LuaCs publicized DedicatedServer.dll',
                     'LuaCs Windows/Server', 'game mscorlib.dll', 'game Mono.Cecil.dll', 'csc.dll', 'dotnet'],
    'build-client': ['LuaCs publicized Barotrauma.dll', 'LuaCs Windows/Client'],
    'game-server': ['game DedicatedServer.dll', 'game Mono.Cecil.dll'],
    'game-client': ['game Barotrauma.dll'],
    'inspect-tool': ['csc.dll', 'game Mono.Cecil.dll', 'dotnet'],
}
_missing = None


def missing(*groups):
    """What a group of checks needs that this machine lacks (tools/work/pub from publicize.ps1, LuaCs, the game)."""
    global _missing
    if _missing is None:
        if not PWSH:
            _missing = ['PowerShell']
        else:
            code, out = ps(PREFLIGHT)
            _missing = [x[8:] for x in out if x.startswith('MISSING ')]
            if 'PREFLIGHT done' not in out:
                _missing.append('tools/env.ps1 did not load')
        if not shutil.which('dotnet'):
            _missing.append('dotnet (the .NET SDK) on PATH')
    want = [w for g in groups for w in NEEDS[g]]
    return sorted({m for m in _missing for w in want if m.startswith(w)} |
                  {m for m in _missing if m in ('PowerShell', 'tools/env.ps1 did not load')})


# ---- the checks ----


class Result:
    def __init__(self, status, summary, details=()):
        self.status, self.summary, self.details = status, summary, list(details)


def ok_if(good, summary, details=()):
    return Result('ok' if good else 'FAILED', summary, details if not good else ())


CLIENT_IF = re.compile(r'^\s*#\s*(if|elif)\b.*\bCLIENT\b', re.M)
PATCH_RX = re.compile(r'\.Patch\(|\b\w+(Prefix|Postfix|Finalizer|Transpiler)\s*\(')
# Settings code: inspect settings builds the key list from these calls, spread over the features' *.Settings.cs files.
SETTINGS_RX = re.compile(r'new SettingsSection\(|\bFixes\.Add(Kept|Number)?\(|new SettingInfo\b|\b\w+\.(Bool|Float|Int|Choice|Ids|Text|Priority)\("')
A8_RULES = [  # check-all.ps1's A8 greps (SPEC-2.22.3), on code lines of the changed files; keep both in step
    ('SettingsService writes', r'SettingsService\.(Apply|Reset|ApplyPreset|Import)\(',
     ('Foundation/Configuration/ConfigConsole.cs', 'Foundation/Compatibility/Compat.Settings.cs', 'App/Settings/SettingsWindow.Footer.cs',
      # 2.25.0 S1: the main menu's changes, carried over once when CWP starts.
      'App/Settings/MainMenuStore.cs')),
    ('settings.xml writes', r'(File\.(Write|Replace|Move|Copy|Delete|Append|Create)\w*\(|\.Save\(|WriteText\().*(UserSettings\.FilePath|PrevPath|settings(\.prev)?\.xml)',
     ('Foundation/Configuration/UserSettingsFile.cs',)),
    ('ErrandSource.PressureDoor', r'ErrandSource\.PressureDoor\b', ('DamageControl/Pressure/',)),
    # 2.22.8 (C0, SPEC-2.22.8 §4.4): the reactor rod errand (28) is the legacy path of the reactor's owner (reactorowner=false).
    ('ErrandSource.ReactorRod', r'ErrandSource\.ReactorRod\b', ('DamageControl/Reactor/',)),
]
A4_WRAPS = ['DamageControl/Fire/AIObjectiveLeaveFire.cs', 'DamageControl/Reactor/AIObjectiveLeaveBlast.cs',
            'Exploration/Hazards/AIObjectiveLeaveHazard.cs', 'Logistics/DivingGear/AIObjectiveAirPocket.cs',
            'Medical/Briefing/AIObjectiveStandBy.cs', 'Escort/Tasks/AIObjectiveEscortReach.cs', HARNESS + 'AIObjectiveTestGo.cs']
# 2.22.8 (C0, SPEC-2.22.8 §3.3): the door gate is the only door writer (BattleDoors and Doorways.Closing write through it).
A4_DOOR_OK = re.compile(r'(^|/)Navigation/Doorways/DoorGate[^/]*\.cs$', re.I)
A10_TERMS = ['ShipMode', 'BotStates', 'Breach', 'Fire', 'FrameDriver', 'phase|相位']
A10_DOCS = ['docs/ARCHITECTURE.md', 'docs/ARCHITECTURE.zh-TW.md', 'docs/design/2.22-DESIGN.zh-TW.md']
# 2.22.10 (K4): DOCGEN's inputs besides the folders select() names: the hand docs it scans, the tag table, the round-line
# titles, the command list, the references and the generator itself.
DOCGEN_INPUTS = ('README.md', 'README.zh-TW.md', 'docs/ARCHITECTURE.md', 'docs/ARCHITECTURE.zh-TW.md', 'docs/TESTING.md',
                 'docs/TESTING.zh-TW.md', 'docs/COMPATIBILITY.md', 'docs/COMPATIBILITY.zh-TW.md', 'docs/REFERENCES.md',
                 'CrewWorkPriorities/priorities.xml', 'CrewWorkPriorities/Lua/Autorun/crewworkpriorities.lua',
                 SHARED + 'Foundation/Diagnostics/LogAreas.cs', 'tools/digest.py', 'tools/docgen.py', 'tools/inspect.ps1',
                 'tools/inspect/Settings.cs',
                 # 2.25.0 S1: the main menu's declared settings (and that ModConfig.xml names all of the mod's code).
                 'tools/mainmenu.py', 'CrewWorkPriorities/ModConfig.xml', 'CrewWorkPriorities/Config/MainMenu.xml',
                 'CrewWorkPriorities/filelist.xml')


def wrap_path(rel):
    return rel if rel.startswith(HARNESS) else SHARED + rel


def code_lines(t):
    for n, line in enumerate(t.splitlines(), 1):
        if not line.lstrip().startswith('//'):
            yield n, line


def check_a8(scope, cs):
    hits = []
    for path in cs:
        t = text(scope.new(path))
        if t is None:
            continue
        rel = path[len(SHARED):]
        for name, pattern, allowed in A8_RULES:
            if any(rel.endswith(a) if a.endswith('.cs') else ('/' + rel).find('/' + a) >= 0 for a in allowed):
                continue
            for n, line in code_lines(t):
                if re.search(pattern, line, re.I):
                    hits.append(f'A8 {name}: {rel}:{n}: {line.strip()}')
    return ok_if(not hits, f'GREPS A8 rules={len(A8_RULES)} files={len(cs)} findings={len(hits)}', hits)


def check_a4(scope, cs, wraps):
    bad = []
    for path in cs:
        t = text(scope.new(path))
        rel = path[len(SHARED):]
        if t is None or A4_DOOR_OK.search(rel):
            continue
        for n, line in code_lines(t):
            if re.search(r'\.TrySetState\(', line, re.I):
                bad.append(f'A4 TrySetState: {rel}:{n}: {line.strip()}')
    for rel in wraps:
        t = text(scope.new(wrap_path(rel)))
        if t is None:
            bad.append(f'WRAPS {rel} is missing (moved? update check-all.ps1 and .githooks/precommit.py)')
        elif not re.search(r':\s*(CwpRetreat|CwpGoHold)\b', t, re.I):
            bad.append(f'WRAPS {rel} does not derive from CwpRetreat or CwpGoHold')
    return ok_if(not bad, f'GREPS A4 files={len(cs)} wraps={len(wraps)} findings={len(bad)}', bad)


def check_a10(scope, docs):
    bad = []
    for doc in docs:
        t = text(scope.new(doc))
        if t is None:
            bad.append(f'A10 {doc} is missing (moved? update check-all.ps1 and .githooks/precommit.py)')
            continue
        bad += [f'A10 {doc} does not mention {term}' for term in A10_TERMS if not re.search(term, t, re.I)]
    return ok_if(not bad, f'GREPS A10 docs={len(docs)} terms={len(A10_TERMS)} missing={len(bad)}', bad)


def check_xml(scope, files):
    bad = []
    for path in files:
        data = scope.new(path)
        try:
            ET.fromstring(data)
        except ET.ParseError as e:
            bad.append(f'XML ERROR {path}: {e}')
    return ok_if(not bad, f'XML files={len(files)} bad={len(bad)}', bad)


def check_scripts(scope, files):
    bad = []
    sh = shutil.which('sh')
    for path in files:
        data = scope.new(path)
        if path.endswith('.py'):
            try:
                compile(data, path, 'exec')
            except SyntaxError as e:
                bad.append(f'PYTHON {path}:{e.lineno}: {e.msg}')
        elif sh:
            p = subprocess.run([sh, '-n'], input=data, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, env=ENV)
            if p.returncode != 0:
                out = [tidy(x) for x in decode(p.stdout).splitlines() if x.strip()]
                bad.append(f'SH {path}: ' + ' / '.join(out[:3]))
            if data.startswith(b'#!') and b'\r\n' in data:
                bad.append(f'SH {path}: CRLF line endings (.gitattributes keeps .githooks/* LF)')
    return ok_if(not bad, f'SCRIPTS files={len(files)} bad={len(bad)}', bad)


def check_lint(scope, cs, full):
    lint = ['tools/lint_cwp.py', SHARED.rstrip('/')]
    if full:
        code, out = py(*lint)
        return ok_if(code == 0 and out and re.search(r'findings=0', out[-1]), ' '.join(out[-1:]) + ' (whole source)', out)
    tmp = tempfile.mkdtemp(prefix='cwp-lint-')
    try:
        # The harness's files under the path they get in the build (a file that moved there is its old one's new version).
        rels = ['Dev/' + p[len(HARNESS):] if p.startswith(HARNESS) else p[len(SHARED):] for p in cs]
        with open(os.path.join(tmp, 'files.txt'), 'w', encoding='utf-8') as f:
            f.write('\n'.join(sorted(set(rels))) + '\n')
        for side, get in (('old', scope.old), ('new', scope.new)):
            for p, r in zip(cs, rels):
                data = get(p)
                if data is not None:
                    target = os.path.join(tmp, side, *r.split('/'))
                    os.makedirs(os.path.dirname(target), exist_ok=True)
                    with open(target, 'wb') as f:
                        f.write(data)
        code, out = py(*lint, '--files', os.path.join(tmp, 'files.txt'), '--old', os.path.join(tmp, 'old'), '--new', os.path.join(tmp, 'new'))
    finally:
        shutil.rmtree(tmp, ignore_errors=True)
    delta = next((x for x in out if x.startswith('RATCHET delta')), '')
    increases = re.findall(r'(R\d+)=\+[1-9]\d*', delta)
    summary = (out[-1] if out else 'LINT no output') + (f'; ratchet up: {",".join(increases)}' if increases else '; ratchets not up')
    return ok_if(code == 0 and out and 'findings=0' in out[-1], summary, out)


def check_digest():
    lines, good = [], True
    for sample in ('digest-sample', 'digest-format'):
        code, out = py('tools/digest.py', '--selftest', f'tools/samples/{sample}.txt', f'tools/samples/{sample}.expected.json')
        last = out[-1] if out else 'no output'
        lines.append(f'{last} ({sample})')
        good = good and code == 0 and 'fail=0' in last
    return ok_if(good, '; '.join(lines), lines)


def check_machines():
    if not PWSH or not shutil.which('dotnet'):
        return Result('skipped', 'MACHINES not possible here: missing ' + ('PowerShell' if not PWSH else 'dotnet (the .NET SDK)'))
    code, out = ps("& \"$Repo\\tools\\inspect.ps1\" machines; exit $LASTEXITCODE")
    line = next((x for x in out if x.startswith('MACHINES ')), None)
    good = code == 0 and line is not None and line.endswith('problems=0')
    return ok_if(good, line or 'MACHINES no result (REPLAY build failed?)', out[-25:])


def check_settings():
    gone = missing('inspect-tool')
    if gone:
        return Result('skipped', 'SETTINGS not possible here: missing ' + ', '.join(gone))
    code, out = ps("& \"$Repo\\tools\\inspect.ps1\" settings (Join-Path $ModSource 'CSharp\\Shared') (Join-Path $Work 'settings.tsv'); exit $LASTEXITCODE")
    if code != 0:
        return Result('FAILED', 'SETTINGS key list failed', out[-20:])
    code, labels = py('tools/settings_labels.py', 'tools/work/settings.tsv', 'CrewWorkPriorities/Texts/Settings')
    last = labels[-1] if labels else 'no output'
    return ok_if(code == 0 and re.match(r'^labels: (\d+)/\1/\1, orphans 0( \(.*\))?$', last), f'{out[-1] if out else ""}; {last}', labels[-40:])


def check_docgen():
    """2.22.10 (K4): DOCGEN: inspect.ps1 docs -Check (the settings key list, the machine dump, tools/docgen.py --check)."""
    gone = missing('inspect-tool')
    if gone:
        return Result('skipped', 'DOCGEN not possible here: missing ' + ', '.join(gone))
    code, out = ps("& \"$Repo\\tools\\inspect.ps1\" docs -Check; exit $LASTEXITCODE")
    last = next((x for x in reversed(out) if x.startswith('DOCGEN docs=')), None)
    details = [x for x in out if x.startswith('DOCGEN ') and not x.endswith(' ok')]
    if last is None:
        return Result('FAILED', 'DOCGEN no result (the settings list or the machine dump failed)', out[-25:])
    if code != 0:
        return Result('FAILED', last, details)
    if not last.endswith('skipped=0'):
        return Result('skipped', last + ' (a generated doc could not be made here)', details)
    return Result('ok', last)


def check_doccheck(scope_get, fn, **how):
    """A doccheck.py check on the hook's view of the files (staged text when staged, else the working tree)."""
    good, summary, details = fn(scope_get, **how)
    return ok_if(good, summary, details)


def check_said(client, strict):
    """2.23.1 (L1): SAID: the crew's lines written as literals (inspect.ps1 texts over the builds just made) have their texts in
    Texts/Lines/Said.*.xml (tools/texts.py check). What is missing is reported in staged mode (the line is said in Traditional
    Chinese until then) and fails the release gate."""
    code, out = ps("& \"$Repo\\tools\\inspect.ps1\" texts -NoBuild" + ('' if client else ' -ServerOnly') + '; exit $LASTEXITCODE')
    if code != 0:
        return Result('FAILED', out[-1] if out else 'no output', out[-10:])
    args = [sys.executable, '-I', 'tools/texts.py', 'check'] + ([] if client else ['--server'])
    p = subprocess.run(args, stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
    lines = [x for x in p.stdout.decode('utf-8', 'replace').splitlines() if x.strip()]
    summary = lines[-1] if lines else 'no output'
    if p.returncode != 0 and not strict and summary.startswith('SAID '):
        summary += ' (reported only; the release gate asks for them)'
    return ok_if(p.returncode == 0 or (not strict and summary.startswith('SAID ')), summary, [x.strip() for x in lines[:-1]])


def check_build(client, bind, patch, strict=False, since='HEAD'):
    """One build per target against LuaCs's references (what the game compiles), inspect check on it, then bindcheck and
    checkpatch on the built dll. `since`: the revision the change starts from (2.26.0: the CREWS line names the static fields
    added after it). Returns a list of (name, Result)."""
    targets = ['DedicatedServer'] + (['Barotrauma'] if client else [])
    names = [f'BUILD {t}' for t in targets] + ['INSPECT', 'SAID'] + (['BINDCHECK'] if bind else []) + (['CHECKPATCH'] if patch else [])
    gone = missing('build-server', 'game-server', *(['build-client', 'game-client'] if client else []))
    if gone:
        why = 'a build was not possible here: missing ' + ', '.join(gone) + ' (set BAROTRAUMA_DIR or LUACS_DIR, run tools/publicize.ps1)'
        return [(n, Result('skipped', why)) for n in names]
    results, built = [], True
    for t in targets:
        code, out = ps(f"& \"$Repo\\tools\\build.ps1\" -Target {t}")
        line = next((x for x in reversed(out) if x.startswith('BUILD ')), 'BUILD no result')
        good = 'errors=0' in line
        built = built and good
        results.append((f'BUILD {t}', ok_if(good, line, out[-40:])))
    if not built:
        return results + [(n, Result('skipped', 'not run: the build failed')) for n in names[len(targets):]]
    code, out = ps("& \"$Repo\\tools\\inspect.ps1\" check -NoBuild -Since {since}".format(since=since) + ('' if client else ' -ServerOnly') + '; exit $LASTEXITCODE')
    summary = '; '.join(dict.fromkeys(x for x in out if re.match(r'^(PATCHLIST|STRUCTURE|RULES|CREWS)\b', x))) or (out[-1] if out else 'no output')
    results.append(('INSPECT', ok_if(code == 0, f'inspect check ({"server and client" if client else "server only"}): {summary}', out[-40:])))
    results.append(('SAID', check_said(client, strict)))
    if bind:
        for t in targets:
            code, out = ps(f"& \"$Repo\\tools\\bindcheck.ps1\" -Dll (Join-Path $Work 'cwp_luacs_{t}.dll')")
            line = out[-1] if out else 'no output'
            results.append((f'BINDCHECK {t}' if client else 'BINDCHECK', ok_if('missing=0' in line, line, out[-30:])))
    if patch:
        for t in targets:
            code, out = ps(f"& \"$Repo\\tools\\checkpatch.ps1\" (Join-Path $Repo 'tools\\patchlist.txt') \"$Game\\{t}.dll\" (Join-Path $Work 'cwp_luacs_{t}.dll')")
            bad = [x for x in out if x.startswith('FAIL')]
            n_ok = sum(1 for x in out if x.startswith('ok '))
            results.append((f'CHECKPATCH {t}' if client else 'CHECKPATCH',
                            ok_if(not bad and n_ok > 0, f'PATCHES {t} ok={n_ok} fail={len(bad)}', bad or out[-10:])))
    return results


def check_harness():
    """2.27.0 (R4): the mod with the test harness (tools/devtest) copied in, both targets, and what it uses of the installed game.
    Its files are removed again: the checks above read the mod's own build."""
    gone = missing('build-server', 'game-server', 'build-client', 'game-client')
    if gone:
        return Result('skipped', 'HARNESS a build was not possible here: missing ' + ', '.join(gone))
    lines, details = [], []
    for t in ('DedicatedServer', 'Barotrauma'):
        code, out = ps(f"& \"$Repo\\tools\\build.ps1\" -Target {t} -DevTest; $dll = Join-Path $Work 'cwp_luacs_devtest_{t}.dll'; "
                       "if (Test-Path $dll) { & \"$Repo\\tools\\bindcheck.ps1\" -Dll $dll }; "
                       f"Remove-Item -Recurse -Force $dll, (Join-Path $Work 'src_devtest_{t}'), (Join-Path $Work 'csc_luacs_devtest_{t}.rsp') -ErrorAction SilentlyContinue")
        line = next((x for x in reversed(out) if x.startswith('BUILD ')), 'BUILD no result')
        lines += [line.split(' -> ')[0], out[-1] if out else 'no output']
        details += [] if 'errors=0' in line and 'missing=0' in lines[-1] else out[-40:]
    return ok_if(not details, '; '.join(lines), details)


# ---- visual docs ----

FENCE = re.compile(r'^ {0,3}(`{3,}|~{3,})\s*([\w-]*)')


def registered(scope):
    data = scope.new(TSV) if scope.staged else (open(TSV, 'rb').read() if os.path.isfile(TSV) else None)
    out = {}
    for line in text(data or b'').splitlines():
        if not line.strip() or line.lstrip().startswith('#'):
            continue
        cols = [c.strip() for c in line.split('\t') if c.strip()]
        out[cols[0]] = cols[1:]
    return out


def mermaid_blocks(t):
    lines, blocks, i = t.splitlines(), [], 0
    while i < len(lines):
        m = FENCE.match(lines[i])
        if not m:
            i += 1
            continue
        fence, lang = m.group(1), m.group(2).lower()
        close = re.compile(r'^ {0,3}' + re.escape(fence[0]) + '{%d,}\\s*$' % len(fence))
        j = i + 1
        while j < len(lines) and not close.match(lines[j]):
            j += 1
        if lang == 'mermaid':
            blocks.append((i, '\n'.join(x.strip() for x in lines[i + 1:j] if x.strip())))
        i = j + 1
    return lines, blocks


def check_doc(scope, doc, pngs):
    data = scope.new(doc)
    if data is None:
        return [f'{doc}: registered in {TSV} but missing (remove the line or restore the doc)']
    t, problems = text(data), []
    lines, blocks = mermaid_blocks(t)
    if len({b for _, b in blocks}) < 2:
        problems.append(f'{doc}: {len(blocks)} mermaid block(s), {len({b for _, b in blocks})} different; at least two different ones needed')
    seen = {}
    for start, body in blocks:
        if body in seen:
            problems.append(f'{doc}:{start + 1}: this mermaid block is the same as the one at line {seen[body] + 1}')
        seen.setdefault(body, start)
        k = start - 1
        while k >= 0 and not lines[k].strip():
            k -= 1
        prev = lines[k].strip() if k >= 0 else ''
        if not prev or prev.startswith('#') or FENCE.match(lines[k]) or prev.startswith('<!--') or re.match(r'^(-{3,}|\*{3,}|_{3,})$', prev):
            problems.append(f'{doc}:{start + 1}: no question line before this mermaid block (a text line, not a heading)')
    base = os.path.dirname(doc)
    for png in pngs:
        exists = BLOBS.get(':' + png) is not None if scope.staged else os.path.isfile(png)
        if not exists:
            problems.append(f'{doc}: registered screenshot {png} does not exist')
        ref = os.path.relpath(png, base or '.').replace(os.sep, '/')
        if ref not in t and png not in t:
            problems.append(f'{doc}: registered screenshot {png} is not referenced (as {ref})')
    if re.search(r'^\s*<!--\s*demo\s*-->\s*$', t, re.M) and not pngs:
        problems.append(f'{doc}: has a <!-- demo --> but no registered screenshot (demos only with real screenshots)')
    return problems


def visual_docs(scope, everything=False):
    reg = registered(scope)
    tool_changed = any(p in (TSV, '.githooks/visual-docs', '.githooks/precommit.py') for p in scope.files)
    docs = sorted(reg) if everything or tool_changed else sorted(p for p in scope.files if p in reg)
    problems, good = [], 0
    for doc in docs:
        found = check_doc(scope, doc, reg[doc])
        problems += found
        good += not found
    return docs, problems, f'VISUALDOCS docs={len(docs)} ok={good} problems={len(problems)}'


# ---- selection ----


def select(scope):
    """[(name, reason, run)] for the changed files: the selection table of tools/README.md."""
    files = scope.files
    has = set(files)
    cs = [p for p in files if p.startswith(CSHARP) and p.endswith('.cs')]
    shared_cs = [p for p in cs if p.startswith(SHARED)]
    harness = [p for p in files if p.startswith(HARNESS)]

    def texts(path):
        return [t for t in (text(scope.new(path)), text(scope.old(path))) if t is not None]

    def any_text(paths, rx):
        return [p for p in paths if any(rx.search(t) for t in texts(p))]

    tools_build = [p for p in files if p in ('tools/build.ps1', 'tools/env.ps1', 'tools/inspect.ps1', 'tools/structure.txt')
                   or p.startswith(('tools/inspect/', 'tools/luacsc/'))]
    # 2.26.0 (E1): the crews tool with its two lists, and its ratchet (CWP130 in ratchet.txt): the INSPECT check's CREWS line.
    inspect_inputs = [p for p in files if p in ('tools/patchlist.txt', 'docs/MODULES.md', 'tools/bindcheck.ps1', 'tools/ratchet.txt')
                      or p.startswith('tools/crews/')]
    client_files = [p for p in cs if p.startswith(CSHARP + 'Client/')] + any_text(cs, CLIENT_IF)
    patch_files = any_text(cs, PATCH_RX) + [p for p in files if p in ('tools/patchlist.txt', 'tools/checkpatch.ps1')]
    bind = bool(cs) or bool(has & {'tools/bindcheck.ps1', 'tools/build.ps1', 'tools/env.ps1'})
    lint_full = [p for p in files if p in ('tools/lint_cwp.py', 'tools/ratchet.txt', 'tools/hotpaths.txt')
                 or re.match(r'^CrewWorkPriorities/Integrations/[^/]+/integration\.xml$', p)]
    xml = [p for p in files if p.lower().endswith('.xml') and scope.new(p) is not None]
    scripts = [p for p in files if scope.new(p) is not None and
               ((p.endswith('.py') and (p.startswith('tools/') or p.startswith('.githooks/'))) or p in ('.githooks/pre-commit', '.githooks/visual-docs'))]
    # tools/replay compiles Runner.cs and Domain/ only, and the machine checker runs Domain/Machines/MachineCatalog.All().
    machines = [p for p in files if p.startswith(SHARED + 'Domain/') or p.startswith('tools/replay/')]
    settings = [p for p in files if p.startswith(SHARED + 'Foundation/Configuration/') or re.search(r'(^|/)(SchemaLayout[^/]*|[^/]+\.Settings)\.cs$', p)
                or p.startswith('CrewWorkPriorities/Texts/Settings/') or p in ('tools/settings_labels.py', 'tools/inspect/Settings.cs')
                or re.search(r'^CrewWorkPriorities/(.+/)?medical[^/]*\.xml$', p)]  # 2.22.10 review spec-8: fix= names
    settings += [p for p in any_text(shared_cs, SETTINGS_RX) if p not in settings]
    digest = [p for p in files if p == 'tools/digest.py' or p.startswith('tools/samples/')]
    wraps = [r for r in A4_WRAPS if wrap_path(r) in has]
    a10 = [d for d in A10_DOCS if d in has]
    reg = registered(scope)
    vis = [p for p in files if p in reg or p in (TSV, '.githooks/visual-docs', '.githooks/precommit.py')]
    # 2.22.10 (K4, SPEC-2.22.10 §3.13): the generated docs and what they are made from, the hand docs DOCGEN reads.
    docgen = [p for p in files if p.startswith('docs/generated/') or p.startswith(SHARED + 'Foundation/Configuration/')
              or p.startswith(SHARED + 'Domain/Machines/') or p.startswith(('CrewWorkPriorities/Texts/Settings/', 'CrewWorkPriorities/Texts/MainMenu/'))
              or p.startswith('tools/replay/') or re.match(r'^CrewWorkPriorities/Integrations/[^/]+/integration\.xml$', p)
              or p in DOCGEN_INPUTS]
    # 2.22.10 review (docs-10): docgen also reads every [CWP tag] print, its file and every "Ref Rn" cite in the code, so a
    # feature file that touches one of those selects DOCGEN too (not only the next commit that stages a doc).
    docgen += [p for p in any_text([p for p in files if p.startswith('CrewWorkPriorities/') and p.endswith(('.cs', '.lua'))],
                                   re.compile(r'\[CWP |Journal\.Note\(|\bRef R\d|new SettingsSection\(')) if p not in docgen]
    # 2.22.10 recheck 4 (r4a-3): WorkKey.cs too, so a new WorkKind or Id runs the board.kind line rule in its own commit.
    lines_files = [p for p in files if p.startswith('CrewWorkPriorities/Texts/')
                   or p in ('tools/texts-families.txt', '.githooks/doccheck.py', doccheck.WORK_KEY)]
    lines_files += [p for p in any_text(cs, re.compile(r'\bLines\.')) if p not in lines_files]
    history = [p for p in files if re.match(r'^CHANGELOG(\.zh-TW)?\.md$', p) or p.startswith('docs/history/') or p == '.githooks/doccheck.py']
    steam = [p for p in files if p.startswith('workshop/') or p in ('CrewWorkPriorities/PreviewImage.png', '.githooks/doccheck.py')]
    # The diagram sources, their PNGs and cards, the manifests and the two tools that write them (bylaw docs-visual, Art. 8);
    # the picture stories, their manifest and what draws them (Art. 9).
    diagrams = [p for p in files if p.startswith(('docs/diagrams/', 'docs/images/', 'tools/diagrams/', 'tools/scenes/'))
                or p in ('tools/render-diagrams.ps1', 'tools/make-cards.ps1', '.githooks/doccheck.py') + doccheck.SCENE_SOURCES]

    get = scope.new  # staged: the index (every path, changed or not); range: the working tree

    def n(paths, what='file'):
        names = ', '.join(x.rsplit('/', 1)[-1] for x in paths[:3])
        more = ', ...' if len(paths) > 3 else ''
        plural = 's' if len(paths) != 1 else ''
        return f'{len(paths)} {what}{plural}: {names}{more}'

    sel = []
    if vis:
        def run_vis():
            docs, problems, line = visual_docs(scope)
            return ok_if(not problems, line, problems)
        sel.append(('VISUALDOCS', n(vis), run_vis))
    if xml:
        sel.append(('XML', n(xml), lambda: check_xml(scope, xml)))
    if scripts:
        sel.append(('SCRIPTS', n(scripts), lambda: check_scripts(scope, scripts)))
    if shared_cs:
        sel.append(('GREPS A8', n(shared_cs, '.cs file'), lambda: check_a8(scope, shared_cs)))
    if shared_cs or wraps:
        sel.append(('GREPS A4', n(shared_cs, '.cs file'), lambda: check_a4(scope, shared_cs, wraps)))
    if a10:
        sel.append(('GREPS A10', n(a10, 'doc'), lambda: check_a10(scope, a10)))
    if lint_full:
        sel.append(('LINT', n(lint_full) + ' (the linter or its lists: whole source)', lambda: check_lint(scope, shared_cs, True)))
    if harness or (shared_cs and not lint_full):
        lint_cs = shared_cs + [p for p in harness if p.endswith('.cs')]
        sel.append(('LINT', n(lint_cs, '.cs file') + ' (changed files only)', lambda: check_lint(scope, lint_cs, False)))
    if digest:
        sel.append(('DIGEST', n(digest), check_digest))
    if settings:
        sel.append(('SETTINGS', n(settings), check_settings))
    if machines:
        sel.append(('MACHINES', n(machines), check_machines))
    if lines_files:
        sel.append(('TEXTS', n(lines_files), lambda: check_doccheck(get, doccheck.check_texts, strict=not scope.staged)))
    if history:
        sel.append(('HISTORY', n(history), lambda: check_doccheck(get, doccheck.check_history)))
    if steam:
        sel.append(('STEAM', n(steam), lambda: check_doccheck(get, doccheck.check_steam)))
    if diagrams:
        sel.append(('DIAGRAMS', n(diagrams), lambda: check_doccheck(get, doccheck.check_diagrams)))
    if docgen:
        sel.append(('DOCGEN', n(docgen), check_docgen))
    # The data files' own words go into lines too (texts.py DATA).
    said = [p for p in files if p == 'tools/texts.py' or p.startswith('CrewWorkPriorities/Texts/Lines/Said.')
            or re.search(r'^CrewWorkPriorities/(.+/)?medical[^/]*\.xml$', p)]
    build_why = cs + tools_build + inspect_inputs + said + [p for p in patch_files if p not in cs]
    if build_why:
        client = bool(client_files) or bool(tools_build) or bool(said)
        reason = n(build_why) + ('; client build: ' + n(client_files or tools_build or said) if client else '; server only')
        sel.append(('BUILD', reason, lambda: check_build(client, bind, bool(patch_files), not scope.staged, scope.old_rev or 'HEAD')))
    # The harness is built when it changes, and at the release: a feature's commit may break it without a word.
    if harness or (build_why and not scope.staged):
        sel.append(('HARNESS', n(harness) if harness else 'the release gate', check_harness))
    return sel


def main():
    argv = sys.argv[1:]
    rng = None
    if '--range' in argv:
        i = argv.index('--range')
        if i + 1 >= len(argv):
            raise SystemExit('PRECOMMIT --range needs A..B')
        rng = argv[i + 1]
    if '--visual-docs' in argv:
        everything = '--all' in argv
        scope = Scope(rng, everything)
        docs, problems, line = visual_docs(scope, everything)
        for p in problems:
            print('  ' + p)
        print(line + f' (scope: {scope.label})')
        return 1 if problems else 0
    scope = Scope(rng)
    print(f'PRECOMMIT scope: {scope.label}, {len(scope.files)} changed file(s)')
    for note in scope.notes:
        print(note)
    gate = not scope.staged
    if gate and scope.dirty:
        print(f'{"NOTE" if "--dry-run" in argv else "STOP"} the working tree is not clean ({len(scope.dirty)} path(s)): '
              + ', '.join(scope.dirty[:4]) + (', ...' if len(scope.dirty) > 4 else '')
              + '; the release gate reads the working tree, so commit or stash first')
        if '--dry-run' not in argv:
            print(f'PRECOMMIT selected=0 results=0 ok=0 failed=1 skipped=0 (scope: {scope.label}; nothing checked: the tree is not clean)')
            return 1
    sel = select(scope)
    for name, reason, _ in sel:
        print(f'  selected {name:<11} [{reason}]')
    if '--dry-run' in argv:
        print(f'PRECOMMIT selected={len(sel)} dry run, nothing checked (scope: {scope.label})')
        return 0
    wt = {'BUILD', 'HARNESS', 'MACHINES', 'SETTINGS', 'DIGEST', 'DOCGEN'} & {s[0] for s in sel} | ({'LINT'} if any(s[0] == 'LINT' and 'whole' in s[1] for s in sel) else set())
    if scope.staged and scope.unstaged and wt:
        print(f'NOTE {len(scope.unstaged)} staged file(s) also have unstaged changes; {", ".join(sorted(wt))} read the working tree: '
              + ', '.join(scope.unstaged[:4]) + (', ...' if len(scope.unstaged) > 4 else ''))
    if scope.staged and any(s[0] == 'BUILD' for s in sel):
        untracked = zlist(git('ls-files', '--others', '--exclude-standard', '-z', '--', CSHARP))
        if untracked:
            print(f'NOTE {len(untracked)} untracked file(s) under {CSHARP} are compiled too: ' + ', '.join(untracked[:4]))
    results = []
    for name, reason, fn in sel:
        got = fn()
        for sub_name, res in (got if isinstance(got, list) else [(name, got)]):
            results.append((sub_name, res))
            print(f'{res.status:<8} {sub_name:<21} {res.summary}')
            for d in res.details[:40]:
                print('         ' + d)
    failed = sum(r.status == 'FAILED' for _, r in results)
    good = sum(r.status == 'ok' for _, r in results)
    skipped = sum(r.status == 'skipped' for _, r in results)
    rule = '; release gate: a skipped check counts as failed' if gate else ''
    print(f'PRECOMMIT selected={len(sel)} results={len(results)} ok={good} failed={failed} skipped={skipped} (scope: {scope.label}{rule}; '
          'only the checks above ran, not a full check)')
    return 1 if failed or (gate and skipped) else 0


if __name__ == '__main__':
    sys.exit(main())
