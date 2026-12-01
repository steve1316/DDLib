"""Small helpers to find code in Darkest.exe."""
import re, struct, bisect, pefile, capstone

EXE = r"F:\SteamLibrary\steamapps\common\DarkestDungeon\_windows\win64\Darkest.exe"
pe = pefile.PE(EXE, fast_load=True)
data = open(EXE, "rb").read()
BASE = pe.OPTIONAL_HEADER.ImageBase
DATA = next(s for s in pe.sections if s.Name.startswith(b".data")).VirtualAddress
TEXT = next(s for s in pe.sections if s.Name.startswith(b".text"))
T0, T1, TRAW = TEXT.VirtualAddress, TEXT.VirtualAddress + TEXT.Misc_VirtualSize, TEXT.PointerToRawData
text = data[TRAW:TRAW + TEXT.Misc_VirtualSize]
md = capstone.Cs(capstone.CS_ARCH_X86, capstone.CS_MODE_64)
md.detail = True

def rva_of_off(o): return pe.get_rva_from_offset(o)
def read(rva, n): return pe.get_data(rva, n)

def find_cstr(s):
    """RVAs of the exact string s."""
    b = s.encode() if isinstance(s, str) else s
    return [rva_of_off(m.start() + 1) for m in re.finditer(re.escape(b"\0" + b + b"\0"), data)]

# Function bounds from .pdata
_pd = next(s for s in pe.sections if s.Name.startswith(b".pdata"))
_raw = data[_pd.PointerToRawData:_pd.PointerToRawData + _pd.Misc_VirtualSize]
FUNCS = sorted({struct.unpack_from("<II", _raw, i) for i in range(0, len(_raw) - 11, 12)} - {(0, 0)})
_starts = [f[0] for f in FUNCS]

def func_of(rva):
    """(start, end) of the function holding rva, or None."""
    i = bisect.bisect_right(_starts, rva) - 1
    if i >= 0 and FUNCS[i][0] <= rva < FUNCS[i][1]: return FUNCS[i]
    return None

_RIP = re.compile(rb"[\x48\x4c]\x8d[\x05\x0d\x15\x1d\x25\x2d\x35\x3d]", re.S)
def lea_xrefs(target):
    """RVAs of `lea` instructions that point at target."""
    out = []
    for m in _RIP.finditer(text):
        i = m.start()
        d = struct.unpack_from("<i", text, i + 3)[0]
        if T0 + i + 7 + d == target: out.append(T0 + i)
    return out

def dis(rva, n=40, end=None):
    """Prints n instructions from rva, or up to end."""
    code = read(rva, (end - rva) if end else n * 15)
    for k, ins in enumerate(md.disasm(code, BASE + rva)):
        if not end and k >= n: break
        print("%08x  %-24s %s %s" % (ins.address - BASE, ins.bytes.hex(), ins.mnemonic, ins.op_str))
