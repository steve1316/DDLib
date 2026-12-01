# Prints the exe's sections and some RTTI names and strings.
import re
from relib import pe, data, BASE

print("ImageBase %#x  Timestamp %#x" % (BASE, pe.FILE_HEADER.TimeDateStamp))
for s in pe.sections:
    print("%-8s rva %#08x vsize %#08x" % (s.Name.rstrip(b"\0").decode(), s.VirtualAddress, s.Misc_VirtualSize))
for pat in [rb"\.\?AV[A-Za-z_@]*Inventory[A-Za-z_@]*", rb"\.\?AV[A-Za-z_@]*Roster[A-Za-z_@]*", rb"[A-Za-z_ ]*roster[A-Za-z_ ]*"]:
    found = sorted(set(m.group(0) for m in re.finditer(pat, data)))
    print(pat.decode(), len(found), [m.decode() for m in found[:12]])
