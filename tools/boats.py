#!/usr/bin/env python3
"""The rooms, ways and devices of a submarine file, as a small table for the crew simulator (replay/, inspect.ps1 sim).

    python -I tools/boats.py <file.sub>                       prints it
    python -I tools/boats.py <file.sub> --write <boat.tsv>    writes it

Only measurements leave the file: room sizes and places, which rooms meet where and whether through a door, and what kind of
device stands in which room (by its component, never by its name). No picture, no text, no wiring, no item. Rows, tab separated:
  room    id x y width height tank        its middle and size in pixels; tank 1: a ballast tank or airlock (wet by design)
  way     a b x y door                    where rooms a and b meet; door 1: a door or hatch
  device  kind room x y                   reactor engine pump oxygen junction battery helm fabricator gun (its periscope) store
A room no way leads to (a decorative shell) is left out. Standard library only.
"""
import gzip
import sys
import xml.etree.ElementTree as ET

# Component of the item -> device kind; the first that is there counts.
KINDS = (('Reactor', 'reactor'), ('Engine', 'engine'), ('Pump', 'pump'), ('OxygenGenerator', 'oxygen'), ('Steering', 'helm'),
         ('Fabricator', 'fabricator'), ('Deconstructor', 'fabricator'), ('PowerContainer', 'battery'), ('PowerTransfer', 'junction'))
CARRIED = {'Holdable', 'Wearable', 'MeleeWeapon', 'RangedWeapon', 'Projectile', 'Throwable', 'Pickable'}


def rect(e):
    """x, top, width, height (the file's y axis points up, the rect hangs from its top)."""
    return [float(v) for v in e.attrib['rect'].split(',')]


def middle(e):
    x, y, w, h = rect(e)
    return x + w / 2, y - h / 2


class Boat:
    def __init__(self, path):
        with gzip.open(path) as f:
            root = ET.fromstring(f.read())
        self.hulls = [(int(h.attrib['ID']), *rect(h), h.attrib.get('RoomName', '').lower()) for h in root.findall('Hull')]
        self.items = root.findall('Item')
        doors = {e for i in self.items if i.find('Door') is not None for e in i.attrib.get('linked', '').split(',') if e}
        self.ways = []
        for g in root.findall('Gap'):
            x, y, w, h = rect(g)
            cx, cy = x + w / 2, y - h / 2
            flat = g.attrib.get('horizontal', '').lower() == 'true' if 'horizontal' in g.attrib else w < h
            ends = [(x - 5, cy), (x + w + 5, cy)] if flat else [(cx, y + 5), (cx, y - h - 5)]
            a, b = (self.room(px, py) for px, py in ends)
            if a and b and a != b:
                self.ways.append((a, b, cx, cy, int(g.attrib['ID'] in doors)))
        reached = {r for way in self.ways for r in way[:2]}
        self.hulls = [h for h in self.hulls if h[0] in reached]
        self.devices = self.found()

    def room(self, x, y):
        """The smallest room around a point (rooms may lie inside others); None: outside."""
        best = min((h for h in self.hulls if h[1] <= x <= h[1] + h[3] and h[2] - h[4] <= y <= h[2]), key=lambda h: h[3] * h[4], default=None)
        return best[0] if best else None

    def found(self):
        out, stores = [], set()
        turrets = sum(i.find('Turret') is not None for i in self.items)
        for i in self.items:
            parts = {c.tag for c in i}
            x, y = middle(i)
            room = self.room(x, y)
            if room is None:
                continue
            kind = next((k for part, k in KINDS if part in parts), None)
            if kind == 'junction' and ('RelayComponent' in parts or 'Repairable' not in parts):
                kind = None
            if 'Controller' in parts and 'periscope' in i.attrib.get('Tags', i.attrib.get('tags', '')).lower() and turrets > 0:
                kind, turrets = 'gun', turrets - 1
            if kind is None and 'ItemContainer' in parts and not parts & CARRIED and 'Repairable' not in parts and room not in stores:
                stores.add(room)
                kind = 'store'
            if kind:
                out.append((kind, room, x, y))
        return sorted(out)

    def rows(self):
        for i, x, y, w, h, name in self.hulls:
            yield 'room', i, x + w / 2, y - h / 2, w, h, int(any(k in name for k in ('ballast', 'airlock', 'docking', 'bilge')))
        for way in self.ways:
            yield 'way', *way
        for device in self.devices:
            yield 'device', *device


def main(args):
    if not args or args[0] in ('-h', '--help'):
        print(__doc__)
        return 2
    if len(args) != 1 and not (len(args) == 3 and args[1] == '--write'):
        print(f"BOAT one submarine file, and --write <file>: {' '.join(args)}")
        return 2
    boat = Boat(args[0])
    text = '\n'.join('\t'.join(str(round(c)) if isinstance(c, float) else str(c) for c in row) for row in boat.rows()) + '\n'
    if '--write' in args:
        with open(args[args.index('--write') + 1], 'w', encoding='utf-8', newline='\n') as f:
            f.write('# Room sizes, ways and device kinds of one submarine (tools/boats.py describes the rows).\n' + text)
    else:
        print(text, end='')
    print(f"BOAT rooms={len(boat.hulls)} ways={len(boat.ways)} devices={len(boat.devices)}")
    return 0


if __name__ == '__main__':
    sys.exit(main(sys.argv[1:]))
