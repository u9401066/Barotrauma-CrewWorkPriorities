"""Static regression rules for CrewWorkPriorities (no test suite exists; the game can't run here).

Rules (each one is a bug that shipped once, or a boundary a design keeps):
  R1  WeaponInfo is never null: Weapons.Get() returns an info object for every prefab (WeaponLike=false when it isn't
      one). `facts.Weapon != null` / `Weapons.Get(x) != null` as a "is it a weapon" test made every item an Armory item
      in 2.6 (zoned storage). Use `?.IsWeapon == true` / `?.WeaponLike == true`.
  R2  PathFinder.FindPath must go through Compat.FindPath: LuaCs compiles against its own (older) publicized game, the
      signature differs (startHull) -> 2.6.0 failed to compile in game / would throw MissingMethodException.
  R17 (2.21.2.1) AIObjectiveRepairItems.ViableForRepair only through Compat.ViableForRepair: 1.15.40 dropped its
      allowInFriendlySubs parameter (always false), which would stop home upkeep on our own outpost.
  R3  (2.20.6) WorldState.IsOwnOutpost is asked only by the home scope (Crew/HomeScope, HomeScope*.cs) and where it is
      defined (WorldState.Places.cs): everything else goes through HomeScope, so the station is one scope with one set of
      rules. (2.20.5's last callers, Bans, BuddyAid.Gear and BuddyAid.ToAir, moved to the home scope in the people step:
      no exceptions are left.)
  R4  (2.20.6) Level.IsLoadedFriendlyOutpost never appears in the home scope (HomeScope*.cs): it is false on Home & Harbor's
      connection levels, where only the station's entrance loads, so the station must be keyed on its team and outpost
      flag only.
  R5  (2.20.6) Loadout.OursToTake is called only inside Loadout (Loadout*.cs): every other fetch asks IsRestockSource
      (the normal need, the overload with a flagged need, or the one that may take a banned item to the deconstructor),
      so the ownership boundary has one gate. (Fabrication, its last outside caller, moved in the movement/gear step: no
      exceptions are left.)
  R6  (2.20.6) Every storage chooser asks the ownership boundary: each method listed in CHOOSERS calls
      HomeScope.MayStore / MayTidy / MaySalvage or the guard (a chooser that forgets it reopens 2.20.3's bug: the sub's
      tanks on the station's shelves, the station's cabinets tidied into the sub).
  R7  (2.20.6) Storage.FindContainerPrefix asks Ownership.Refuses before any `return true` (a way back to vanilla's
      search, which would store a thing of one home place in the other's containers).
  R8  (2.20.6) WorldState.IsHostile( is asked only by the home scope (HomeScope*.cs) and where it is defined
      (WorldState.Threats.cs): everyone else asks HomeScope.HostileHere, so the creatures our own station keeps (pets,
      pen stock, the ones Home & Harbor saves with it) never become intruders, threats or turret targets.
  R9  (2.20.6) 2.20.5's <HomePort> section has one reader: SettingsSection("HomePort" appears only in Refuel.cs (the
      machine upkeep's module, whose LegacySettings reads all nine attributes and fills in <Home>/<Refuel>). A second
      reader would read them again or leave some unread ("不認得的屬性" in every player's console).
  R10 (2.20.6) The machine upkeep takes a spare only as the ownership boundary allows: Refuel.PickSpare asks
      HomeScope.MayDraw (a station machine's ordinary swap never empties the sub's tanks, nor the other way round).
  R11 (2.20.6) What the crew takes for a rescue goes through one rule, HomeScope.RescueSource (the side of the dock
      vanilla's search looks on, then the ownership boundary for a rescue): BuddyAid.Fetchable (a mask or tank for the
      suffocating) and RescueGate.MayTake (medicine for a waiting patient). Asking anything else again counts the sub's
      stock for a patient in the station (the give-up loop) or the station's cabinet as the sub's.
  R12 (2.20.7) Who is a patient is Patients' (Medical/FirstAid/Patients*.cs: KindOf, CareOf, InCare, IsUrgent, IsCrew,
      SameTeam): no file in Medical/ and not the first-aid dispatch (the AIObjectiveRescueAll branch of
      TaskSpawner.Targets.cs) asks IsOnPlayerTeam or TeamID itself. 2.20.6 added the station's dwellers to some fifteen such
      checks by hand and missed half; passengers were never in the dispatch, so the medic learned of a hurt one only by
      seeing her (play 12-08: three non-crew died). The crew's team for what isn't about patients (holders, donors) is
      Patients.IsCrew.
  R13 (2.21.0) Domain/ is pure (structure.txt "pure Domain"; inspect checks the types it uses): no static field that is
      not const or `static readonly` of an immutable or read-only type (a `static readonly` Dictionary, List, HashSet,
      Queue or Stack, or any static field without readonly, is state shared between calls and rounds), and no `Timing.`
      or `Rand.` (the game's clock and dice: the time and seeds are parameters). Domain rules must give the same answer
      for the same input (the board's determinism, I9, and the smoke checks that replay them).
  R14 (2.21.3) Vanilla's Character.IsOnPlayerTeam is read only by Foundation/Configuration/OurTeam.cs: it is true for
      Team1 and Team2, and Home & Harbor's attack subs spawn their crew as Team2, so CWP armed, treated and ignored as a
      threat the loan sharks who boarded us (12-10, 2.21.2: 103 places moved to OurTeam.OnOurTeam). Everyone else calls
      .OnOurTeam(). This exception matches by path (Foundation/Configuration/OurTeam.cs), not by file name.
  R15 (2.21.3) AIObjectiveCombat.Mode is written only by CloseCombat.StandAside.cs (the stand-aside latch: Retreat; self-
      defence: Offensive, never for a bot in the casualty retreat) and Casualty.cs (the wounded retreat). A third writer
      could undo either: a wounded bot sent back into a fight, or a stood-aside non-fighter turned Offensive on an armed
      boarder (12-10: the assistant charged a pirate and was shot by his own guard). Restoring a fight loop's combat to its
      initialMode when a latch ends (2.21.3 review fix 2) is such a write too and stays in the stand-aside file.
  R16 (2.21.3) Outfit.PutOn / Outfit.TakeOffInto (the swap that moves the pockets and checks nothing is lost) are called
      only by AIObjectiveChangeClothes.cs (the one clothes trip per bot) and CombatGear.Restore.cs (the combat loadout's
      change back): any other caller would bypass the trip, the reservation and the conservation check (IB1).
Exceptions match by file name (R14: by path). Usage: python lint_cwp.py <CSharp/Shared dir>   (exit 1 on findings)
The rules that need types (2.22.0: CWP100, no float literal in (59, 60) outside Foundation/Priorities/Bands.cs; CWP200,
the ship domains' notes, creation and stage bodies) are not regexes here: they run on the compiler's semantic model in
tools/inspect/Analyzers.cs, inside `inspect.ps1 check` (part of check-all).
"""
import os
import re
import sys

src = sys.argv[1] if len(sys.argv) > 1 else '.'


def version(text):
    return tuple(int(x) for x in re.findall(r'\d+', text or '0')[:3])


def mod_version():
    path = os.path.join(src, '..', '..', 'filelist.xml')
    try:
        with open(path, encoding='utf-8') as f:
            m = re.search(r'modversion="([^"]+)"', f.read())
        return m.group(1) if m else '0'
    except OSError:
        return '0'


current = mod_version()


def dated(names, until):
    """Exceptions that hold only below modversion `until` (then the rule's last callers must be gone)."""
    return set(names) if version(current) < version(until) else set()


# (rule, pattern, file names it doesn't apply to, file-name prefixes it doesn't apply to, only these prefixes or None)
rules = [
    ('R1', re.compile(r'(\.Weapon\s*!=\s*null|Weapons\.Get\([^()]*\)\s*!=\s*null|\.Weapon\s*==\s*null)'), set(), (), None),
    ('R2', re.compile(r'(?<!Compat)\.FindPath\('), {'Compat.cs'}, (), None),
    ('R17', re.compile(r'AIObjectiveRepairItems\.ViableForRepair\('), {'Compat.cs'}, (), None),
    ('R3', re.compile(r'\bIsOwnOutpost\b'),
     {'WorldState.Places.cs'},
     ('HomeScope.',), None),
    ('R4', re.compile(r'\bIsLoadedFriendlyOutpost\b'), set(), (), ('HomeScope.',)),
    ('R5', re.compile(r'\bOursToTake\('), set(), ('Loadout.',), None),
    ('R8', re.compile(r'\bIsHostile\('), {'WorldState.Threats.cs'}, ('HomeScope.',), None),
    ('R9', re.compile(r'SettingsSection\(\s*"HomePort"'), {'Refuel.cs'}, (), None),
    ('R15', re.compile(r'\.Mode\s*=(?!=)\s*((AIObjectiveCombat\.)?CombatMode\.|\w+\.initialMode\b)'), {'CloseCombat.StandAside.cs', 'Casualty.cs'}, (), None),
    ('R16', re.compile(r'\bOutfit\.(PutOn|TakeOffInto)\('), {'AIObjectiveChangeClothes.cs', 'CombatGear.Restore.cs'}, (), None),
]

# R10/R11: file name -> (method, the call it must make, the rule and what is wrong without it).
MUST_CALL = {
    'Refuel.Spares.cs': ('PickSpare', re.compile(r'\bHomeScope\.MayDraw\('), 'R10', 'takes a spare without asking HomeScope.MayDraw'),
    'BuddyAid.Gear.cs': ('Fetchable', re.compile(r'\bHomeScope\.RescueSource\('), 'R11', 'takes rescue gear without asking HomeScope.RescueSource'),
    'RescueGate.cs': ('MayTake', re.compile(r'\bHomeScope\.RescueSource\('), 'R11', 'counts medicine without asking HomeScope.RescueSource'),
}

# R6: file name -> the storage choosers in it that must ask the ownership boundary.
CHOOSERS = {
    'Storage.Choosing.cs': ['Searchable'],
    'Storage.Reshelving.cs': ['NearestRefiller', 'BestTarget', 'MakeRoom'],
    'FloorSweep.cs': ['Candidate', 'CleanupTargetPostfix'],
    'Tidy.cs': ['TryStart'],
    'DivingGear.Stowing.cs': ['StowSuit'],
    'Precious.cs': ['ReturnItems'],
    'AmmoStock.Jobs.cs': ['ShelveEmpty', 'ShelfTakes'],
    'Armory.Returning.cs': ['ReturnWeapons'],
    'Extinguishers.cs': ['Start'],
    'TaskSpawner.Targets.cs': ['RevealTargets'],
    'Fabrication.cs': ['Usable'],
    'MedicalCrafting.Salvage.cs': ['WhyKept'],
    'Ownership.cs': ['PutPrefix', 'Refuses'],
    'Ownership.CarryBack.cs': ['ReturnContainer'],
    'CombatGear.Restore.cs': ['HomeOf'],  # 2.21.3 scenario gaps (row 15): the armour's home after a combat swap
}
ASKS_OWNERSHIP = re.compile(r'\b(MayStore|MayTidy|MaySalvage|GuardRefuses)\(|\bOwnership\.Refuses\(')
DECL = r'^\s*(?:(?:public|private|internal|protected|static|override|sealed|new)\s+)+[\w<>\[\],.?()]+\s+{}\s*\('


def body(text, name):
    """The text of method `name` (its parameters and body, block or expression), or None if it isn't declared here."""
    m = re.search(DECL.format(re.escape(name)), text, re.M)
    if not m:
        return None
    i, depth = m.end() - 1, 0
    while i < len(text):  # the parameter list
        depth += {'(': 1, ')': -1}.get(text[i], 0)
        i += 1
        if depth == 0:
            break
    rest = text[i:]
    arrow, brace = rest.find('=>'), rest.find('{')
    if arrow != -1 and (brace == -1 or arrow < brace):
        depth = 0
        for j, ch in enumerate(rest):
            depth += {'(': 1, '{': 1, ')': -1, '}': -1}.get(ch, 0)
            if ch == ';' and depth == 0:
                return text[m.start():i + j]
        return text[m.start():]
    depth = 0
    for j in range(brace, len(rest)):
        depth += {'{': 1, '}': -1}.get(rest[j], 0)
        if depth == 0:
            return text[m.start():i + j + 1]
    return text[m.start():]


R12 = re.compile(r'\b(IsOnPlayerTeam|TeamID)\b')
R12_BRANCH = ('TaskSpawner.Targets.cs', 'objective is AIObjectiveRescueAll')


def block_after(text, marker):
    """The braced block that follows `marker` (its first '{' to the matching '}'), or None if the marker isn't there."""
    at = text.find(marker)
    if at == -1:
        return None
    start = text.find('{', at)
    depth = 0
    for j in range(start, len(text)):
        depth += {'{': 1, '}': -1}.get(text[j], 0)
        if depth == 0:
            return text[start:j + 1]
    return text[start:]


R14 = re.compile(r'\bIsOnPlayerTeam\b')
R14_HOME = ('Foundation', 'Configuration', 'OurTeam.cs')


def code_only(text):
    return '\n'.join(line.split('//', 1)[0] for line in text.splitlines())


# R13: Domain/ keeps no mutable static state and doesn't read the game's clock or dice.
R13_STATIC = re.compile(r'\bstatic\b')
R13_NOT_FIELD = re.compile(r'\b(class|struct|enum|interface|record|delegate|void|operator|implicit|explicit|event|using|const)\b')
R13_MUTABLE = re.compile(r'\b(Dictionary|List|HashSet|Queue|Stack|SortedDictionary|SortedSet|SortedList|LinkedList|ConcurrentDictionary)\s*<')
R13_CALL = re.compile(r'\b(Timing|Rand)\.')
R13_STRING = re.compile(r'"(?:[^"\\]|\\.)*"')


def r13(name, text):
    """R13 findings of one Domain file (comments and string literals left out)."""
    out = []
    for n, line in enumerate(text.splitlines(), 1):
        code = R13_STRING.sub('""', line.split('//', 1)[0])
        if R13_CALL.search(code):
            out.append(f"R13 {name}:{n}: the game's clock or dice in Domain (take the time or the seed as a parameter): {line.strip()}")
        if not R13_STATIC.search(code) or R13_NOT_FIELD.search(code):
            continue
        end = re.search(r'=>|=|;|\{', code)
        if not end or end.group(0) in ('=>', '{'):
            continue  # a property or a body, not a field
        head = code[:end.start()]
        if '(' in head:
            continue  # a method or a constructor
        if not re.search(r'\breadonly\b', head):
            out.append(f'R13 {name}:{n}: a static field without readonly in Domain (const or static readonly only): {line.strip()}')
        elif R13_MUTABLE.search(head):
            out.append(f'R13 {name}:{n}: a static readonly mutable collection in Domain (declare an IReadOnly* type, or pass it in): {line.strip()}')
    return out


findings = []
files = sorted((os.path.join(d, n), n) for d, _, ns in os.walk(src) for n in ns if n.endswith('.cs'))
seen_files = set()
for path, name in files:
    with open(path, encoding='utf-8') as f:
        text = f.read()
    for n, line in enumerate(text.splitlines(), 1):
        code = line.split('//', 1)[0]
        for rule, rx, allowed, allowed_prefixes, only in rules:
            if name in allowed or name.startswith(allowed_prefixes):
                continue
            if only is not None and not name.startswith(only):
                continue
            if rx.search(code):
                findings.append(f'{rule} {name}:{n}: {line.strip()}')
    parts = os.path.normpath(path).split(os.sep)
    if tuple(parts[-3:]) != R14_HOME:
        for n, line in enumerate(text.splitlines(), 1):
            if R14.search(line.split('//', 1)[0]):
                findings.append(f'R14 {name}:{n}: vanilla IsOnPlayerTeam outside OurTeam.cs (Team2 enemies count; call .OnOurTeam()): {line.strip()}')
    if 'Domain' in parts:
        findings.extend(r13(name, text))
    if 'Medical' in parts and not name.startswith('Patients.'):
        for n, line in enumerate(text.splitlines(), 1):
            if R12.search(line.split('//', 1)[0]):
                findings.append(f'R12 {name}:{n}: a raw team check in Medical (ask Patients: KindOf/InCare/IsCrew/SameTeam): {line.strip()}')
    if name == R12_BRANCH[0]:
        seen_files.add(name)
        branch = block_after(text, R12_BRANCH[1])
        if branch is None:
            findings.append(f'R12 {name}: the rescue branch ({R12_BRANCH[1]}) not found (renamed? update R12_BRANCH in lint_cwp.py)')
        elif R12.search(code_only(branch)):
            findings.append(f'R12 {name}: the first-aid dispatch asks IsOnPlayerTeam/TeamID itself (ask Patients.SameTeam/InCare)')
    if name in CHOOSERS:
        seen_files.add(name)
    for method in CHOOSERS.get(name, []):
        b = body(text, method)
        if b is None:
            findings.append(f'R6 {name}: chooser {method} not found (renamed? update CHOOSERS in lint_cwp.py)')
        elif not ASKS_OWNERSHIP.search(code_only(b)):
            findings.append(f'R6 {name}: {method} chooses without asking HomeScope.MayStore/MayTidy/MaySalvage')
    if name in MUST_CALL:
        seen_files.add(name)
        method, call, rule, wrong = MUST_CALL[name]
        b = body(text, method)
        if b is None:
            findings.append(f'{rule} {name}: {method} not found (renamed? update MUST_CALL in lint_cwp.py)')
        elif not call.search(code_only(b)):
            findings.append(f'{rule} {name}: {method} {wrong}')
    if name == 'Storage.Choosing.cs':
        b = body(text, 'FindContainerPrefix')
        b = code_only(b) if b else ''
        check, fallback = b.find('Ownership.Refuses('), b.find('return true')
        if check == -1 or (fallback != -1 and fallback < check):
            findings.append('R7 Storage.Choosing.cs: FindContainerPrefix can hand back to vanilla before asking Ownership.Refuses')
for name in sorted((set(CHOOSERS) | set(MUST_CALL) | {R12_BRANCH[0]}) - seen_files):
    findings.append(f'R6 {name}: file not found (renamed? update CHOOSERS in lint_cwp.py)')
for x in findings:
    print(x)
print(f'LINT files={len(files)} findings={len(findings)}')
sys.exit(1 if findings else 0)
