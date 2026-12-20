"""docgen.py <repo> <settings.tsv> [--check] (2.22.10 C0 stub, SPEC-2.22.10 §3.13; K4 owns it after the fan-out).

The generated docs (docs/generated/SETTINGS.md, the machine diagrams, the module and patch lists) are written by
`inspect.ps1 docs` through this script; `--check` compares and writes nothing. C0's version writes nothing yet: it only
says so, so the `docs` command and the pre-commit wiring can be frozen before K4 fills the generators.
"""
import sys


def main(argv):
    """Prints the one DOCGEN line and returns 0 (nothing generated at C0)."""
    check = '--check' in argv
    print('DOCGEN ' + ('check' if check else 'write') + ': nothing generated yet (C0 stub; K4 fills docs/generated/)')
    return 0


if __name__ == '__main__':
    sys.exit(main(sys.argv[1:]))
