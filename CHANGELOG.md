# Changelog

## 1.1.0

- Added support for GTA V Legacy **1.0.3889.0** alongside **1.0.2372.0** via per-build profiles (globals,
  `appinternet`/`stock_controller` program headers, native table indexes, and bytecode patches).

## 1.0.0

- First public release.
- `www.bawsaq.com` works in Story Mode without online services (listing, company pages with chart,
  buying/selling, portfolio).
- Live offline market starting from the last real BAWSAQ prices (April 2026): 30-minute price steps and
  history points at 00:00/08:00/16:00 (same rhythm as the LCN exchange).
- Lester's assassination missions affect BAWSAQ stocks as in the original game.
- High/low/change computed with the original game formulas.
- Silent by default: no on-screen messages; optional settings in `BawsaqOffline.ini`.
- Supports GTA V Legacy 1.0.2372.0; any other version is detected and the mod stays idle.
