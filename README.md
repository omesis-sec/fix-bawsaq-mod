# Fix BAWSAQ Offline

Restores the **BAWSAQ stock exchange** (`www.bawsaq.com`) in **GTA V Story Mode** without Rockstar's online
services. A [Script Hook V .NET](https://github.com/scripthookvdotnet/scripthookvdotnet) script, MIT licensed.

- Nexus Mods page: <https://www.nexusmods.com/gta5/mods/2750>
- Full source: [`src/BawsaqOffline.cs`](src/BawsaqOffline.cs) (a single C# file, ~1200 lines)
- How to build it yourself: **[BUILD.md](BUILD.md)**
- Why antivirus / file scanners may flag it, and what each sensitive call does: **[SECURITY.md](SECURITY.md)**

## What it does

In Story Mode, `www.bawsaq.com` depends on Rockstar's online services. Without them the site only shows
"down for maintenance", and many players cannot use the exchange at all (including for Lester's
assassination missions). This mod makes the exchange work again, offline, like the game's own website:

- `www.bawsaq.com` opens normally: listing, company pages with chart, high/low, price movement, buying and
  selling, portfolio.
- Lester's assassination missions affect BAWSAQ stocks exactly as in the original game (Betta
  Pharmaceuticals, Fruit, Facade, Vapid...). These effects are calculated by the game itself; the mod does not
  change them.
- The market is alive: each company's price moves every 30 in-game minutes and records a history point at
  00:00, 08:00 and 16:00, the same rhythm the game uses for the LCN exchange.
- Starting prices are the last real BAWSAQ prices (April 2026 listing).
- No on-screen messages, no menus, no keys.
- **No game files are modified.** Everything happens in the game's own memory while it runs, and every change
  is verified before it is written.
- **No network access**, and it never does anything in GTA Online.

## Requirements

- GTA V **Legacy**, game versions **1.0.2372.0** or **1.0.3889.0** (Steam, Rockstar Games Launcher or Epic). Any other version
  (and GTA V Enhanced) is detected and the mod stays idle.
- [Script Hook V](http://www.dev-c.com/gtav/scripthookv/) matching your game build.
- [Script Hook V .NET](https://github.com/scripthookvdotnet/scripthookvdotnet/releases) 3.x (tested with 3.1.0 and 3.7.0).
- Microsoft .NET Framework 4.8.

## Installation

1. Install Script Hook V and Script Hook V .NET.
2. Copy `BawsaqOffline.dll` (from the Nexus download, or [built yourself](BUILD.md)) and
   [`scripts/BawsaqOffline.ini`](scripts/BawsaqOffline.ini) into `Grand Theft Auto V\scripts\`.
3. Start Story Mode, open the phone browser and go to `www.bawsaq.com`.

To uninstall, delete `BawsaqOffline.dll`, `BawsaqOffline.ini`, `BawsaqOffline.market.txt` and
`BawsaqOffline.log` from the `scripts` folder. Saves are not changed by the mod.

## Settings (`scripts/BawsaqOffline.ini`)

| Key                 | Default | Meaning                                                            |
|---------------------|---------|--------------------------------------------------------------------|
| `Enabled`           | `true`  | Turn the mod on or off.                                            |
| `ShowNotifications` | `false` | Small notification when the browser is patched or the mod is idle. |
| `DebugKey`          | `None`  | Key (e.g. `F10`) that shows the mod status on screen.              |
| `WriteLog`          | `true`  | Write `scripts\BawsaqOffline.log`.                                 |

## Files the mod creates

Only inside `Grand Theft Auto V\scripts\`:

- `BawsaqOffline.market.txt`: market data (prices and history). Delete it to restart the market.
- `BawsaqOffline.log` (and `.log.old`): short log for bug reports.

## Repository layout

```
src/BawsaqOffline.cs       the whole mod
build.bat                  build script (same compiler and options as the released DLL)
scripts/BawsaqOffline.ini  default settings shipped with the mod
docs/STUB.md               annotated disassembly of the 88-byte x64 routine embedded in the source
tools/pediff.py            compares your build with the released DLL
tools/disasm_stub.py       disassembles the x64 routine straight from the source
```

## Credits

- omesis-sec: Fix BAWSAQ Offline
- Alexander Blade: Script Hook V
- Script Hook V .NET contributors
- Rockstar Games: Grand Theft Auto V

## License

[MIT](LICENSE)
