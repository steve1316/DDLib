"""Compare a DDLib dump from `game_rules` or `game_items` with the game's own data files.

Rules are matched by leaf name against `shared/rules.json` and the partial `*.rules.json` files, and items against every
`base_stack_limit` in the inventory files. Only a value that differs fails the run. Keys found on one side only are listed.
Run `python tools/diff_vanilla.py rules build/mcp/rules.json`, adding `--mode` or `--expect key=value` when needed.
"""

import argparse
import json
import os
import re
import sys
from pathlib import Path

GAME = Path(os.environ.get("DDLIB_GAME_DIR", r"F:\SteamLibrary\steamapps\common\DarkestDungeon"))

# Floats in the dump are 32-bit, so they only match the files' doubles to about this much.
TOLERANCE = 1e-5

# One item in a `.items.darkest` file, captured as type, id and base stack limit.
ITEM_RE = re.compile(r'\.type\s+"([^"]*)"\s+\.id\s+"([^"]*)".*?\.base_stack_limit\s+(-?\d+)')


def leaves(node: object, out: dict[str, list[float]]):
    """Add every number in a JSON tree to `out`, keyed by its leaf name.

    Args:
        node: A parsed JSON value. Bools count as 0 or 1.
        out: Leaf name to every value seen under that name. A name can appear more than once.
    """
    if isinstance(node, dict):
        for key, value in node.items():
            if isinstance(value, (dict, list)):
                leaves(value, out)
            elif isinstance(value, bool):
                out.setdefault(key, []).append(1.0 if value else 0.0)
            elif isinstance(value, (int, float)):
                out.setdefault(key, []).append(float(value))
    elif isinstance(node, list):
        for value in node:
            leaves(value, out)


def vanilla_rules(mode: str | None) -> dict[str, list[float]]:
    """Read the game's rule values, with each layer replacing the leaves it sets.

    Args:
        mode: A folder under `modes/`, like `new_game_plus`, whose rules go on top. None for the base game.

    Returns:
        Leaf name to the values the files give it.
    """
    paths = [GAME / "shared" / "rules.json"]
    paths += sorted([*GAME.glob("shared/*.rules.json"), *GAME.glob("dlc/*/shared/*.rules.json")])
    if mode:
        paths.append(GAME / "modes" / mode / "shared" / "rules.json")
    out = {}
    for path in paths:
        layer = {}
        leaves(json.loads(path.read_text(encoding="utf-8")), layer)
        out.update(layer)
    return out


def vanilla_items() -> dict[str, list[float]]:
    """Read every item's base stack limit from the base game and DLC inventory files.

    Returns:
        `type/id` to a one-item list with the limit. Files named `mode.*` are read last, so they win.
    """
    paths = [*GAME.glob("inventory/*.items.darkest"), *GAME.glob("dlc/*/inventory/*.items.darkest")]
    paths.sort(key=lambda p: (p.name.startswith("mode."), str(p)))
    out = {}
    for path in paths:
        for line in path.read_text(encoding="utf-8", errors="replace").splitlines():
            m = ITEM_RE.search(line)
            if m:
                out[f"{m.group(1)}/{m.group(2)}"] = [float(m.group(3))]
    return out


def parse_expect(items: list[str]) -> dict[str, float]:
    """Parse the `--expect` values. Exits with a message on a bad one.

    Args:
        items: `key=value` strings for values a test mod changed on purpose.

    Returns:
        Key to the expected value.
    """
    out = {}
    for item in items:
        key, _, value = item.rpartition("=")
        if not key:
            sys.exit(f"bad --expect {item}, use key=value")
        out[key] = float(value)
    return out


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description="Compare a DDLib dump with the game's own data files.")
    parser.add_argument("kind", choices=["rules", "items"])
    parser.add_argument("dump", type=Path)
    parser.add_argument("--mode", help="campaign mode folder under modes/, like new_game_plus or radiant")
    parser.add_argument("--expect", action="append", default=[], help="key=value a mod changed on purpose")
    args = parser.parse_args()

    dump = json.loads(args.dump.read_text(encoding="utf-8"))
    vanilla = vanilla_rules(args.mode) if args.kind == "rules" else vanilla_items()
    expect = parse_expect(args.expect)
    for key, value in expect.items():
        vanilla[key] = [value]

    # A leaf name can appear more than once in the files, so any of its values counts as a match.
    bad = []
    for key, got in sorted(dump.items()):
        want = vanilla.get(key)
        if want is not None and not any(abs(got - w) <= TOLERANCE for w in want):
            bad.append(f"  {key}: game {got}, files {' or '.join(str(w) for w in want)}")
    exe_only = sorted(k for k in dump if k not in vanilla)
    files_only = sorted(k for k in vanilla if k not in dump) if args.kind == "items" else []
    missing = sorted(k for k in expect if k not in dump)

    matched = len(dump) - len(bad) - len(exe_only)
    summary = f"{args.kind}: {matched} match, {len(bad)} differ, {len(exe_only)} only in the game"
    print(summary + (f", {len(files_only)} only in the files" if args.kind == "items" else ""))
    if bad:
        print("differ:")
        print("\n".join(bad))
    if exe_only:
        print("only in the game: " + ", ".join(exe_only))
    if files_only:
        print("only in the files: " + ", ".join(files_only))
    if missing:
        print("expected but not in the dump: " + ", ".join(missing))
    sys.exit(1 if bad or missing else 0)
