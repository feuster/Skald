# Test Story Files

Place the following Z-Machine test story files here.
They are not included in the repository for copyright reasons.

## Required for CI

| File | Source | Tests |
|---|---|---|
| `czech.z5` | [IF Archive](https://ifarchive.org/if-archive/infocom/interpreters/tools/czech_0_8.zip) | General Z-Machine compliance (Spec 1.0 + 1.1) |
| `praxix.z5` | [eblong.com/zarf](http://eblong.com/zarf/ftp/praxix.z5) | Standard 1.1 + 1.2 (gestalt) |
| `etude.z5` | [IF Archive](https://ifarchive.org/if-archive/infocom/interpreters/tools/etude.tar.Z) | IO compliance |
| `strictz.z5` | [IF Archive](https://ifarchive.org/if-archive/infocom/interpreters/tools/strictz.z5) | Error handling with corrupt story files |
| `unicode.z5` | [GitHub](https://github.com/jeffnyman/zifmia/blob/master/testers/unicode.z5) | Unicode input/output |

## Optional smoke tests

| File | Purpose |
|---|---|
| `zork1.z3` | Phase 1a milestone: Zork I runs end-to-end |
| `trinity.z4` | v4 feature coverage |
| `curses.z5` | v5 feature coverage (uses many EXT opcodes) |
| `jigsaw.z8` | v8 / LargeMachine smoke test |

## Adding as git submodule (recommended)

```bash
git submodule add https://github.com/jeffnyman/zifmia src/Skald.Tests/testfiles/zifmia
```

The zifmia repository contains czech, etude, and strictz story files.
