#!/usr/bin/env python3
"""Produce a review copy of CWP's NT drain recipe. No game or network access."""
import argparse
import hashlib
import json
import re
import sys
from html import escape
from pathlib import Path
from xml.etree import ElementTree as ET
from xml.parsers import expat
from xml.sax.saxutils import quoteattr

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]

# Run the same sibling validator with or without Python's isolated mode.
if __name__ == "__main__":
    sys.dont_write_bytecode = True
sys.path.insert(0, str(HERE))
try:
    import validate
    from neurotrauma import drain, package
finally:
    sys.path.pop(0)

# Only reviewed code can register a recipe. A JSON proposal never supplies an import or path.
ADAPTERS = {drain.IDENTITY: drain}
REFERENCE = drain.REFERENCE


def _unique(pairs):
    data = {}
    for name, value in pairs:
        if name in data:
            raise ValueError("duplicate JSON key: " + name)
        data[name] = value
    return data


def _read(path):
    def invalid(value):
        raise ValueError("non-finite JSON number: " + value)

    return json.loads(path.read_text(encoding="utf-8-sig"), object_pairs_hook=_unique, parse_constant=invalid)


def _render(xml, root, changes):
    # ElementTree drops comments, moves whitespace and escapes untouched characters.
    # Use Expat's original byte offsets to splice only the selected start tags.
    parser = expat.ParserCreate()
    starts = []
    parser.StartElementHandler = lambda name, attrs: starts.append(parser.CurrentByteIndex)
    parser.Parse(xml, True)
    if len(starts) != sum(1 for _ in root.iter()):
        raise ValueError("ambiguous XML offsets")
    offsets = dict(zip(root.iter(), starts))
    for element in sorted(changes, key=offsets.get, reverse=True):
        begin = offsets[element]
        match = re.compile(br"""<(?:[^>"']|"[^"]*"|'[^']*')+>""").match(xml, begin)
        if not match:
            raise ValueError("invalid XML tag")
        attrs = element.attrib.copy()
        attrs.update(changes[element])
        tag = "<" + element.tag + "".join(" " + k + "=" + quoteattr(v) for k, v in attrs.items())
        tag += " />" if match.group().endswith(b"/>") else ">"
        xml = xml[:begin] + tag.encode("utf-8") + xml[match.end():]
    return xml


def _note(text):
    # Notes are the only free text a proposal may add. Keep them plain in Markdown.
    return re.sub(r"([\\`*_{}\[\]()#+!|~\-])", r"\\\1", escape(text.strip(), quote=False))


def _review(adapter, plan, original, candidate):
    names = adapter.LABELS
    abort = plan["abort"]
    out = [
        *adapter.introduction(plan),
        "", "## 中斷與交接", "", _note(abort["note"]), "",
        "未達條件時執行 `{}`，已經切開時轉到 `{}`，驗收失敗時執行 `{}`。".format(
            abort["when_unsafe"], abort["after_open"], abort["on_failure"]),
        "", "## 步驟與驗收", "",
        "每項條件都需成立，`|` 表示其中一項成立即可。", "",
    ]
    for step in plan["steps"]:
        label = names[step["id"]]
        if step["kind"] in ("temporary", "support"):
            label = "支線 · " + label
        out.extend(["### " + label, "", _note(step["note"]), "",
                    "- 先完成 " + ("、".join(names[p] for p in step["after"]) or "初始傷情辨識"),
                    "- 道具 " + (step["item"] or "依現況判定"),
                    "- 前提 " + "、".join("`" + x + "`" for x in step["requires"]),
                    "- 驗收 " + "、".join("`" + x + "`" for x in step["verify"]),
                    "- 依據 " + "、".join(step["sources"]), ""])
    out += ["## 來源", ""]
    for key, value in plan["sources"].items():
        out.append("- **{}** {}".format(key, "<" + value + ">" if value.startswith("https://") else value))
    out += ["", "## SHA-256", "", "- 原版 medical.xml " + hashlib.sha256(original).hexdigest(),
            "- 候選 medical.xml " + hashlib.sha256(candidate).hexdigest(), ""]
    return "\n".join(out)


def build(plan, reference, source_xml=None):
    """Return candidate bytes and the review text without writing any files."""
    errors = validate.validate(plan, reference)
    if errors:
        raise ValueError("\n".join(errors))
    key = (reference["schema"], reference["mod"], reference["operation"])
    adapter = ADAPTERS.get(key)
    if adapter is None:
        raise ValueError("no built-in adapter for the reviewed operation")
    raw = (ROOT / adapter.MEDICAL).read_bytes() if source_xml is None else source_xml
    raw.decode("utf-8-sig")
    if b"<!DOCTYPE" in raw:
        raise ValueError("unexpected DOCTYPE")
    try:
        root = ET.fromstring(raw)
        changes = adapter.changes(root, plan)
        candidate = _render(raw, root, changes)
        for node, attrs in changes.items():
            node.attrib.update(attrs)
        if ET.tostring(ET.fromstring(candidate)) != ET.tostring(root):
            raise ValueError("regenerated medical.xml changed unrelated content")
    except (ET.ParseError, expat.ExpatError) as exc:
        raise ValueError("invalid medical.xml: " + str(exc)) from exc
    return candidate, _review(adapter, plan, raw, candidate)


def _write(out, xml, review):
    if out.is_symlink():
        raise ValueError("output directory must be new")
    directory = out.resolve()
    if ROOT in directory.parents and ROOT / "tools/work" not in directory.parents:
        raise ValueError("inside the repository use a new directory under tools/work")
    if any(p.name.lower() in {"localmods", "workshopmods", "workshop"} or
           (p / "Barotrauma.exe").is_file() or (p / "filelist.xml").is_file()
           for p in (directory, *directory.parents)):
        raise ValueError("choose an output directory outside the game and mod packages")
    directory.mkdir(parents=True, exist_ok=False)
    with (directory / "medical.xml").open("xb") as stream:
        stream.write(xml)
    with (directory / "plan.md").open("xb") as stream:
        stream.write(review.encode("utf-8"))


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--plan", type=Path, default=REFERENCE, help="JSON proposal (default: reviewed recipe)")
    parser.add_argument("--nt-root", type=Path, help="also check an installed NT CS package")
    mode = parser.add_mutually_exclusive_group(required=True)
    mode.add_argument("--check", action="store_true", help="generate and verify in memory only")
    mode.add_argument("--out", type=Path, help="new review directory, outside installed mods")
    args = parser.parse_args(argv)
    try:
        installed = "unchecked"
        if args.nt_root is not None:
            errors = package.verify_install(args.nt_root)
            if errors:
                raise ValueError("\n".join(errors))
            installed = "verified"
        reference = _read(REFERENCE)
        plan = _read(args.plan)
        xml, review = build(plan, reference)
        if args.out is not None:
            _write(args.out, xml, review)
        print("CAREPLAN OK rank={} installed={} sha256={} mode={}".format(
            plan["rank"], installed, hashlib.sha256(xml).hexdigest(), "check" if args.check else "review"))
        return 0
    except (ImportError, OSError, ValueError, RuntimeError) as exc:
        print("CAREPLAN ERROR: " + str(exc), file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())
