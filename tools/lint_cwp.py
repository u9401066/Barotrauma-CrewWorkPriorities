"""Static regression rules for CrewWorkPriorities (no test suite exists; the game can't run here).

Rules (each one is a bug that shipped once):
  R1  WeaponInfo is never null: Weapons.Get() returns an info object for every prefab (WeaponLike=false when it isn't
      one). `facts.Weapon != null` / `Weapons.Get(x) != null` as a "is it a weapon" test made every item an Armory item
      in 2.6 (zoned storage). Use `?.IsWeapon == true` / `?.WeaponLike == true`.
  R2  PathFinder.FindPath must go through Compat.FindPath: LuaCs compiles against its own (older) publicized game, the
      signature differs (startHull) -> 2.6.0 failed to compile in game / would throw MissingMethodException.
Usage: python lint_cwp.py <CSharp/Shared dir>   (exit 1 on findings)
"""
import os
import re
import sys

src = sys.argv[1] if len(sys.argv) > 1 else '.'
rules = [
    ('R1', re.compile(r'(\.Weapon\s*!=\s*null|Weapons\.Get\([^()]*\)\s*!=\s*null|\.Weapon\s*==\s*null)'), None),
    ('R2', re.compile(r'(?<!Compat)\.FindPath\('), {'Compat.cs'}),
]
findings = []
files = sorted((os.path.join(d, n), n) for d, _, ns in os.walk(src) for n in ns if n.endswith('.cs'))
for path, name in files:
    with open(path, encoding='utf-8') as f:
        for n, line in enumerate(f, 1):
            code = line.split('//', 1)[0]
            for rule, rx, allowed in rules:
                if allowed and name in allowed:
                    continue
                if rx.search(code):
                    findings.append(f'{rule} {name}:{n}: {line.strip()}')
for x in findings:
    print(x)
print(f'LINT files={len(files)} findings={len(findings)}')
sys.exit(1 if findings else 0)
