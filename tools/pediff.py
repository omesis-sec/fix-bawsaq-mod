"""Compare two .NET PE files and classify every differing byte.
Usage: python -I pediff.py a.dll b.dll"""
import struct, sys

def regions(d):
    r = []
    pe = struct.unpack_from('<I', d, 0x3C)[0]
    r.append(('COFF TimeDateStamp', pe + 8, 4))
    opt = pe + 24
    magic = struct.unpack_from('<H', d, opt)[0]
    dd = opt + (96 if magic == 0x10B else 112)
    r.append(('Optional header CheckSum', opt + 64, 4))
    nsec = struct.unpack_from('<H', d, pe + 6)[0]
    sec = opt + struct.unpack_from('<H', d, pe + 20)[0]
    secs = []
    for i in range(nsec):
        o = sec + 40 * i
        vsize, va, rsize, rptr = struct.unpack_from('<IIII', d, o + 8)
        secs.append((va, max(vsize, rsize), rptr))
    def rva2off(rva):
        for va, sz, rp in secs:
            if va <= rva < va + sz:
                return rva - va + rp
        raise ValueError(hex(rva))
    # debug directory (index 6)
    drva, dsize = struct.unpack_from('<II', d, dd + 8 * 6)
    if drva:
        do = rva2off(drva)
        for k in range(dsize // 28):
            e = do + 28 * k
            r.append(('Debug dir TimeDateStamp', e + 4, 4))
            sz, rva_, ptr = struct.unpack_from('<III', d, e + 16)
            r.append(('Debug data (CodeView RSDS: PDB GUID/age/path)', ptr, sz))
    # CLI header (index 14) -> metadata -> #GUID stream
    crva = struct.unpack_from('<I', d, dd + 8 * 14)[0]
    co = rva2off(crva)
    mrva = struct.unpack_from('<I', d, co + 8)[0]
    mo = rva2off(mrva)
    vlen = struct.unpack_from('<I', d, mo + 12)[0]
    p = mo + 16 + vlen + 2
    nstreams = struct.unpack_from('<H', d, p)[0]
    p += 2
    for _ in range(nstreams):
        off, size = struct.unpack_from('<II', d, p)
        name = d[p + 8:d.index(b'\0', p + 8)].decode()
        p = p + 8 + ((len(name) + 4) & ~3)
        if name == '#GUID':
            r.append(('Metadata #GUID (module MVID)', mo + off, size))
    # legacy csc names the static-array-data class "<PrivateImplementationDetails>{random GUID}"
    tag = b'<PrivateImplementationDetails>{'
    i = d.find(tag)
    if i >= 0:
        r.append(('<PrivateImplementationDetails>{GUID} class name', i + len(tag), 36))
    return r

a, b = open(sys.argv[1], 'rb').read(), open(sys.argv[2], 'rb').read()
print('sizes:', len(a), len(b))
if len(a) != len(b):
    sys.exit('different sizes')
diffs = [i for i in range(len(a)) if a[i] != b[i]]
regs = regions(a)
assert regs == regions(b), 'layout differs'
unexplained = []
counts = {}
for i in diffs:
    for name, o, n in regs:
        if o <= i < o + n:
            counts[name] = counts.get(name, 0) + 1
            break
    else:
        unexplained.append(i)
print('differing bytes:', len(diffs))
for k, v in counts.items():
    print('  %-50s %d' % (k, v))
print('UNEXPLAINED:', [hex(x) for x in unexplained] if unexplained else 'none')
