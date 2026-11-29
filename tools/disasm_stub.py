"""Disassemble the STUB byte array from src/BawsaqOffline.cs (x86-64).
Requires: pip install capstone
Usage: python disasm_stub.py [path/to/BawsaqOffline.cs]"""
import re
import sys

from capstone import CS_ARCH_X86, CS_MODE_64, Cs

path = sys.argv[1] if len(sys.argv) > 1 else 'src/BawsaqOffline.cs'
src = open(path, encoding='utf-8').read()
m = re.search(r'static readonly byte\[\] STUB = new byte\[\]\s*\{(.*?)\};', src, re.S)
if not m:
    sys.exit('STUB array not found in ' + path)
code = bytes(int(x, 16) for x in re.findall(r'0x([0-9A-Fa-f]{2})', m.group(1)))
print('STUB: %d bytes' % len(code))
end = 0
for ins in Cs(CS_ARCH_X86, CS_MODE_64).disasm(code, 0):
    print('%04X  %-24s %s %s' % (ins.address, ins.bytes.hex(' ').upper(), ins.mnemonic, ins.op_str))
    end = ins.address + ins.size
if end != len(code):
    sys.exit('disassembly stopped at 0x%X of 0x%X' % (end, len(code)))
