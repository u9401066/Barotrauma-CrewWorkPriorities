"""Review a single DevTest operate pneumothorax kit log at one-second resolution."""
import argparse
import re
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
try:
    import generate
finally:
    sys.path.pop(0)


_SAMPLE = re.compile(
    r"operate t=(\d+)s (?:切口/止血/撐開/鑽骨|切口/stopping the bleeding/retracting/drilling the bone) "
    r"(?:(?:軀幹|Torso)\[(\d+)/(\d+)/(\d+)/0\]|沒有|nothing|none) pneumothorax (\d+)(?= |$)"
)


def samples(lines):
    for line in lines:
        if "operate t=" not in line:
            continue
        match = _SAMPLE.search(line)
        if not match:
            raise ValueError("unsupported surgery sample")
        yield tuple(map(int, match.groups("0")))


def review(rows):
    """Compare visible states to the reviewed recipe. Missing observations never imply success."""
    plan = generate._read(generate.REFERENCE)
    generate.build(plan, plan)
    opening = [step for step in plan["steps"] if step["kind"] == "open"]
    thresholds = [int(s["verify"][0].split(">=")[1]) for s in opening]
    target = plan["target"]
    assessment = next(s for s in plan["steps"] if s["kind"] == "assess")
    minimum = int(next(c.split(">=")[1] for c in assessment["verify"] if c.startswith(target + ">=")))
    times = {}
    count = 0
    for count, (t, cut, clamp, retract, remaining) in enumerate(rows, 1):
        if t != count or t > 150:
            raise ValueError("expected one uninterrupted 150-second scenario")
        if t == 1 and (remaining < minimum or cut or clamp or retract):
            raise ValueError("missing untreated baseline")
        states = (cut, clamp, retract)
        for i, (step, value, ready) in enumerate(zip(opening, states, thresholds)):
            key = step["id"]
            if value > 100:
                raise ValueError("invalid strength for " + key)
            if value and any(states[j] < thresholds[j] for j in range(i)):
                raise ValueError("prerequisite below threshold for " + key)
            if value:
                times.setdefault(key + "_started", t)
            if value >= ready:
                times.setdefault(key + "_ready", t)
            elif key + "_ready" in times and any(states):
                raise ValueError("inconsistent wound state for " + key)
        if remaining == 0 and "drained" not in times:
            if retract < thresholds[-1]:
                raise ValueError("no observable ready retraction before drainage")
            times["drained"] = t
        elif remaining and "drained" in times:
            raise ValueError("pneumothorax returned")
        if not any(states) and "incise_started" in times:
            if "drained" not in times:
                raise ValueError("closed without observed drainage")
            times.setdefault("closed", t)
        if "closed" in times and any(states):
            raise ValueError("wound reopened")
    if count != 150 or "closed" not in times or times["closed"] == count:
        raise ValueError("incomplete scenario or missing follow-up after closure")
    return times


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("log", type=Path)
    args = parser.parse_args()
    try:
        with args.log.open(encoding="utf-8-sig") as stream:
            times = review(samples(stream))
    except (ValueError, OSError) as exc:
        print("REPLAY INCONCLUSIVE: " + str(exc), file=sys.stderr)
        return 1
    print("SAMPLED STATES OK (150s)", " ".join(f"{key}={t}s" for key, t in times.items()))
    return 0


if __name__ == "__main__":
    sys.exit(main())
