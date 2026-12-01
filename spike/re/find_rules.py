# Finds the code that reads three rule keys.
from relib import *
for key in ["time_scale_combat", "scouting_chance_base", "quirks_max_locked_positive"]:
    for s in find_cstr(key):
        xs = lea_xrefs(s)
        print(key, "str %#x" % s, "xrefs", [("%#x" % x, func_of(x) and "%#x" % func_of(x)[0]) for x in xs])
