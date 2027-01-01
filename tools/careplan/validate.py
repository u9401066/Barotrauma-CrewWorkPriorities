"""Validate offline CWP game operations against a separately reviewed index."""

import hashlib
import json
from pathlib import Path
from typing import List


_INDEX = Path(__file__).with_name("reviewed.json")
_HEADERS = ("schema", "mod", "operation", "target", "limb")
_STEP_KEYS = {"id", "kind", "item", "after", "requires", "verify", "sources", "note"}


def _keys(obj, expected, path, errors):
    if not isinstance(obj, dict):
        errors.append(f"{path} must be an object")
        return False
    for key in sorted(expected - obj.keys()):
        errors.append(f"{path} missing {key}")
    for key in obj.keys() - expected:
        errors.append(f"{path} has unreviewed field {key!r}")
    return expected <= obj.keys()


def _text(value):
    return isinstance(value, str) and bool(value.strip()) and value.isprintable()


def _tokens(values, path, errors):
    if not isinstance(values, list) or not all(_text(v) for v in values):
        errors.append(f"{path} must be an array of nonempty strings")
        return set()
    tokens = set(values)
    if len(tokens) != len(values):
        errors.append(f"{path} contains duplicates")
    return tokens


def _graph(edges, errors):
    seen = set()
    for step, parents in edges.items():
        for parent in sorted(parents):
            if parent not in edges:
                errors.append(f"{step}.after unknown dependency {parent!r}")
            elif parent not in seen:
                errors.append(f"{step} appears before its prerequisite {parent}")
        seen.add(step)
    pending = set(edges)
    while pending:
        ready = {key for key in pending if not pending.intersection(edges[key])}
        if not ready:
            errors.append("dependency cycle blocks " + ", ".join(sorted(pending)))
            break
        pending -= ready


def _surgery(plan, errors):
    # Require the actual dependency path, even when the list looks correctly ordered.
    ancestors = {}
    kinds = {}
    result = plan["target"] + "<"
    for step in plan["steps"]:
        key, kind = step["id"], step["kind"]
        prior = set()
        for parent in step["after"]:
            prior.add(kinds[parent])
            prior.update(ancestors[parent])
        kinds[key], ancestors[key] = kind, prior
        if kind == "open" and not {"prepare", "analgesia"} <= prior:
            errors.append(f"{key} needs preparation and prior analgesia")
        if kind == "temporary" and any(v.startswith(result) for v in step["verify"]):
            errors.append(f"{key} cannot claim the final effect")
        if kind in ("treat", "observe"):
            if "temporary" in prior or "support" in prior:
                errors.append(f"{key} requires an optional branch")
            if not any(v.startswith(result) for v in step["verify"]):
                errors.append(f"{key} must verify the target effect")
        if kind == "treat" and "open" not in prior:
            errors.append(f"{key} must follow opening")
        if kind == "close" and "treat" not in prior:
            errors.append(f"{key} must follow treatment on the success path")
        if kind == "observe" and not {"treat", "close"} <= prior:
            errors.append(f"{key} must observe after treatment and closure")
    for kind in ("assess", "prepare", "analgesia", "open", "treat", "close", "observe"):
        if kind not in kinds.values():
            errors.append(f"missing step {kind}")
    if kinds.get(plan["abort"]["after_open"]) != "close":
        errors.append("abort.after_open must lead to closure")


def _check(plan):
    errors = []
    if not _keys(plan, set(_HEADERS) | {"rank", "sources", "abort", "steps"}, "plan", errors):
        return errors
    if type(plan["schema"]) is not int:
        errors.append("schema must be an integer")
    for key in _HEADERS[1:]:
        if not _text(plan[key]):
            errors.append(f"missing {key}")
    if type(plan["rank"]) is not int:
        errors.append("rank must be an integer")
    abort = plan["abort"]
    if _keys(abort, {"after_open", "when_unsafe", "on_failure", "note"}, "abort", errors):
        for name, value in abort.items():
            if not _text(value):
                errors.append(f"abort.{name} must be nonempty text")
        if abort["when_unsafe"] != "stabilize" or abort["on_failure"] != "escalate":
            errors.append("abort.when_unsafe must stabilize and abort.on_failure must escalate")
    sources = plan["sources"]
    if not isinstance(sources, dict) or not sources or not all(
            _text(k) and _text(v) for k, v in sources.items()):
        return errors + ["sources must map source IDs to nonempty locators"]
    if not isinstance(plan["steps"], list):
        return errors + ["steps must be an array"]

    edges = {}
    for index, step in enumerate(plan["steps"]):
        if not _keys(step, _STEP_KEYS, f"steps[{index}]", errors):
            continue
        key = step["id"]
        if not _text(key):
            errors.append(f"steps[{index}] has an invalid step ID")
            continue
        if key in edges:
            errors.append(f"duplicate step ID {key}")
            continue
        if not _text(step["kind"]) or not isinstance(step["item"], str):
            errors.append(f"{key} needs a kind and item string")
        if not _text(step["note"]):
            errors.append(f"{key}.note must be nonempty single-line text")
        edges[key] = _tokens(step["after"], f"{key}.after", errors)
        for field in ("requires", "verify"):
            if not _tokens(step[field], f"{key}.{field}", errors):
                errors.append(f"{key}.{field} cannot be empty")
        refs = _tokens(step["sources"], f"{key}.sources", errors)
        if not refs or not refs <= sources.keys():
            errors.append(f"{key}.sources missing or unknown source ID")

    _graph(edges, errors)
    if not errors:
        _surgery(plan, errors)
    return errors


def _contract(plan):
    # Drop only editable plain text and the separately bounded scheduling rank.
    doc = dict(plan)
    del doc["rank"]
    doc["abort"] = {k: v for k, v in plan["abort"].items() if k != "note"}
    doc["steps"] = [{k: v for k, v in step.items() if k != "note"} for step in plan["steps"]]
    return doc


def _compare(actual, expected, path, errors):
    if type(actual) is not type(expected):
        errors.append(f"{path} changed type")
    elif isinstance(expected, dict):
        if actual.keys() != expected.keys():
            errors.append(f"{path} fields differ from the reference")
        for key in expected:
            if key in actual:
                _compare(actual[key], expected[key], path + "." + key, errors)
    elif path == "plan.steps":
        if len(actual) != len(expected):
            errors.append("missing step or unknown step")
        for row, original in zip(actual, expected):
            _compare(row, original, original["id"], errors)
    elif actual != expected:
        errors.append(f"{path} differs from the reviewed value {expected!r}, got {actual!r}")


def validate(plan: dict, reference: dict) -> List[str]:
    """Verify the reference first. Neither input can approve its own procedure."""
    errors = ["reference: " + message for message in _check(reference)]
    if errors:
        return errors
    try:
        rows = json.loads(_INDEX.read_text(encoding="utf-8"))["recipes"]
        approval, = (row for row in rows if all(row[k] == reference[k] for k in _HEADERS[:3]))
        ranks = approval["ranks"]
        if not isinstance(ranks, list) or not all(type(v) is int for v in ranks):
            return ["invalid rank policy"]
        trusted = _contract(reference)
        data = json.dumps(trusted, sort_keys=True, separators=(",", ":"), ensure_ascii=True)
        if hashlib.sha256(data.encode("ascii")).hexdigest() != approval["sha256"]:
            return ["reference procedure or source changed since review"]
    except (OSError, ValueError, KeyError, TypeError):
        return ["missing, ambiguous or invalid review index entry"]
    if reference["rank"] not in ranks:
        return ["unreviewed reference rank"]
    if plan is not reference:
        errors = _check(plan)
        if not errors:
            if plan["rank"] not in ranks:
                errors.append(f"rank must be one of {ranks}")
            _compare(_contract(plan), trusted, "plan", errors)
    return errors
