"""Map the reviewed NT drainage recipe onto existing CWP rows without owning file I/O."""
from pathlib import Path

IDENTITY = (1, "neurotrauma", "drain")
REFERENCE = Path(__file__).with_suffix(".json")
MEDICAL = "CrewWorkPriorities/Integrations/Neurotrauma/medical.xml"
LABELS = {
    "assess": "評估", "ventilate": "需要時協助通氣", "needle": "等待時暫時減壓",
    "prepare": "備料與分工", "analgesia": "止痛檢查", "incise": "切開", "clamp": "止血",
    "retract": "撐開", "drain": "引流", "close": "收刀", "observe": "術後觀察",
}


def introduction(plan):
    return [
        "# CWP 遊戲內胸腔引流審查稿", "",
        "本表對照 NT 的遊戲效果與 CWP 既有派工流程。只有 XML 的欄位會交給遊戲讀取。", "",
        "- 目標為 `" + plan["target"] + "`，部位為 `" + plan["limb"] + "`。",
        "- 緊急手術排序為 {}，數字越小越先評估。".format(plan["rank"]),
        "- 主線為" + " → ".join(LABELS[s["id"]] for s in plan["steps"] if s["kind"] not in ("support", "temporary")) + "。",
        "- 通氣與暫時減壓是依傷勢選用的支線。備料可以並行，必要的急救要有人負責。",
    ]


def _one(nodes, description):
    if len(nodes) != 1:
        raise ValueError("expected exactly one " + description)
    return nodes[0]


def _require(element, expected):
    for name, value in expected.items():
        if element.get(name) != value:
            raise ValueError("inconsistent {}.{} in medical.xml".format(element.tag, name))


def _only(element, expected, optional=()):
    _require(element, expected)
    if set(element.attrib) - set(expected) - set(optional):
        raise ValueError("unreviewed attribute in " + element.tag)


def _includes(node, attribute, value):
    # Match aliases before requiring exact reviewed spellings. CWP splits lists and trims IDs.
    return value in {part.strip().lower() for part in node.get(attribute, "").split(",")}


def _check_shared(pack, steps):
    rules = _one(pack.findall("SurgeryRules"), "SurgeryRules")
    _only(rules, {"close": steps["close"]["item"], "closeskill": "30", "ready": "99",
                  "kit": "surgerykit", "overdose": "30", "lockalso": "gypsum,antisepticspray",
                  "painkillers": "opium:25,antidama1:30,antidama2:40"}, ("closelabel", "note"))
    _only(_one(rules.findall("Anesthetic"), "Anesthetic"), {"fix": "propofol", "item": "propofol"})
    opening = pack.findall("Open")
    if len(opening) != 3:
        raise ValueError("unexpected number of shared Open steps")
    for node, key in zip(opening, ("incise", "clamp", "retract")):
        if set(node.attrib) - {"item", "state", "label", "skill", "safe"}:
            raise ValueError("unreviewed attribute on shared Open step")
        step = steps[key]
        state, ready = step["verify"][0].split(">=")
        _require(node, {"item": step["item"], "state": state})
        if (ready != rules.get("ready") or node.get("skill", "0") != ("0" if key == "clamp" else "30")
                or node.get("safe", "false") != ("true" if key == "retract" else "false")):
            raise ValueError("inconsistent shared Open step: " + key)


def _check_environment(pack, steps, target):
    _only(_one(pack.findall("Station"), "Station"),
          {"state": "safesurgery", "ventilation": "artificialventilation"}, ("note",))
    beds = [b for b in pack.findall("Bed") if _includes(b, "kind", "ventilate")
            or _includes(b, "affliction", "respiratoryarrest")]
    _only(_one(beds, "ventilator bed"), {"kind": "ventilate", "affliction": "respiratoryarrest",
          "forbids": "cardiacarrest,lungdamage:98.5", "who": "down", "maxeta": "20"}, ("reason", "note"))
    _only(_one(pack.findall("Hold"), "stasis hold"), {"affliction": "stasis", "item": "stasisbag"}, ("why",))
    items = {step["item"] for step in steps.values() if step["item"]}
    for rule in pack.findall("Avoid"):
        if any(_includes(rule, "item", item) for item in items):
            raise ValueError("Avoid conflicts with a required or support item")
    for rule in pack.findall("Ignore") + pack.findall("SurgeryRules/Never"):
        if _includes(rule, "affliction", target):
            raise ValueError("suppressed diagnosis for " + target)


def _check_support(pack, steps, target, limb):
    """An optional branch still has to match the actual CWP treatment rules."""
    treatments = pack.findall("Treat")
    bag = steps["ventilate"]["item"]
    for condition in ("respiratoryarrest", "oxygenlow"):
        rows = [t for t in treatments if _includes(t, "item", bag) and _includes(t, "affliction", condition)]
        _only(_one(rows, "ventilation for " + condition),
              {"item": bag, "affliction": condition, "effect": "50", "kit": "1"}, ("note",))
    # Two alternatives selected by the renewal switch and one definitive treatment.
    rows = [t for t in treatments if _includes(t, "affliction", target)]
    needle = steps["needle"]["item"]
    needles = [t for t in rows if _includes(t, "item", needle)]
    if len(rows) != 3 or len(needles) != 2:
        raise ValueError("expected only both needle settings and one drainage treatment")
    common = {"item": needle, "affliction": target, "limb": limb, "from": "15", "temporary": "true",
              "strict": "true", "effect": "60"}
    initial = _one([t for t in needles if t.get("fix") == "!needlerenew"], "first needle")
    renewal = _one([t for t in needles if t.get("fix") == "needlerenew"], "needle renewal")
    _only(initial, dict(common, fix="!needlerenew", forbids="retractedskin", given="needlec"), ("note", "then"))
    _only(renewal, dict(common, fix="needlerenew", forbids="retractedskin,needlec:30"), ("note", "then"))


def changes(root, plan):
    """Only the pneumothorax row and its operation belong to this recipe."""
    if root.tag != "Medical":
        raise ValueError("expected CWP Medical")
    # The game dispatches by LocalName. A namespaced duplicate would evade findall.
    if any("}" in node.tag for node in root.iter()):
        raise ValueError("unexpected namespace in medical.xml")
    pack = _one(list(root), "NT pack")
    if pack.tag != "Pack" or pack.attrib != {"mod": plan["mod"]}:
        raise ValueError("expected the reviewed NT pack")
    steps = {step["id"]: step for step in plan["steps"]}
    _check_shared(pack, steps)
    target, limb = plan["target"], plan["limb"]
    _check_environment(pack, steps, target)
    _check_support(pack, steps, target, limb)
    indication, threshold = _one([x for x in steps["assess"]["verify"] if x.startswith(target + ">=")],
                                 "drain threshold").split(">=")
    drain = steps["drain"]["item"]
    state = steps["retract"]["verify"][0].split(">=")[0]
    op = _one([o for o in pack.findall("Operation") if _includes(o, "id", plan["operation"])
               or _includes(o, "affliction", target)], "drain operation")
    action = _one(list(op), "drain Do")
    if action.tag != "Do" or len(action):
        raise ValueError("unexpected drain action")
    treatment = _one([t for t in pack.findall("Treat") if t.get("affliction") == target and t.get("item") == drain],
                     "drainage treatment")
    # Do not silently retain an unreviewed condition, alternative or extra operation.
    changes = {
        op: {"id": plan["operation"], "affliction": indication, "limb": limb,
             "from": threshold, "urgent": "true", "awake": "true"},
        action: {"item": drain, "cures": target},
        treatment: {"item": drain, "affliction": target, "limb": limb, "requires": state, "effect": "100"},
    }
    allowed = {"Operation": {"rank", "name", "note"}, "Do": {"label"}, "Treat": {"note"}}
    for node, attrs in changes.items():
        _only(node, attrs, allowed[node.tag])
    if op.get("rank") not in ("3", "4", "5"):
        raise ValueError("unreviewed existing rank")
    changes[op]["rank"] = str(plan["rank"])
    return changes
