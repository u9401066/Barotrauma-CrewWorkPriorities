"""Static regression rules for CrewWorkPriorities (no test suite exists; the game can't run here).

Rules (each one is a bug that shipped once, or a boundary a design keeps):
  R1  WeaponInfo is never null: Weapons.Get() returns an info object for every prefab (WeaponLike=false when it isn't
      one). `facts.Weapon != null` / `Weapons.Get(x) != null` as a "is it a weapon" test made every item an Armory item
      in 2.6 (zoned storage). Use `?.IsWeapon == true` / `?.WeaponLike == true`.
  R2  PathFinder.FindPath must go through Compat.FindPath: LuaCs compiles against its own (older) publicized game, the
      signature differs (startHull) -> 2.6.0 failed to compile in game / would throw MissingMethodException.
  R2b (2.21.2.1; was R17 until 2.22.2, which gave R17 to the ItemList ratchet) AIObjectiveRepairItems.ViableForRepair
      only through Compat.ViableForRepair: 1.15.40 dropped its allowInFriendlySubs parameter (always false), which would
      stop home upkeep on our own outpost.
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
  R9  (2.20.6) 2.20.5's <HomePort> section has one place: SettingsSection("HomePort" appears only in Refuel.cs (the
      machine upkeep's module; since 2.27.0 it only retires the nine attributes). A second one would say it twice.
  R10 (2.20.6) The machine upkeep takes a spare only as the ownership boundary allows: Refuel.PickSpare asks
      DockGate.May (HomeScope.MayDraw until 2.27.0; a station machine's ordinary swap never empties the sub's tanks, nor the other way round).
  R11 (2.20.6) What the crew takes for a rescue goes through one rule, HomeScope.RescueSource (the side of the dock
      vanilla's search looks on, then the ownership boundary for a rescue). Asking anything else again counts the sub's
      stock for a patient in the station (the give-up loop) or the station's cabinet as the sub's. 2.22.10.2 K1: the one
      place is SupplySource.Facts (Logistics/Supply/SupplySource.Judge.cs), which BuddyAid's gear filter (was Fetchable)
      and the rescue gate (was MayTake) now ask.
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
2.22.2 (SPEC-2.22.2 §3, ADDENDUM §3.2, §8, §9.1, §11.3, §24.5). Ratchets: the count over the whole source may not rise
above its baseline in tools/ratchet.txt (the integrator lowers the baseline at each merge; a package only lowers counts):
  R14 ratchet  .OnOurTeam() and IsFriendly( outside Crew/Identity/Sides.cs and OurTeam.cs (friend or foe through Sides).
  R17 ratchet  Item.ItemList outside Crew/Ledger (the per-second walk is ItemScan's).
  R18 ratchet  WorldState.Refresh() called inside a patch method (…Prefix / …Postfix / …Finalizer).
  R19 ratchet  in the hot paths of tools/hotpaths.txt: lambdas, .Where( .Any( .Select( .ToList( new List<.
  R20 ratchet  a raw module timer ("if (now - last < gap) return;" / "if (now < next) return;"): use Cadence.Due.
  R21 error    an objective's Identifier is assigned only in Board/Execution/Labels.cs.
  R22 error    DebugConsole.NewMessage only in Foundation/Diagnostics/Log.cs; ratchet: Log.Line( calls (the sweep's
               unclassified lines, to become Log.Problem/Key/Detail).
  R23 ratchet  Leases.Request( outside Board/ (a new feature doesn't pick a bot itself).
  R24 error    Weights' Override("name", value) only under tools/replay/ (never in the mod).
  R25 ratchet  SetActive(true on a machine and .Combine( on items outside Foundation/Safety/ItemLedger.cs (the ledger's own
               ItemLedger.Combine( call sites and the Domain's Risk.Combine( are not item combines).
  R26 ratchet  outside Integrations/, a string literal equal to a mod identifier (any adapter's package names, workshop
               ids and owns, read from CrewWorkPriorities/Integrations/*/integration.xml and neighbours.xml).
2.22.3 (SPEC-2.22.3 §3.1, C0):
  R28 ratchet  a client-only vanilla type outside an `#if CLIENT` region (GUI, GUI*, RectTransform, GameMain.Client,
               GameClient, PlayerInput, SpriteBatch, ScalableFont; Anchor./Pivot. only as the enum's member access, since
               CWP has its own Anchor members): the DedicatedServer build and a client without the window must never see
               them. Lexical: #if CLIENT / #else / #elif / #endif nesting per file; baseline 0.
2.22.4 (SPEC-2.22.4 §3.1, §3.3, §3.6, §12.1, C0):
  R29 ratchet  the old ship flags read outside their owners: WorldState.InCombat, WorldState.Boarded, DamageControl.Active,
               FireFighting.Active outside Crew/Situation/WorldState*.cs and App/ShipSignalSource.cs (the ship mode reads
               them there; new readers ask ShipMode). The count may only fall.
  R30 ratchet  a lease's state written outside Board/Leases/Leases.Mirror.cs ("State = LeaseState.X"; Leases.SetState
               checks it against the lease mirror). K2 moves the four writes: target 0.
  R31 ratchet  the 2.17.1 base-first path (P0, D1): Dispatch.Settings.Enabled anywhere, Settings.Enabled in
               DamageControl/Dispatch/, Legacy( in Dispatch.Rank.cs. K4 deletes it: target 0.
  R32 error    Random or Rand. in Foundation/Modules/ (the frame driver, the phases, the spread jobs and Cadence's offsets
               are deterministic: rates stay exact).
2.22.6 (SPEC-2.22.6 §4, C0; the spec calls it R32, which was already this file's Random rule):
  R33 ratchet  a medical owner pick: RosterSweep.Claim( or Leases.Request( in Medical/ or Teamwork/Assistance/ on a line
               not tagged "// R23 legacy rescueboard" (on the same line or the line before). The board picks the bot; the
               old paths stay only behind rescueboard=false, tagged. Target 0 by the K3/K4/K1 merges.
2.22.7 (SPEC-2.22.7 §4.4, C0; the spec calls it R33, which 2.22.6 already took):
  R34 ratchet  a logistics owner pick: RosterSweep.Claim( or Leases.Request( in Logistics/, Combat/AmmoStock/,
               Combat/Armory/, Combat/Turrets/TurretAmmo*, Combat/Husks/, Teamwork/Lending/, Work/Fabrication/,
               DamageControl/Fire/Extinguishers*, Work/Loadout/ on a line not tagged "// R34 legacy jobswave2" (on the same
               line or the line before). BoardJobs wave 2 picks the bot; the old picks stay only behind jobswave2=false,
               tagged. Recorded at C0 (17 claims + 1 request); target 0 by the last 2.22.7 package merge.
2.22.8 (SPEC-2.22.8 §3.6, §4.4, C0; the spec's R35, D-8.20):
  R35 ratchet  a damage-control or teamwork claim: RosterSweep.Claim(, a ClaimBook's .Hold( (book.Hold(, ClaimBook.Hold(),
               new ClaimBook( or Leases.Request( in DamageControl/Fire/ (not Extinguishers*, R34's), DamageControl/Doors/,
               DamageControl/Pressure/, DamageControl/Recovery/Recovery.Doors, DamageControl/Reactor/, DamageControl/Foam/,
               DamageControl/Repairs/, DamageControl/Dispatch/, Navigation/Doorways/, Teamwork/Assistance/, Duties/Investigation/,
               Escort/Order/ on a line not tagged "// R35 legacy <switch>" or "// R23 legacy rescueboard" (on the same line or
               the line before). The board picks; the old picks stay only behind fireboard/doorboard/reactorowner/weldboard/
               helpboard/damageboard=false, tagged. Recorded at C0 (12 sites); 0 after the 2.22.8 merges (the target).
2.22.9 (SPEC-2.22.9 §4.4, C0; D-9.13):
  R36 ratchet  an old-path symbol outside Foundation/Configuration/: Fixes.<field> where the field is built by
               Fixes.Retire( (read from Foundation/Configuration/Fixes*.cs), LegacyRound, KeepInLegacy, a three-argument
               WorkBoard.Guard( (top-level commas counted across lines), FreeNeed.Legacy(, legacyFree, FellBackFor(,
               BoardJobs.Legacy(, LegacyClaim, RosterSweep.Claim(, PickWithFloor(, ClaimBook, ShadowAppraise, on a line
               not tagged "// R36 kept <key> 2.22.10" (on the same line or the line before). Comments and strings do not
               count. Recorded at C0; the packages delete the reads; target 0 at the 2.22.9 settle, or the kept count.
2.22.10 (SPEC-2.22.10 §3.2, §3.4, §4.4, C0):
  R20 (amended) a line tagged "// R20 instance: <why>" (a per-entity or per-objective field, not a module timer) or
               "// R20 hold: <why>" (a dwell, hysteresis or cache-age condition) on the same line or the line before is
               not counted; Foundation/Modules/Cadence.cs and Foundation/Diagnostics/Perf.cs are exempt by file (Cadence.Due
               and Cadence.DueNow are the timers). Life-critical sites move to Cadence.DueNow (no offset).
  R37 ratchet  NtBridge.Present outside Integrations/ and Dev/ on a line not tagged "// R37 nt-presence: <why>" (same line or
               the line before): call sites ask Capabilities.Has; target 0 (D-10.11).
  R38 ratchet  .AddObjective( outside Board/Execution/ and Dev/ on a line not tagged "// V1 reflex: <why>" (self-safety:
               leave fire/blast/hazard, air pocket, cower), "// V1 order: <why>" (answering a player's order) or "// V1 grant:
               <why>" (an objective a board grant starts, bound by Executor.Bind) on the same line or the line before. The
               board is the only broker (V1); owner picks become BoardJobs. Target 0.
  R39 ratchet  a bool member named Calm, Quiet or Crisis outside Board/Ship/ and Domain/Ship/: the ship-wide questions are
               ShipMode.Gate(ShipGate) (2.22.10 §3.6).
2.22.10.2 (SPEC-2.22.10.2 K1, the scope proposal's WP-A):
  R40 ratchet  a supply decision of its own: outside Logistics/Supply/ and Domain/Supply/, a line that decides a lock or an
               ownership (.ParentInventory.Locked / ?.Locked, Armory.IsLocked(, HomeScope.RescueSource( / RescueAcross( /
               MayDraw(, Loadout.IsRestockSource(, .Illegitimate) in a file that also scans the item list (Item.ItemList,
               ItemScan.World, ItemScan.ByPrefab(, ItemScan.Tagged(). Comments and strings do not count. The count may only
               fall; baseline in tools/ratchet.txt, set by the integrator at the 2.22.10.2 merges (73).
2.25.1:
  R41 error    Timing.TotalTime and TotalTimeUnpaused only in Foundation/Modules/GameClock.cs: vanilla's TotalTime runs on while
               a single-player game is paused, so jobs ended as stuck and questions ran out in the pause menu. GameClock.Now is
               CWP's clock; GameClock.Real for what goes on in a pause (the console's budget); GameClock.Since asks a vanilla field kept in TotalTime.
2.26.0 (one engine, several crews; E1):
  R43 error    MayDraw( only in HomeScope*.cs and Dev/ (2.27.0): what crosses the dock is DockGate.May's (DockGate.cs). Nine
               takers with a rule each let one count as coming what another refused, and neither carried, made nor bought it.
  R42 ratchet  Submarine.MainSub (or MainSubs) outside Dev/: the game has one "main sub", but with two crews each has its own
               (an enemy's, the other PvP team's), so code that names it can only ever act for ours. Take the sub you are given
               (a parameter, the bot's, the item's or the room's Submarine), ask HomeScope or WorldState.IsCrewSub. Comments and
               strings do not count. Its sister, the static fields that hold a crew's state (CWP130), needs types: it is
               inspect.ps1 check's CREWS line (tools/crews).
2.27.0 (M20; R43 to R45 are other packages'):
  R46 error    ContentPackageManager.EnabledPackages outside Foundation/Compatibility/Facts/Mods.cs: one snapshot of the player's mods,
               so everything agrees on which are there and finds a renamed one the same way. Ask Mods (All, Of, Enabled).
2.22.10 settle (SPEC-2.22.10 §3.2, D-10.22, acceptance S2): the ratchets at 0 are hard rules (HARD below): any site is an
  error in a whole-source run and in a scoped run, and they have no baseline in tools/ratchet.txt (kept there as history
  comments): R18 R20 R25 R26 R28 R30 R31 R33 R34 R35 R36 R37 R39. Their exemption tags stay ("// R20 instance:"/"hold:",
  "// R36 kept <key> 2.22.10", "// R37 nt-presence:"); R33-R35 have no tag left.
Exceptions match by file name (R14: by path). Usage: python lint_cwp.py <CSharp/Shared dir>   (exit 1 on findings)
Scoped run (2.22.7, the pre-commit hook; the rules are the same):
  python lint_cwp.py <CSharp/Shared dir> --files <list> [--new <dir>] [--old <dir>]
  <list> is a UTF-8 file of paths relative to <CSharp/Shared dir>, one per line (the changed files; a deleted one too).
  The hook lists a file of tools/devtest/ (the test harness, 2.27.0) as Dev/<file>, where -DevTest puts it; a whole-source run
  reads the mod only. The error rules run on those files only. Their text is read from --new <dir>/<path> (a snapshot, e.g. the staged
  version) or else from <CSharp/Shared dir>. The ratchets are not compared with tools/ratchet.txt: each counted rule is
  counted in the old versions (--old <dir>/<path>; a missing file counts 0) and in the new versions of those files only,
  and an increase fails (`RATCHET delta ...`). Without --old the ratchets are only counted. The whole-source checks
  (a CHOOSERS/MUST_CALL file missing, a hotpaths.txt entry not found) report only what the changed files removed.
The rules that need types (2.22.0: CWP100, no float literal in (59, 60) outside Foundation/Priorities/Bands.cs)
are not regexes here: they run on the compiler's semantic model in
tools/inspect/Analyzers.cs, inside `inspect.ps1 check` (the pre-commit hook's INSPECT check, and check-all).
"""
import os
import re
import sys

args, options = [], {}
argv = iter(sys.argv[1:])
for a in argv:
    if a in ('--files', '--new', '--old'):
        options[a] = next(argv, '')
    else:
        args.append(a)
src = args[0] if args else '.'
SCOPED = '--files' in options
NEW_DIR = options.get('--new')
OLD_DIR = options.get('--old')
listed = []
if SCOPED:
    with open(options['--files'], encoding='utf-8-sig') as f:
        listed = [line.strip().replace('\\', '/') for line in f if line.strip()]


def read_new(path):
    """The text the error rules and the new counts see: the --new snapshot of a scoped run, else the file."""
    if NEW_DIR:
        path = os.path.join(NEW_DIR, os.path.relpath(path, src))
    with open(path, encoding='utf-8') as f:
        return f.read()


def new_exists(rel_path):
    return os.path.isfile(os.path.join(NEW_DIR or src, rel_path))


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
    ('R2b', re.compile(r'AIObjectiveRepairItems\.ViableForRepair\('), {'Compat.cs'}, (), None),
    ('R3', re.compile(r'\bIsOwnOutpost\b'),
     {'WorldState.Places.cs'},
     ('HomeScope.',), None),
    ('R4', re.compile(r'\bIsLoadedFriendlyOutpost\b'), set(), (), ('HomeScope.',)),
    ('R5', re.compile(r'\bOursToTake\('), set(), ('Loadout.',), None),
    ('R8', re.compile(r'\bIsHostile\('), {'WorldState.Threats.cs'}, ('HomeScope.',), None),
    ('R9', re.compile(r'SettingsSection\(\s*"HomePort"'), {'Refuel.cs'}, (), None),
    ('R15', re.compile(r'\.Mode\s*=(?!=)\s*((AIObjectiveCombat\.)?CombatMode\.|\w+\.initialMode\b)'), {'CloseCombat.StandAside.cs', 'Casualty.cs'}, (), None),
    ('R41', re.compile(r'\bTiming\.TotalTime(Unpaused)?\b'), {'GameClock.cs'}, (), None),
    ('R43', re.compile(r'\bMayDraw\('), {'DockGate.cs'}, ('HomeScope.', 'DevTest.'), None),
    ('R16', re.compile(r'\bOutfit\.(PutOn|TakeOffInto)\('), {'AIObjectiveChangeClothes.cs', 'CombatGear.Restore.cs'}, (), None),
]

# R10/R11: file name -> (method, the call it must make, the rule and what is wrong without it).
MUST_CALL = {
    'Refuel.Spares.cs': ('PickSpare', re.compile(r'\bDockGate\.May\('), 'R10', 'takes a spare without asking DockGate.May'),
    # 2.22.10.2 K1: BuddyAid.Fetchable and RescueGate.MayTake were merged into the one supply rule's facts.
    'SupplySource.Judge.cs': ('Facts', re.compile(r'\bHomeScope\.RescueSource\('), 'R11', 'judges rescue supplies without asking HomeScope.RescueSource'),
}

# R6: file name -> the storage choosers in it that must ask the ownership boundary.
CHOOSERS = {
    'Storage.Choosing.cs': ['Searchable'],
    'Storage.Reshelving.cs': ['NearestRefiller', 'MakeRoom'],
    'FloorSweep.cs': ['Candidate', 'CleanupTargetPostfix'],
    'Tidy.cs': ['TryStart'],
    'DivingGear.Stowing.cs': ['StowSuit'],
    'Precious.cs': ['ReturnItems'],
    'AmmoStock.Jobs.cs': ['ShelveEmpty', 'ShelfTakes'],
    'Armory.Returning.cs': ['ReturnWeapons'],
    'Extinguishers.cs': ['Start'],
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
if SCOPED:
    # The changed files that still exist (a deleted one only lowers the old counts below).
    files = sorted((os.path.join(src, *r.split('/')), r.rsplit('/', 1)[-1]) for r in listed
                   if r.endswith('.cs') and new_exists(r))
else:
    files = sorted((os.path.join(d, n), n) for d, _, ns in os.walk(src) for n in ns if n.endswith('.cs'))
seen_files = set()
for path, name in files:
    text = read_new(path)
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
required = set(CHOOSERS) | set(MUST_CALL) | {R12_BRANCH[0]}
if SCOPED:  # only what the changed files took away: a listed file of that name that no longer exists
    required &= {r.rsplit('/', 1)[-1] for r in listed if not new_exists(r)}
for name in sorted(required - seen_files):
    findings.append(f'R6 {name}: file not found (renamed? update CHOOSERS in lint_cwp.py)')
# ---- 2.22.2 (C0): the ratchets and the new error rules ----
TOOLS = os.path.dirname(os.path.abspath(__file__))
MOD = os.path.normpath(os.path.join(src, '..', '..'))


def ratchet_baselines():
    out = {}
    try:
        with open(os.path.join(TOOLS, 'ratchet.txt'), encoding='utf-8') as f:
            for line in f:
                line = line.split('#', 1)[0].split()
                if len(line) >= 2:
                    out[line[0]] = int(line[1])
    except OSError:
        pass
    return out


def rel(path):
    return os.path.relpath(path, src).replace(os.sep, '/')


def strip_strings(line):
    return R13_STRING.sub('""', line.split('//', 1)[0])


def mod_identifiers():
    ids = set()
    for d in sorted(os.listdir(os.path.join(MOD, 'Integrations'))) if os.path.isdir(os.path.join(MOD, 'Integrations')) else []:
        p = os.path.join(MOD, 'Integrations', d)
        p = os.path.join(p, 'integration.xml') if os.path.isdir(p) else p
        if not os.path.isfile(p):
            continue
        with open(p, encoding='utf-8') as f:
            text = f.read()
        for attr in ('packages', 'workshop', 'owns'):
            for m in re.finditer(attr + r'="([^"]*)"', re.sub(r'<!--.*?-->', '', text, flags=re.S)):
                ids.update(x.strip().replace('&amp;', '&') for x in m.group(1).split(',') if x.strip())
    return ids


R14_RATCHET = re.compile(r'\.OnOurTeam\(\)|\bIsFriendly\(')
R17_ITEMLIST = re.compile(r'\bItem\.ItemList\b')
R18_REFRESH = re.compile(r'\bWorldState\.Refresh\(\)')
R18_PATCH = re.compile(r'^\s*(?:(?:public|private|internal|protected|static)\s+)+[\w<>\[\],.?]+\s+(\w+(?:Prefix|Postfix|Finalizer))\s*\(', re.M)
R19_HOT = re.compile(r'=>|\.Where\(|\.Any\(|\.Select\(|\.ToList\(|new List<')
R20_TIMER = re.compile(r'if\s*\(\s*(?:now|Timing\.TotalTime)\s*(?:-\s*[\w.]+\s*<|<)\s*[\w.]+\s*\)\s*(?:\{\s*)?return\b')
R21_IDENT = re.compile(r'\.Identifier\s*=(?!=)')
R46_PACKAGES = re.compile(r'\bEnabledPackages\b')
R22_CONSOLE = re.compile(r'\bDebugConsole\.NewMessage\(')
R22_LINE = re.compile(r'\bLog\.Line\(')
R23_REQUEST = re.compile(r'\bLeases\.Request\(')
R24_OVERRIDE = re.compile(r'\.Override\(\s*"')
R25_REMOVE = re.compile(r'\.SetActive\(\s*true\b|(?<!Path)(?<!HashCode)(?<!Delegate)(?<!Derivation)(?<!Risk)(?<!ItemLedger)\.Combine\(')
STRING_LITERAL = re.compile(r'"((?:[^"\\]|\\.)*)"')
R28_CLIENT = re.compile(r'\bGUI\b|\bGUI[A-Z]\w*|\bRectTransform\b|(?<![\w.])(?:Anchor|Pivot)\.[A-Z]|\bGameMain\.Client\b|\bGameClient\b|\bPlayerInput\b|\bSpriteBatch\b|\bScalableFont\b')
R28_IF = re.compile(r'^\s*#\s*(if|elif|else|endif)\b\s*(.*)$')
R29_FLAGS = re.compile(r'\bWorldState\.InCombat\b|\bWorldState\.Boarded\b|\bDamageControl\.Active\b|\bFireFighting\.Active\b')
R30_LEASE = re.compile(r'\bState\s*=(?!=)\s*LeaseState\.')
R31_ANY = re.compile(r'\bDispatch\.Settings\.Enabled\b')
R31_DISPATCH = re.compile(r'(?<![\w.])Settings\.Enabled\b')
R31_RANK = re.compile(r'\bLegacy\(')
R32_RANDOM = re.compile(r'\bRandom\b|\bRand\.')
R33_PICK = re.compile(r'\bRosterSweep\.Claim\(|\bLeases\.Request\(')
R34_PATHS = ('Logistics/', 'Combat/AmmoStock/', 'Combat/Armory/', 'Combat/Turrets/TurretAmmo', 'Combat/Husks/',
             'Teamwork/Lending/', 'Work/Fabrication/', 'DamageControl/Fire/Extinguishers', 'Work/Loadout/')
R35_PICK = re.compile(r'\bRosterSweep\.Claim\(|\b\w*[Bb]ook\.Hold\(|\bnew ClaimBook\(|\bLeases\.Request\(')
R35_PATHS = ('DamageControl/Fire/', 'DamageControl/Doors/', 'DamageControl/Pressure/', 'DamageControl/Recovery/Recovery.Doors',
             'DamageControl/Reactor/', 'DamageControl/Foam/', 'DamageControl/Repairs/', 'DamageControl/Dispatch/',
             'Navigation/Doorways/', 'Teamwork/Assistance/', 'Duties/Investigation/', 'Escort/Order/')
# 2.22.9 settle (SPEC-2.22.9 §4.4, S2): R33/R34/R35 lost their own tag exemptions ("// R23 legacy rescueboard",
# "// R34 legacy jobswave2", "// R35 legacy <switch>"); only a kept Tier B site's "// R36 kept <key> 2.22.10" exempts a line.
R36_TAG = '// R36 kept '
R36_SYMBOLS = re.compile(r'\bLegacyRound\b|\bKeepInLegacy\b|\bFreeNeed\.Legacy\(|\blegacyFree\b|\bFellBackFor\(|\bBoardJobs\.Legacy\('
                         r'|\bLegacyClaim\b|\bRosterSweep\.Claim\(|\bPickWithFloor\(|\bClaimBook\b|\bShadowAppraise\b')
R36_FIXES = re.compile(r'\bFixes\.(\w+)\b')
R36_GUARD = re.compile(r'\bWorkBoard\.Guard\(')
# 2.22.10 (C0, SPEC-2.22.10 §3.4, §4.4): R20's exemptions; R37 (NtBridge.Present), R38 (V1: AddObjective), R39 (Calm/Quiet).
R20_TAGS = ('// R20 instance:', '// R20 hold:')
R20_FILES = ('Foundation/Modules/Cadence.cs', 'Foundation/Diagnostics/Perf.cs')
R37_PRESENT = re.compile(r'\bNtBridge\.Present\b')
R37_TAG = '// R37 nt-presence:'
# R38: Ref R138 (spec R-10.4, idea only): FakeFishGames/Barotrauma v1.15.40.0 AIObjectiveManager.cs :108-131, AddObjective
# replaces any objective of the same type, so a direct add outside the executor bypasses the board (V1).
R38_ADD = re.compile(r'\.AddObjective\(')
R38_TAGS = ('// V1 reflex:', '// V1 order:', '// V1 grant:')
# Methods and properties (a data field named Quiet is not a ship question, also when it lives in a CrewState and is reached
# through "=> ref Mine.Quiet": 2.26.0).
R39_MEMBER = re.compile(r'\bbool\s+(Calm|Quiet|Crisis)\b\s*(?:\(|=>(?!\s*ref\s+(?:Mine|Lasting)\.\1\s*;)|\{|$)')
# 2.22.10.2 (K1): R40, a supply decision outside the one supply source (see the header).
R40_SCAN = re.compile(r'\bItem\.ItemList\b|\bItemScan\.(?:World\b|ByPrefab\(|Tagged\()')
R40_DECIDE = re.compile(r'\.ParentInventory\??\.Locked\b|\bArmory\.IsLocked\(|\bHomeScope\.(?:RescueSource|RescueAcross|MayDraw)\(|\bLoadout\.IsRestockSource\(|\.Illegitimate\b')
R40_PATHS = ('Logistics/Supply/', 'Domain/Supply/')
# 2.26.0 (E1): R42, the one "main sub" of the game (see the header).
R42_MAINSUB = re.compile(r'\bSubmarine\.MainSubs?\b')
# What to do instead, said with a ratchet that went up.
HINTS = {
    'R42': "a second crew has a main sub of its own: take the sub you are given (a parameter, the bot's, the item's or the room's "
           'Submarine), or ask HomeScope / WorldState.IsCrewSub',
}
# A new ratchet whose baseline the integrator sets at the package's merge: counted, not compared, in a whole-source run.
PENDING_BASELINE = ()  # empty: R40's baseline was set at the 2.22.10.2 merges


def retired_fields():
    """The Fixes fields built by Fixes.Retire( (2.22.9 C0), read from Foundation/Configuration/Fixes*.cs."""
    names = set()
    folder = os.path.join(src, 'Foundation', 'Configuration')
    for f in sorted(os.listdir(folder)) if os.path.isdir(folder) else []:
        if f.startswith('Fixes') and f.endswith('.cs'):
            with open(os.path.join(folder, f), encoding='utf-8') as fh:
                names.update(re.findall(r'\bSwitch\s+(\w+)\s*=\s*Retire\(', fh.read()))
    return names


def guard_args(text, start):
    """The top-level argument count of the call whose '(' is at text[start] (strings and comments skipped)."""
    depth, commas, i, n = 0, 0, start, len(text)
    while i < n:
        c = text[i]
        if c == '/' and text.startswith('//', i):
            i = text.find('\n', i)
            if i < 0:
                break
            continue
        if c == '"':
            i += 1
            while i < n and text[i] != '"':
                i += 2 if text[i] == '\\' else 1
        elif c in '([{':
            depth += 1
        elif c in ')]}':
            depth -= 1
            if depth == 0:
                return commas + 1
        elif c == ',' and depth == 1:
            commas += 1
        i += 1
    return commas + 1


RETIRED_FIELDS = retired_fields()

idents = mod_identifiers()
hot = {}
try:
    with open(os.path.join(TOOLS, 'hotpaths.txt'), encoding='utf-8') as f:
        for line in f:
            line = line.split('#', 1)[0].strip()
            if '.' in line:
                cls, method = line.rsplit('.', 1)
                hot.setdefault(cls, []).append(method)
except OSError:
    pass
def scan(file_list, read):
    """The ratchet counts and the line rules of these files (read(path) gives a text, or None to skip the file)."""
    counts = {k: 0 for k in ('R14', 'R17', 'R18', 'R19', 'R20', 'R22', 'R23', 'R25', 'R26', 'R28', 'R29', 'R30', 'R31', 'R33', 'R34', 'R35', 'R36', 'R37', 'R38', 'R39', 'R40', 'R42')}
    r28_where, errs, hot_found, sites = [], [], set(), {}
    for path, name in file_list:
        text = read(path)
        if text is None:
            continue
        r = rel(path)
        lines = text.splitlines()
        r40_scans = not r.startswith(R40_PATHS) and any(R40_SCAN.search(strip_strings(x)) for x in lines)
        branches = []  # per open #if: is this branch the client's (#if CLIENT, true part)
        for n, line in enumerate(lines, 1):
            code = line.split('//', 1)[0]
            bare = strip_strings(line)
            directive = R28_IF.match(code)
            if directive:
                kind, cond = directive.group(1), directive.group(2).strip()
                if kind == 'if':
                    branches.append(cond == 'CLIENT')
                elif kind in ('elif', 'else') and branches:
                    branches[-1] = False
                elif kind == 'endif' and branches:
                    branches.pop()
                continue
            if not any(branches) and R28_CLIENT.search(bare):
                counts['R28'] += 1
                r28_where.append(f'R28 {name}:{n}: a client-only type outside #if CLIENT: {line.strip()}')
            if R14_RATCHET.search(bare) and not r.endswith(('Crew/Identity/Sides.cs', 'Foundation/Configuration/OurTeam.cs')):
                counts['R14'] += len(R14_RATCHET.findall(bare))
            if R17_ITEMLIST.search(bare) and not r.startswith('Crew/Ledger/'):
                counts['R17'] += 1
            prev = lines[n - 2] if n >= 2 else ''
            if R20_TIMER.search(bare) and r not in R20_FILES and not any(t in line or t in prev for t in R20_TAGS):
                counts['R20'] += 1
            if R37_PRESENT.search(bare) and not r.startswith(('Integrations/', 'Dev/')) and R37_TAG not in line and R37_TAG not in prev:
                counts['R37'] += len(R37_PRESENT.findall(bare))
            if R38_ADD.search(bare) and not r.startswith(('Board/Execution/', 'Dev/')) and not any(t in line or t in prev for t in R38_TAGS):
                counts['R38'] += len(R38_ADD.findall(bare))
            if R39_MEMBER.search(code) and not r.startswith(('Board/Ship/', 'Domain/Ship/')):
                counts['R39'] += 1
            if r40_scans and R40_DECIDE.search(bare):
                counts['R40'] += 1
            if not r.startswith('Dev/') and R42_MAINSUB.search(bare):
                counts['R42'] += len(R42_MAINSUB.findall(bare))
                sites.setdefault('R42', []).append((r, n, line.strip()))
            if not (r.startswith('Crew/Situation/WorldState') or r == 'App/ShipSignalSource.cs'):
                counts['R29'] += len(R29_FLAGS.findall(bare))
            if R30_LEASE.search(bare) and r != 'Board/Leases/Leases.Mirror.cs':
                counts['R30'] += 1
            counts['R31'] += len(R31_ANY.findall(bare))
            if r.startswith('DamageControl/Dispatch/'):
                counts['R31'] += len(R31_DISPATCH.findall(bare))
            if r == 'DamageControl/Dispatch/Dispatch.Rank.cs':
                counts['R31'] += len(R31_RANK.findall(bare))
            if r.startswith('Foundation/Modules/') and R32_RANDOM.search(bare):
                errs.append(f'R32 {name}:{n}: Random in Foundation/Modules (the driver, phases, spread jobs and timer offsets are deterministic): {line.strip()}')
            if R21_IDENT.search(bare) and not r.endswith('Board/Execution/Labels.cs'):
                errs.append(f'R21 {name}:{n}: an objective identifier assigned outside Labels.cs: {line.strip()}')
            if R46_PACKAGES.search(bare) and not r.endswith('Foundation/Compatibility/Facts/Mods.cs'):
                errs.append(f'R46 {name}:{n}: the enabled packages are asked of the game only in Mods.cs: {line.strip()}')
            if R22_CONSOLE.search(bare) and not r.endswith('Foundation/Diagnostics/Log.cs'):
                errs.append(f'R22 {name}:{n}: DebugConsole.NewMessage outside Log.cs (call Log.Problem/Key/Detail): {line.strip()}')
            if R22_LINE.search(bare):
                counts['R22'] += len(R22_LINE.findall(bare))
            if R23_REQUEST.search(bare) and not r.startswith('Board/'):
                counts['R23'] += 1
            kept = R36_TAG in line or (n >= 2 and R36_TAG in lines[n - 2])
            if r.startswith(('Medical/', 'Teamwork/Assistance/')) and R33_PICK.search(bare) and not kept:
                counts['R33'] += 1
            if r.startswith(R34_PATHS) and R33_PICK.search(bare) and not kept:
                counts['R34'] += 1
            if r.startswith(R35_PATHS) and not r.startswith('DamageControl/Fire/Extinguishers') and R35_PICK.search(bare) and not kept:
                counts['R35'] += 1
            if not r.startswith('Foundation/Configuration/') and not kept:
                counts['R36'] += len(R36_SYMBOLS.findall(bare))
                counts['R36'] += sum(1 for f in R36_FIXES.findall(bare) if f in RETIRED_FIELDS and f != 'ShadowAppraise')
            if R24_OVERRIDE.search(code) and name != 'Weights.cs':
                errs.append(f'R24 {name}:{n}: Weights.Override in the mod (only tools/replay may override weights): {line.strip()}')
            if R25_REMOVE.search(bare) and not r.endswith('Foundation/Safety/ItemLedger.cs'):
                counts['R25'] += 1
            if not r.startswith('Integrations/') and idents:
                for lit in STRING_LITERAL.findall(code):
                    if lit in idents:
                        counts['R26'] += 1
        if not r.startswith('Foundation/Configuration/'):
            for m in R36_GUARD.finditer(text):
                at = text.count('\n', 0, m.start())
                tagged = R36_TAG in lines[at] or (at >= 1 and R36_TAG in lines[at - 1]) if at < len(lines) else False
                if not tagged and not lines[at].lstrip().startswith('//') and guard_args(text, m.end() - 1) == 3:
                    counts['R36'] += 1
        for m in R18_PATCH.finditer(text):
            b = body(text, m.group(1))
            if b:
                counts['R18'] += len(R18_REFRESH.findall(code_only(b)))
        # 2.22.5 (C0): an entry may also name a nested class by its own file ("Boarding.Water.Tick" is looked for in
        # Boarding.Water.cs only), besides <Class>.<Method> in Class.cs or Class.<Part>.cs.
        cls = name.split('.')[0]
        nested = name[:-3] if name.endswith('.cs') and name.count('.') > 1 else None
        for key, method in [(cls, m) for m in hot.get(cls, [])] + [(nested, m) for m in hot.get(nested, [])]:
            b = body(text, method)
            if b is None:
                continue
            hot_found.add(f'{key}.{method}')
            b = code_only(b)
            params_end = b.find(')')
            arrow = b.find('=>', params_end)
            brace = b.find('{', params_end)
            n_hot = len(R19_HOT.findall(R13_STRING.sub('""', b)))
            if arrow != -1 and (brace == -1 or arrow < brace):
                n_hot -= 1  # the expression body's own arrow
            counts['R19'] += max(0, n_hot)
    return counts, r28_where, errs, hot_found, sites


def read_old(path):
    """The old version of a changed file (scoped run with --old), or None when it didn't exist."""
    old = os.path.join(OLD_DIR, os.path.relpath(path, src))
    if not os.path.isfile(old):
        return None
    with open(old, encoding='utf-8') as f:
        return f.read()


# 2.22.10 settle: the zero-baseline rules are errors (see the header); counted like the ratchets, never compared.
HARD = ('R18', 'R20', 'R25', 'R26', 'R28', 'R30', 'R31', 'R33', 'R34', 'R35', 'R36', 'R37', 'R39')


def hint(rule):
    return f'. {HINTS[rule]}' if rule in HINTS else ''


def new_sites(rule, before):
    """The lines of a rule with a hint that no changed file had before."""
    had = [text for _, _, text in before.get(rule, [])]
    out = []
    for path, n, text in sites.get(rule, []):
        if text in had:
            had.remove(text)
        else:
            out.append(f'  new: {path}:{n}: {text}')
    return out


counts, r28_where, errs, hot_found, sites = scan(files, read_new)
findings.extend(errs)
for rule in HARD:
    if counts[rule] > 0:
        findings.append(f'{rule} error: {counts[rule]} site(s) (a hard rule since 2.22.10; see the header for what it counts'
                        + (' and where' if rule == 'R28' else '') + ')')
        if rule == 'R28':
            findings.extend(r28_where[:20])
if not SCOPED:
    for entry in sorted(f'{c}.{m}' for c, ms in hot.items() for m in ms):
        if entry not in hot_found:
            findings.append(f'R19 tools/hotpaths.txt: {entry} not found (renamed or merged? update hotpaths.txt)')
    baselines = ratchet_baselines()
    for rule in sorted(r for r in counts if r not in HARD):
        base = baselines.get(rule)
        if base is None and rule in PENDING_BASELINE:
            print(f'RATCHET {rule} pending: no baseline in tools/ratchet.txt yet (count now {counts[rule]}; the integrator sets it)')
        elif base is None:
            findings.append(f'{rule} tools/ratchet.txt: no baseline for {rule} (count now {counts[rule]})')
        elif counts[rule] > base:
            findings.append(f'{rule} ratchet: {counts[rule]} > baseline {base} in tools/ratchet.txt (the count may only fall)' + hint(rule))
            if rule == 'R28':
                findings.extend(r28_where[:20])
    print('RATCHET ' + ' '.join(f'{k}={counts[k]}/{baselines.get(k, "hard" if k in HARD else "?")}' for k in sorted(counts)))
elif OLD_DIR:
    # The same counts over the old versions of the changed files (a deleted file counts here only, a new one only above).
    old_files = sorted((os.path.join(src, *r.split('/')), r.rsplit('/', 1)[-1]) for r in listed if r.endswith('.cs'))
    old_counts, _, _, old_hot, old_sites = scan(old_files, read_old)
    for entry in sorted(old_hot - hot_found):
        findings.append(f'R19 tools/hotpaths.txt: {entry} not found (renamed or merged? update hotpaths.txt)')
    for rule in sorted(r for r in counts if r not in HARD):
        if counts[rule] > old_counts[rule]:
            findings.append(f'{rule} ratchet: {old_counts[rule]} -> {counts[rule]} in the changed files (the count may only fall)' + hint(rule))
            findings.extend(new_sites(rule, old_sites))
            if rule == 'R28':
                findings.extend(r28_where[:20])
    print('RATCHET delta ' + ' '.join(f'{k}={counts[k] - old_counts[k]:+d}' for k in sorted(counts)))
else:
    print('RATCHET counted, not compared (no --old) ' + ' '.join(f'{k}={counts[k]}' for k in sorted(counts)))

for x in findings:
    print(x)
print(f'LINT files={len(files)} findings={len(findings)}' + (' (scope: changed files)' if SCOPED else ''))
sys.exit(1 if findings else 0)
