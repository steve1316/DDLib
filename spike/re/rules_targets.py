# Lists the globals the rules loader writes.
from relib import *
import collections
s, e = func_of(0x4f3f00)
stores, leas = collections.Counter(), collections.Counter()
for ins in md.disasm(read(s, e - s), BASE + s):
    if "rip" not in ins.op_str: continue
    for op in ins.operands:
        if op.type == capstone.x86.X86_OP_MEM and op.mem.base == capstone.x86.X86_REG_RIP:
            t = ins.address + ins.size + op.mem.disp - BASE
            if t < DATA: continue
            if ins.mnemonic == "lea": leas[t] += 1
            elif ins.operands[0].type == capstone.x86.X86_OP_MEM: stores[t] += 1
ts = sorted(stores)
print("stores", len(ts), "range %#x..%#x span %#x" % (ts[0], ts[-1], ts[-1] - ts[0]))
print("first", [hex(t) for t in ts[:8]])
print("leas into .data", [hex(t) for t in sorted(leas)][:20])
