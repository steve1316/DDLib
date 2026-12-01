"""Checks a built winmm.dll proxy against the System32 winmm.dll.

Usage: python tools/check_winmm.py build/winmm.dll
Prints "OK <n> exports" and exits 0, or prints what is wrong and exits 1.
"""
import os
import sys

import pefile

TIMERS = {"timeBeginPeriod", "timeEndPeriod", "timeGetTime"}
USAGE = "usage: python tools/check_winmm.py build/winmm.dll"


def exports(path):
    """Returns {name: forwarder or None} for a DLL's named exports."""
    pe = pefile.PE(path, fast_load=True)
    pe.parse_data_directories(directories=[pefile.DIRECTORY_ENTRY["IMAGE_DIRECTORY_ENTRY_EXPORT"]])
    out = {}
    table = getattr(pe, "DIRECTORY_ENTRY_EXPORT", None)
    for sym in table.symbols if table else []:
        if sym.name:
            out[sym.name.decode()] = sym.forwarder.decode() if sym.forwarder else None
    return out


def main():
    if len(sys.argv) != 2:
        print(USAGE)
        return 1
    ours = exports(sys.argv[1])
    real = exports(os.path.join(os.environ.get("SystemRoot", r"C:\Windows"), "System32", "winmm.dll"))
    problems = []
    missing = sorted(set(real) - set(ours))
    extra = sorted(set(ours) - set(real))
    if missing:
        problems.append(f"missing {len(missing)} exports: {', '.join(missing[:5])}")
    if extra:
        problems.append(f"{len(extra)} extra exports: {', '.join(extra[:5])}")
    forwarders = sorted(n for n, f in ours.items() if f)
    if forwarders:
        problems.append(f"{len(forwarders)} forwarders, for example {forwarders[0]} -> {ours[forwarders[0]]}")
    if not TIMERS <= set(ours):
        problems.append(f"timer exports missing: {', '.join(sorted(TIMERS - set(ours)))}")
    if problems:
        for p in problems:
            print("FAIL " + p)
        return 1
    print(f"OK {len(ours)} exports")
    return 0


if __name__ == "__main__":
    sys.exit(main())
