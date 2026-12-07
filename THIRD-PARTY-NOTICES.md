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