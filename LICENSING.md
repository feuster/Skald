# Skald licensing

**Skald binaries and setups (MSI, AppImage, `Skald.exe`) are distributed under the
GNU General Public License, version 3 or (at your option) any later version (GPL-3.0-or-later).**
The full licence text is in [COPYING](COPYING).

Why GPL for the binaries: they include two GPL-licensed parts, and GPL-3.0-or-later is the most permissive
licence that satisfies both of them:

| Part | Licence |
|---|---|
| Skald's own source code (all projects except `src/Skald.Magnetic` and `src/Skald.Level9`) | [MIT](LICENSE), Copyright © 2026 Alexander Feuster |
| `src/Skald.Magnetic` (C# port of the Magnetic interpreter by Niclas Karlsson, David Kinder, Stefan Meier and Paul David Doherty) | GPL-2.0-or-later ([src/Skald.Magnetic/COPYING](src/Skald.Magnetic/COPYING)) |
| `src/Skald.Level9` (C# port of the Level 9 interpreter by Glen Summers, David Kinder, Alan Staniforth, Simon Baldwin, Dieter Baron and Andreas Scherrer) | GPL-2.0-or-later ([src/Skald.Level9/COPYING](src/Skald.Level9/COPYING)) |
| SharpScaler.Xbrz (port of xBRZ by Zenju) | GPL-3.0 |
| other third-party libraries | see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) |

The MIT licence of Skald's own code stays in force: you may reuse those source files under MIT terms on their own.
The combined program, as shipped, must be passed on under GPL-3.0-or-later, together with its source code
(https://github.com/feuster/Skald).

Game files (Infocom, Magnetic Scrolls, Level 9 and others) are not part of Skald and are not covered by these licences.
The games kept in the repository under `GAME/` keep their own terms (for Hugo see `GAME/Hugo/README.md`).
