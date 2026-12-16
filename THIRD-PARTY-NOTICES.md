# Third-Party Notices

## SharpScaler (pixel-art picture scalers)

Skald uses [SharpScaler](https://github.com/feuster/SharpScaler) 1.0.0 (package `SharpScaler.All`) for the optional
picture scalers (Scale2x, MMPX, ScaleFX, Depixelizing, hqx, xBRZ). The packages are vendored in `libs/nuget/`
(see `nuget.config`) because SharpScaler is not published on nuget.org.

- `SharpScaler` (core algorithms): MIT
- `SharpScaler.Hqx`: LGPL
- `SharpScaler.Xbrz` (port of xBRZ by Zenju, HqMAME project): GNU General Public License v3

Credits and licence details of the individual algorithms are listed in the SharpScaler repository.

Because `SharpScaler.All` includes the GPLv3 xBRZ part, distributing Skald binaries requires that the combined work is
made available under GPLv3-compatible terms (including source).

## Magnetic (Magnetic Scrolls interpreter)

`src/Skald.Magnetic` is a C# port of the emulator core (`Generic/emu.c`) of [Magnetic](https://github.com/DavidKinder/Magnetic) 2.3.1
by Niclas Karlsson, David Kinder, Stefan Meier and Paul David Doherty, Copyright (C) 1997-2023 Niclas Karlsson.
Licence: GNU General Public License v2 or later (`src/Skald.Magnetic/COPYING`). The solution scripts in
`src/Skald.Tests/Walkthroughs/Magnetic/*.rec` come from the same project.

## Level9 (Level 9 interpreter)

`src/Skald.Level9` is a C# port of `level9.c` from [Level9](https://github.com/DavidKinder/Level9) 5.3,
Copyright (c) 1996-2026 Glen Summers and contributors (David Kinder, Alan Staniforth, Simon Baldwin, Dieter Baron,
Andreas Scherrer). Licence: GNU General Public License v2 or later (`src/Skald.Level9/COPYING`). The test scripts and
reference transcripts in `src/Skald.Tests/Walkthroughs/Level9/` come from its test suite (L9TestSuite by Andreas Scherrer).

## StbImageSharp and NVorbis (TADS 3 pictures and sounds)

- [StbImageSharp](https://github.com/StbSharp/StbImageSharp) 2.30.15 decodes JPEG/PNG resources of TADS games
  (C# port of stb_image by Sean Barrett): public domain / MIT.
- [NVorbis](https://github.com/NVorbis/NVorbis) 0.10.5 decodes Ogg Vorbis sounds of TADS games: MIT.

Skald binaries as a whole: GPL-3.0-or-later, see [LICENSING.md](LICENSING.md).
