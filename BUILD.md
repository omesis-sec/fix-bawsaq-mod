# Building Fix BAWSAQ Offline from source

The whole mod is one C# file, [`src/BawsaqOffline.cs`](src/BawsaqOffline.cs). It compiles to a single
.NET Framework class library, `BawsaqOffline.dll`, that Script Hook V .NET loads from the game's `scripts`
folder. There are no other source files, no NuGet packages, no native code projects and no post-build steps.

## What you need

| Item | Where it comes from |
|------|---------------------|
| Windows 10 or 11, 64-bit | |
| Microsoft .NET Framework 4.8 | Built into Windows 10/11. It includes the C# compiler used for the release: `%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe` |
| `ScriptHookVDotNet3.dll` | From a [Script Hook V .NET 3.x release](https://github.com/scripthookvdotnet/scripthookvdotnet/releases) (the release was built against 3.1.0). Only used as a compile-time reference: the game itself is **not** needed to build. |

## Build

1. Get the source:
   ```
   git clone https://github.com/omesis-sec/fix-bawsaq-mod.git
   cd fix-bawsaq-mod
   ```
   (or download the ZIP from GitHub and extract it).
2. Put `ScriptHookVDotNet3.dll` in any folder, for example `C:\SHVDN`. If GTA V and Script Hook V .NET are
   installed, the GTA V folder already contains it.
3. Run, from a Command Prompt:
   ```
   build.bat "C:\SHVDN"
   ```
4. The result is `bin\BawsaqOffline.dll`. The script prints `Built: ...\bin\BawsaqOffline.dll`.

`build.bat` runs exactly this command (the same compiler and options used for the 1.0.0 release):

```
%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe -nologo -target:library -optimize+ -platform:x64 -langversion:5 -warn:4 ^
  -r:"C:\SHVDN\ScriptHookVDotNet3.dll" -r:System.Windows.Forms.dll -r:System.Drawing.dll ^
  -out:bin\BawsaqOffline.dll src\BawsaqOffline.cs
```

You can also run that command by hand instead of `build.bat`.

## Verify that the released DLL matches this source

The released 1.0.0 DLL (the `scripts\BawsaqOffline.dll` inside `FixBAWSAQOffline-1.0.0.zip` on Nexus Mods) is:

```
File:    BawsaqOffline.dll
Size:    33,792 bytes
SHA-256: 3a384f3b12f5ba69264e0c2eb6ca5b0b3999cb681206085f363f26bf92047fa3
```

The .NET Framework 4 compiler is not deterministic. Each build gets a new timestamp, a new module GUID
(MVID) and a random GUID in the name of the compiler-generated `<PrivateImplementationDetails>{...}`
class. So two builds of the same source are not byte-identical, but **every other byte is**: all the IL
code, metadata, constants, string literals and static array data.

[`tools/pediff.py`](tools/pediff.py) (Python 3, standard library only) compares two DLLs byte by byte and
reports which PE/metadata field each differing byte belongs to:

```
python tools\pediff.py bin\BawsaqOffline.dll path\to\released\BawsaqOffline.dll
```

Expected output (the exact counts vary by a byte or two, depending on how many characters of the random
GUIDs happen to match):

```
sizes: 33792 33792
differing bytes: 47
  COFF TimeDateStamp                                 3
  <PrivateImplementationDetails>{GUID} class name    28
  Metadata #GUID (module MVID)                       16
UNEXPLAINED: none
```

`UNEXPLAINED: none` means the released DLL was built from this exact source.

Since this is a managed .NET assembly, the released DLL can also be opened directly in a decompiler such as
[ILSpy](https://github.com/icsharpcode/ILSpy) or dnSpy and compared with the source.

## Verify the embedded x64 routine

The source contains an 88-byte x86-64 routine as a byte array (`STUB`). [docs/STUB.md](docs/STUB.md) has its
annotated disassembly. To disassemble it yourself straight from the source:

```
pip install capstone
python tools\disasm_stub.py src\BawsaqOffline.cs
```

## Packaging (how the Nexus ZIP is laid out)

```
FixBAWSAQOffline-1.0.0.zip
  README.txt, LEIA-ME.txt (Portuguese), CHANGELOG.txt, LICENSE.txt
  scripts\BawsaqOffline.dll     <- bin\BawsaqOffline.dll from the build above
  scripts\BawsaqOffline.ini     <- scripts\BawsaqOffline.ini from this repository
  source\BawsaqOffline.cs       <- src\BawsaqOffline.cs
  source\build.bat
```
