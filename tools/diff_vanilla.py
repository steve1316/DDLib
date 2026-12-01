"""Compares a DDLib dump (from game_rules or game_items) with the game's own data files.

Usage:
    python tools/diff_vanilla.py rules build/mcp/rules.json [--mode new_game_plus] [--expect key=value ...]
    python tools/diff_vanilla.py items build/mcp/items.json [--expect provision/=24 ...]

Rules are compared with every scalar leaf of shared/rules.json and the partial shared/*.rules.json files, by leaf name. Bools count as 0 or 1 and floats match within 1e-5.
If a leaf name appears more than once, any of its values counts as a match. --mode lays modes/<mode>/shared/rules.json on top.
Items are compared with every base_stack_limit in inventory/*.items.darkest and the DLC inventory folders. mode.* files win over base.*.
--expect replaces the vanilla value for one key, for values a test mod changed on purpose.
Exits 1 on any value mismatch. Keys found on only one side are listed but do not fail.
"""

import argparse
import glob
import json
import os
import re
import sys

GAME = os.environ.get("DDLIB_GAME_DIR", r"F:\SteamLibrary\steamapps\common\DarkestDungeon")
TOLERANCE = 1e-5
ITEM_RE = re.compile(r'\.type\s+"([^"]*)"\s+\.id\s+"([^"]*)".*?\.base_stack_limit\s+(-?\d+)')


def leaves(node, out):
    """Adds every scalar leaf of a JSON tree to out, as leaf name -> list of numbers."""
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


def vanilla_rules(mode):
    """Reads the rules leaves: shared/rules.json, then each partial shared/*.rules.json (DLC ones too), then the mode's rules on top."""
    paths = [os.path.join(GAME, "shared", "rules.json")]
    paths += sorted(glob.glob(os.path.join(GAME, "shared", "*.rules.json")) + glob.glob(os.path.join(GAME, "dlc", "*", "shared", "*.rules.json")))
    if mode:
        paths.append(os.path.join(GAME, "modes", mode, "shared", "rules.json"))
    out = {}
    for path in paths:
        layer = {}
        with open(path, encoding="utf-8") as f:
            leaves(json.load(f), layer)
        out.update(layer)
    return out


def vanilla_items():
    """Reads every item's base stack limit, keyed type/id. Files named mode.* are read last so they win."""
    files = glob.glob(os.path.join(GAME, "inventory", "*.items.darkest")) + glob.glob(os.path.join(GAME, "dlc", "*", "inventory", "*.items.darkest"))
    files.sort(key=lambda p: (os.path.basename(p).startswith("mode."), p))
    out = {}
    for path in files:
        with open(path, encoding="utf-8", errors="replace") as f:
            for line in f:
                m = ITEM_RE.search(line)
                if m:
                    out[f"{m.group(1)}/{m.group(2)}"] = [float(m.group(3))]
    return out


def parse_expect(items):
    """Turns key=value strings into a dict of floats."""
    out = {}
    for item in items:
        key, _, value = item.rpartition("=")
        if not key:
            sys.exit(f"bad --expect {item}, use key=value")
        out[key] = float(value)
    return out


def main():
    ap = argparse.ArgumentParser(description="Diff a DDLib dump against the game's data files.")
    ap.add_argument("kind", choices=["rules", "items"])
    ap.add_argument("dump")
    ap.add_argument("--mode", help="campaign mode folder under modes/, like new_game_plus or radiant")
    ap.add_argument("--expect", action="append", default=[], help="key=value a mod changed on purpose")
    args = ap.parse_args()

    with open(args.dump, encoding="utf-8") as f:
        dump = json.load(f)
    vanilla = vanilla_rules(args.mode) if args.kind == "rules" else vanilla_items()
    expect = parse_expect(args.expect)
    for key, value in expect.items():
        vanilla[key] = [value]

    bad = []
    for key, got in sorted(dump.items()):
        want = vanilla.get(key)
        if want is not None and not any(abs(got - w) <= TOLERANCE for w in want):
            bad.append(f"  {key}: game {got}, files {' or '.join(str(w) for w in want)}")
    exe_only = sorted(k for k in dump if k not in vanilla)
    files_only = sorted(k for k in vanilla if k not in dump and args.kind == "items")

    matched = len(dump) - len(bad) - len(exe_only)
    print(f"{args.kind}: {matched} match, {len(bad)} differ, {len(exe_only)} only in the game", end="")
    print(f", {len(files_only)} only in the files" if args.kind == "items" else "")
    if bad:
        print("differ:")
        print("\n".join(bad))
    if exe_only:
        print("only in the game: " + ", ".join(exe_only))
    if files_only:
        print("only in the files: " + ", ".join(files_only))
    missing = sorted(k for k in expect if k not in dump)
    if missing:
        print("expected but not in the dump: " + ", ".join(missing))
    return 1 if bad or missing else 0


if __name__ == "__main__":
    sys.exit(main())
