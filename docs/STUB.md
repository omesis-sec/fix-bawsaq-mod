# The 88-byte x64 routine (`STUB`)

[`src/BawsaqOffline.cs`](../src/BawsaqOffline.cs#L278-L289) contains this byte array. At runtime it is copied
to the start of one 4 KB page allocated with `VirtualAlloc`, and its address replaces the
`STAT_COMMUNITY_GET_HISTORY` entry in the native table of the `appinternet` script only (see
[SECURITY.md](../SECURITY.md), sections 4 and 5).

It replaces this native:

```
BOOL STAT_COMMUNITY_GET_HISTORY(Hash statName, int historyIndex, float* outValue)
```

which normally returns price history downloaded from Rockstar's servers. Here it returns the mod's local
price history instead.

## Calling convention

Script natives are called with one argument (`rcx`) pointing to the engine's native call context:

| Offset | Meaning |
|--------|---------|
| `+0x00` | pointer to the return value slot |
| `+0x10` | pointer to the argument array (8 bytes per argument) |

## Data table (same page, offset `0x100`)

Written from C# by [`UpdateStubTable`](../src/BawsaqOffline.cs#L1014-L1029):

| Offset | Meaning |
|--------|---------|
| `0x100` | `uint32 count` (number of entries) |
| `0x110 + 0x20*n` | entry n: `uint32 hash`, `float hist[5]`, padding to 32 bytes |

## Disassembly

Produced with Capstone (`python tools/disasm_stub.py src/BawsaqOffline.cs`), comments added:

```
0000  48 8B 41 10              mov  rax, [rcx+0x10]        ; rax = argument array
0004  8B 10                    mov  edx, [rax]             ; edx = arg0: stat hash (company)
0006  44 8B 40 08              mov  r8d, [rax+8]           ; r8d = arg1: history index (0..4)
000A  4C 8B 48 10              mov  r9,  [rax+0x10]        ; r9  = arg2: float* output
000E  4C 8D 15 EB 00 00 00     lea  r10, [rip+0xEB]        ; r10 = 0x15 + 0xEB = 0x100 = table (same page)
0015  45 8B 1A                 mov  r11d, [r10]            ; r11d = entry count
0018  49 83 C2 10              add  r10, 0x10              ; r10 = first entry
001C  45 85 DB                 test r11d, r11d             ; loop: no entries left?
001F  74 2C                    je   0x4D                   ;   -> not found, return FALSE
0021  41 39 12                 cmp  [r10], edx             ; entry hash == requested hash?
0024  74 09                    je   0x2F                   ;   -> found
0026  49 83 C2 20              add  r10, 0x20              ; next entry
002A  41 FF CB                 dec  r11d
002D  EB ED                    jmp  0x1C                   ; back to the loop test
002F  41 83 F8 04              cmp  r8d, 4                 ; index > 4 (unsigned)?
0033  77 18                    ja   0x4D                   ;   -> out of range, return FALSE
0035  43 8B 44 82 04           mov  eax, [r10+r8*4+4]      ; eax = hist[index]
003A  4D 85 C9                 test r9, r9                 ; output pointer NULL?
003D  74 03                    je   0x42                   ;   -> skip the write
003F  41 89 01                 mov  [r9], eax              ; *outValue = hist[index]
0042  48 8B 01                 mov  rax, [rcx]             ; rax = return value slot
0045  48 C7 00 01 00 00 00     mov  qword [rax], 1         ; return TRUE
004C  C3                       ret
004D  48 8B 01                 mov  rax, [rcx]             ; rax = return value slot
0050  48 C7 00 00 00 00 00     mov  qword [rax], 0         ; return FALSE
0057  C3                       ret
```

## Summary

- 26 instructions, 88 bytes; the disassembly covers every byte of the array.
- No `call`, `syscall`, `int`, indirect jump, or jump outside the routine.
- Reads: the native call context and argument array it is given, and its own table.
- Writes: at most one 4-byte float to the output pointer the game passed in, and the 8-byte return value slot.
- Uses only volatile registers (`rax`, `rcx`, `rdx`, `r8`-`r11`), so it saves nothing and needs no stack frame.
