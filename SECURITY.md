# Why scanners may flag this mod, and what the code actually does

Fix BAWSAQ Offline uses a few Windows APIs and techniques that malware also uses: it allocates executable
memory, copies a small piece of x64 machine code into it, scans memory, and writes to memory with
`WriteProcessMemory`. Heuristic scanners match on exactly that combination, so a flag is expected.

All of it happens **inside the GTA V process the mod is already loaded in**. That is the only way to bring
the BAWSAQ website back: its logic lives in the game's script bytecode, which is only in memory while the
game runs. Below is every sensitive operation, with a link to the exact lines and the reason for each.
Line numbers refer to [`src/BawsaqOffline.cs`](src/BawsaqOffline.cs).

## What the mod does NOT do

- **No network access.** No `System.Net`, sockets, HTTP or Windows networking APIs are referenced.
- **No other process is touched.** The only process handle is `GetCurrentProcess()`
  ([L226](src/BawsaqOffline.cs#L226), [L230](src/BawsaqOffline.cs#L230)). There is no `OpenProcess`,
  `CreateRemoteThread`, `LoadLibrary`, `GetProcAddress` or `VirtualProtect`.
- **No game files are modified**, and no files outside `Grand Theft Auto V\scripts\` are read or written.
  The only file I/O is `BawsaqOffline.ini` (read, [L473](src/BawsaqOffline.cs#L473)),
  `BawsaqOffline.log` ([L446](src/BawsaqOffline.cs#L446), [L453](src/BawsaqOffline.cs#L453)) and
  `BawsaqOffline.market.txt` ([L579](src/BawsaqOffline.cs#L579), [L636](src/BawsaqOffline.cs#L636)), all in the
  folder Script Hook V .NET loaded the script from (`BaseDirectory`, [L442-L444](src/BawsaqOffline.cs#L442-L444)).
- **No processes are started**, no registry access, no downloaded or decrypted code. All code is in the
  source; the only machine code is the 88-byte routine described below, written as a readable byte array.
- **Nothing in GTA Online.** Every tick checks `NETWORK_IS_GAME_IN_PROGRESS` and returns immediately if
  it is true ([L1127](src/BawsaqOffline.cs#L1127)).
- **Only one exact game build.** If `GTA5.exe` is not version 1.0.2372.0, or the game data does not have
  the expected layout, the mod stays idle and writes nothing ([L1114-L1125](src/BawsaqOffline.cs#L1114-L1125),
  `CheckLayout` [L507](src/BawsaqOffline.cs#L507)).

## Sensitive operations, one by one

### 1. `kernel32` imports ([L224-L228](src/BawsaqOffline.cs#L224-L228))

`VirtualQuery`, `VirtualAlloc`, `GetCurrentProcess`, `ReadProcessMemory`, `WriteProcessMemory`.
`ReadProcessMemory`/`WriteProcessMemory` are called only with the current-process handle. They are used
instead of raw pointer access because they fail safely (return `false`) on an unreadable address instead
of crashing the game ([L232-L251](src/BawsaqOffline.cs#L232-L251)).

### 2. Memory scan for two game scripts ([`ScanForPrograms`, L333-L371](src/BawsaqOffline.cs#L333-L371))

The BAWSAQ website is the game script `appinternet`. Script Hook V .NET has no API that returns the
address of a script's bytecode, so the mod looks for it: it walks the process's private read/write memory
regions (`VirtualQuery`) and looks for the program headers of `appinternet` and `stock_controller`,
matching four fields at once (name hash, code length, number of natives, number of statics,
[L159-L161](src/BawsaqOffline.cs#L159-L161), [L259](src/BawsaqOffline.cs#L259)). The scan is read-only and runs
on a background thread, only while the phone browser is open.

### 3. Patching 6 instructions of the `appinternet` script bytecode ([L184-L197](src/BawsaqOffline.cs#L184-L197), [L291-L328](src/BawsaqOffline.cs#L291-L328))

This is what makes the site stop showing "down for maintenance". Each patch replaces one 4-byte script
instruction `NATIVE <index>` (opcode `2C`) that asks for the online status with a constant (`PUSH_CONST_1`
= `6F` or `PUSH_CONST_0` = `6E`, padded with `00`, which is `NOP`). The native indexes are visible in the
original bytes: `2C 01 02 31` calls native #561 and `2C 01 00 2D` native #45, which the code names
`AI_NAT_SIGNED_ONLINE` and `AI_NAT_ROS` ([L162](src/BawsaqOffline.cs#L162)).

Safety checks before anything is written ([`Check`, L291](src/BawsaqOffline.cs#L291); [`ApplyGroup`, L302](src/BawsaqOffline.cs#L302)):
- the program header must match `appinternet` of build 2372 exactly;
- the 6 bytes before and the 4 bytes after each instruction must match the expected bytes;
- the instruction itself must be either the original or the already-patched bytes;
- if any patch in a group fails these checks, **nothing** in that group is written.

The bytecode is the in-memory copy of the script; the game files on disk are never touched. The patches
disappear when the game closes.

### 4. Executable memory with an 88-byte x64 routine ([`STUB`, L204-L212](src/BawsaqOffline.cs#L204-L212); [`EnsureStub`, L923-L932](src/BawsaqOffline.cs#L923-L932))

The company detail page and its price chart call the native `STAT_COMMUNITY_GET_HISTORY`, which normally
returns price history downloaded from Rockstar's servers. Offline it has nothing to return. Natives are
called by the script VM as plain native functions, so the replacement must be a native function pointer.
A managed callback (`Marshal.GetFunctionPointerForDelegate`) would run .NET code on the game's script thread
outside Script Hook V .NET's control, and would crash the game if the script were unloaded while
`appinternet` still held the pointer. A tiny self-contained native routine that only reads a table has
neither problem.

The mod allocates one 4 KB page (`VirtualAlloc`, `MEM_COMMIT|MEM_RESERVE`, `PAGE_EXECUTE_READWRITE`) and
copies the 88-byte routine to its start. The routine reads the native's arguments (company hash, history
index, output pointer), looks the hash up in a small price table stored in the same page at offset `0x100`,
writes one float to the output pointer and returns TRUE/FALSE. It has **no calls, no system calls, no
jumps outside itself, and no memory access other than its own table and the native's own arguments/result.**
Full annotated disassembly: [docs/STUB.md](docs/STUB.md). You can reproduce it with
`python tools/disasm_stub.py` (needs `pip install capstone`).

The page is read/write/execute because the price table lives in the same page and is updated from C#
every 30 in-game minutes ([`UpdateStubTable`, L934-L949](src/BawsaqOffline.cs#L934-L949)). The page is never
freed (the game may still call it until it exits).

### 5. Redirecting one entry of `appinternet`'s native table ([`HookHistory`, L965-L987](src/BawsaqOffline.cs#L965-L987))

Each game script has its own table of native function pointers. The mod replaces **one** pointer (the
`STAT_COMMUNITY_GET_HISTORY` slot of `appinternet` only) with the address of the routine above. Nothing in
the game executable is patched, and no other script is affected.

Before writing, it proves that the index is correct by comparing `appinternet`'s table with
`stock_controller`'s: two other natives must point to the same handlers in both tables, inside the
`GTA5.exe` module, and the history slot must hold the original game handler (or the mod's own routine). If
anything differs, the hook is not installed and the chart page stays disabled
([L974-L980](src/BawsaqOffline.cs#L974-L980)). The original pointer is restored when the script is unloaded
([`UnhookAll`, L989](src/BawsaqOffline.cs#L989); [`OnAborted`, L1102](src/BawsaqOffline.cs#L1102)).

### 6. Script globals (normal Script Hook V .NET API)

Stock prices, high/low/change and the "maintenance" flag are game script globals written through the
standard `GlobalVariable` API of Script Hook V .NET ([L434-L440](src/BawsaqOffline.cs#L434-L440),
[L1129](src/BawsaqOffline.cs#L1129)). This is the same mechanism most Script Hook V .NET mods use.

## Verifying the released binary

[BUILD.md](BUILD.md) explains how to build the DLL from this source and how to check, with
[`tools/pediff.py`](tools/pediff.py), that the released DLL differs from your build only in the
compiler-generated timestamp and GUIDs.
