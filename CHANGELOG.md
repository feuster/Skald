# Changelog

All notable changes to Skald are documented here.
Format: [Keep a Changelog](https://keepachangelog.com/en/1.1.0/)

---

## [1.8.0] — unreleased

### Added
- Scott Adams games in the ScottFree format (`.dat`): own engine (`Skald.Scott`, MIT), terminal and web client, room view
  in a window at the top, save/restore. Text only; no games are included.

### Changed
- README lists Claude Sonnet 5.6 among the AI models used

### Fixed
- Web save list: games with `_` in their file name (e.g. `1_baton`) are no longer split at the wrong place.

## [1.7.0] — 2026-12-22

### Added
- Hugo games (`.hex`, formats 2.2 to 3.1): own engine (`Skald.Hugo`, MIT) with windows, colours, pictures, WAV/MIDI/MP3
  sound and XM/S3M/MOD music (stereo), silent AVI (Cinepak) video, save/restore/undo, terminal and web client, recognition in disk images and archives. Format 1 games are not
  supported.
- Two freely redistributable Hugo games in `GAME/Hugo` (Persistence of Memory, Dragon Hunt).

### Fixed
- Terminal: after a game switched back from a coloured to the default background, plain text could keep the old colour.

### Changed
- README names the AI models used for development

## [1.6.0] — 2026-12-20

### Added
- Blorb files with a Z-Machine story (`.zblorb`, e.g. Inform 7 releases) can be played directly from `GAME` (terminal and browser); the file also supplies pictures and sounds
- Glulx (Inform 7): `.ulx` and `.gblorb` games run on a new Glulx virtual machine with a Glk layer (`Skald.Glulx`; text, status line, cover picture, slot-based saving in `SAVE/<game>_<slot>.glksav`; in-game pictures and graphics windows such as the Counterfeit Monkey map, text and background colours, sound channels, hyperlinks in the web client, timers during line input, text grid windows beside or below the text, pictures floating beside the text, mouse clicks in terminal and web, games that echo their own input); Glulxercise and most of Plotkin's other Glulx unit-test games pass (Unicode case mapping and normalisation, resource streams); Blorb metadata (`IFmd`), cover picture (`Fspc`) and sound loops (`Loop`) are read

### Fixed
- Glulx: style hints (colours, weight) set by a game only apply to windows opened afterwards, as in the Glk specification (Counterfeit Monkey no longer shows white text stripes on a black background)
- `set_true_colour` (Z-Machine 1.1) was ignored: games now get their 15-bit RGB colours

## [1.5.0] — 2026-12-16

### Added
- Level 9 games (A-code v1-v4: game data `.l9`, Spectrum snapshots `.sna`) with line-drawn pictures (`<name>.pic`; terminal Sixel, browser image) and the bitmap pictures of the V4 games (port of Level9 `bitmap.c`, all formats; PC editions start from `gamedat1.dat`): terminal and web, SAVE/RESTORE through the slot dialogs (`SAVE/<game>_<slot>.l9sav`); new GPL-2.0-or-later module `Skald.Level9` (port of the Level9 5.3 interpreter); tests play the scripts of the Level9 test suite against its reference transcripts
- Open the GAME folder from the game selection: terminal entry `[Open GAME folder]`, browser folder button (only for a browser on the server machine); the terminal game selection also has `<- Back` to the main menu and is shown even for a single game
- Unpack disk images and archives in GAME (terminal game selection `[Unpack disk images and archives]`, browser button on the server machine): ZIP, GZIP, Amiga ADF, C64 D64, Amstrad CPC DSK, Apple II DSK, Atari 8-bit ATR (both sides), BBC Micro DFS and raw disks, also nested, plus Blorb files with a Z-Machine story (`.zblorb` -> story + `.blb`); files go to `GAME/_extracted/<image>/`, games found in them (Z-Machine, also raw Infocom stories on disks without a file system; Magnetic Scrolls, TADS 3, Level 9 with its line-drawn pictures) are reported and listed; games already in GAME are skipped (Z-Machine: same version, release, serial and checksum), the originals stay untouched; optional automatic mode (setting "Auto-unpack images" / `autoExtractImages`, off by default) unpacks new or changed images whenever the game list is shown

### Fixed
- Level 9 pictures in the browser came after the prompt instead of before it
- Z-Machine V8 games (e.g. Inform 7 releases) crashed with "Unknown opcode" or "Local variable out of range": `pull` used the V6 form (with a store byte) for V8 too
- macOS metadata files (`__MACOSX/._name.t3`) were listed as games: folders named `__MACOSX` or starting with `.` are now ignored, also inside archives

### Changed
- Header line of the terminal menu, the `--web` start output and the web status line lists all engines (Z-Machine, Magnetic Scrolls, TADS 3, Level 9)
- Version number only in the `VERSION` file: the build reads it (assembly and file version), as do `build.ps1`, `installer/build-msi.ps1` and CI

## [1.4.0] — 2026-12-16

### Added
- TADS 3: new module `Skald.Tads` (independent T3 VM implementation written from the published T3 specification, MIT); `.t3` games run in terminal and web (tested: Get Corn, According to Cain, Return to Ditch Day, Space Shooter); in-game SAVE/RESTORE (Skald slot dialog, `SAVE/<game>_<slot>.t3sav`), UNDO and RESTART; the web restart button types the game's RESTART
- TADS 3 screen: banners (status line, side and bottom banners, text grids; pictures in banners on every side), HTML subset in the main window (styles, colours, links, tables, `<img>`), external resource bundles `.3r0`-`.3r9`
- TADS 3 sound: Ogg Vorbis, WAV and MP3 in layers (terminal and browser); per-layer queues like HTML TADS (`sequence` replace/random/cycle, `interrupt`, `cancel`), fade-in/fade-out and crossfades (terminal: Windows only)
- TADS 3 library support: BigNumber, ByteArray, CharacterSet, File (only inside `SAVE`), regular expressions, GrammarProd, catchable run-time errors, special files `LibraryDefaultsFile`/`WebUIPrefsFile`, indexed dictionary lookups. Not yet: MIDI, `<body>` colours, styles in data tables, real-time input timeouts, source locations in stack traces (needs debug builds)
- TADS 3 WebUI games (`tads-net`): the game's own HTTP server, opened in the browser from the terminal and in a new tab from the web version; `String.specialsToHtml`, random string templates
- TADS 3 now also plays Koustrea's Contentment and The Elysium Enigma to the end; parser readings ranked like the reference interpreter (fixes "You see no in xyzzy here."), `String.specialsToText`, unbalanced groups in regular expressions, garbage collection of unreachable objects; `SKALD_RANDOM_SEED` also survives the game's `randomize()`
- TADS 3 tested with more games (adv3 and adv3Lite): Gun Mute and Under the Cognomen of Edgar Allan Poe played to the end, The Devil in the Details, Blighted Isle and Prince Quisborne start and play; new string methods `splice`, `urlEncode`, `urlDecode`, `sha256`, `digestMD5`, `findAll`
- TADS 3 terminal: when a side banner appears or changes size, the text already in the main window is written again inside the new margins (before, the banner covered its first columns, e.g. Prince Quisborne's intro); text also comes back after closing an in-game menu
- Magnetic Scrolls: animations of the Magnetic Windows editions (Wonderland, Corruption, Fish!, Guild of Thieves; 100 ms per step, played once like Magnetic): web in the background, terminal redrawn in place while the game waits for input (a key shows the last step)
- Magnetic Scrolls: Wonderland music (`.snd`, MIDI) rendered to WAV by a small built-in synth (one timbre, percussion as noise) and played in terminal and browser; TADS MIDI resources play through it in the terminal too
- Magnetic Scrolls: title music `<story>.mp3` (Magnetic Scrolls Memorial, like Magnetic.exe): terminal plays it while the title picture is shown, web from the start of the game until it ends or the game's own music starts; the web client now stops all sounds when the player leaves a game
- Setting "Center pictures": pictures in the text (Magnetic Scrolls incl. animations, TADS) and the title picture centred instead of left-aligned; terminal per `graphics.centerPictures` in config.json / settings menu, web per checkbox in the settings (applies to pictures already shown); V6 games keep the game's own layout
- Font 3 (character graphics) fully mapped to Unicode from WinFrotz's glyphs: Beyond Zork's map showed letters and digits ("D8A") instead of rooms and exits; now matches WinFrotz
- Terminal (V3-5/V8, Magnetic, TADS): erasing the screen/a window and lines scrolled in after styled text use the game background as explicit colour; in a translucent Windows Terminal only the cells with text were opaque
- Terminal: `[MORE]` when a screenful was written since the last input (Z-Machine V3-5/V8 and Magnetic, like Frotz; skipped with the automation port); the room made for a Magnetic picture is cleared in the game background (it showed the translucent terminal default)
- Animated Skald banner in the README, above the web game carousel and in the web About dialog
- Settings and About buttons on the web game carousel

## [1.3.0] — 2026-12-09

### Added
- Games are found in all subfolders of `GAME` (Infocom/Inform and Magnetic Scrolls); optional title picture `<story>.png` shown before the game in the terminal (Sixel) and in the web game selection
- Magnetic Scrolls games (`.mag` + `.gfx`/`.hnt`): The Pawn, Guild of Thieves, Jinxter, Corruption, Fish!, Myth, Wonderland and the Magnetic Windows editions, in console (pictures via Sixel, status line) and web (inline pictures); new GPL-2.0-or-later module `Skald.Magnetic` (port of Magnetic 2.3.1); walkthrough tests with the Magnetic solution scripts. Animations and music not yet supported
- Title and edition of Magnetic Scrolls games read from the story file (header), shown with the title picture
- Web: game selection as a carousel (cards with title picture, title and release; Skald icon when a game has no picture; arrow keys, Enter; remembers the last selected game, hint instead of the carousel when GAME is empty); header button "Games" returns from a running game to the carousel
- Magnetic Scrolls: SAVE/RESTORE use the same slot dialogs as Infocom games (web modal, terminal picker), also when the game asks for a filename itself
- Magnetic Scrolls: the Save/Load buttons work like typing SAVE/RESTORE; the game's "Are you sure (y/n)?" after the slot dialog is answered by the dialog (before, the next command was taken as the answer and nothing was saved)
- Web: sound effects play in the browser (HTML5 audio) instead of on the server machine, so remote players hear them
- Windows sound: the NAudio playback code was never compiled (missing WINDOWS symbol), so Windows played no sound at all; volume 1-8 of sound_effect was treated as 0-255 (inaudible), repeats were ignored (Sherlock's six chimes after "wait until 6")
- Setup: GAMES.md (game hints, terminal settings such as transparency) is installed and linked in the start menu ("Skald Spielhinweise"); the "Skald GAME-Ordner" start menu shortcut pointed to a non-existent System32\explorer.exe
- Sound: Blorb sounds (The Lurking Horror, Sherlock) did not play at all: the players cut 8 bytes off the AIFF file (Windows: "no FORM header"), and Sherlock's AIFFs lack the final pad byte NAudio needs; the duration for the TLH timing could not be computed either
- Linux sound: aplay cannot play AIFF, sounds are converted to WAV first
- V6 (terminal and web): the sentence space (ZSCII 11) no longer leaves a leading space on a wrapped line
- print_table starts every row in the column of the first one (Z-Machine Standard §15): Beyond Zork attribute screen labels aligned in web and terminal ("Endurance" was shifted)
- get_cursor in V4/V5 returns the real cursor of the upper window (was always 1,1)
- Terminal: console output is UTF-8; Beyond Zork's bars and arrow keys (font 3) were shown as `?` with the OEM code page
- Web: closing the browser tab ends the running game session; before, the game thread kept waiting for input forever (one leaked session per closed tab)
- Setup: the MSI licence dialog shows LICENSING.md as readable text (no Markdown marks, table as a list, paragraphs reflowed)
- Tests: web protocol end to end (load, input, save/restore dialogs, restart, disconnect), HTTP endpoints, config/theme files, Magnetic pictures; opening walkthroughs for Zork I, The Lurking Horror, Beyond Zork and Jigsaw
- Tests: TADS 3 games played to their ending (The Elysium Enigma 30/30, Koustrea's Contentment, Gun Mute 20/20, Under the Cognomen of Edgar Allan Poe; skipped without the game files) and the parser's reading order without game files
- Web: `/saves` lists all saved games (`.qzl` and `.msav`); `/saves/<id>` accepts subfolder ids and lists `.msav` too
- Web: AltGr keys (German `]` `\` `@` `{` `}`) reach the game; before, AltGr counted as Ctrl+Alt and was dropped (Beyond Zork character setup)
- Beyond Zork: Infocom graphics font (font 3) shown in V5 too: key hints as arrows ↑↓←→ (were `\ ] ! "`), attribute bars as blocks; notes in `docs/GAMES.md`
- Web: pointer cursor over clickable menu entries; AltGr characters in read_char mode arrive via the text field
- Web: a key press in read_char mode no longer adds an empty line to the output
- Web: menus in the upper window (Beyond Zork character setup) can be clicked: first click moves the highlight, a click on the highlighted entry chooses it
- Web text games: upper window keeps the game's colours (Beyond Zork menu highlight)
- Web text games: upper window (window 1) as fixed-pitch rows with reverse video (status lines drawn by the game, e.g. Jigsaw); erase_window paints the game background (e.g. Beyond Zork black instead of the theme colour)

### Changed
- Main menu and docs: "Skald Interactive Fiction Interpreter" with the supported engines (Z-Machine V3-V6/V8, Magnetic Scrolls)
- Licensing: binaries and setups are distributed under GPL-3.0-or-later (`LICENSING.md`, `COPYING`); Skald's own source stays MIT. The setups include the licence files and show GPLv3 in the licence dialog
- Story/companion file handling of the `GAME` folder in one place (`GameLibrary`), with unit tests

### Fixed
- Terminal settings menu crashed when setting the volume or undo slots: the prompt text "[0-255]" was read as Spectre markup. Prompts, menu entries, game and save names (e.g. "Zork [r88].z5") are now shown literally
- Unit tests for the terminal menus (settings, main menu, about, game choice, save/restore slots)
- The volume setting (`sound.volume`, 0-255) had no effect; it now scales game sounds on Windows (NAudio) and macOS (afplay). The system beep stays unchanged, Linux (aplay) has no volume control. Default is now 255 (full volume). In the web client it scales the HTML5 Audio volume in the browser
- Terminal settings: the volume is set with a slider (Left/Right +-5, Up/Down +-25, Home/End, Enter, Esc; cursor hidden while it is shown) instead of typing a number
- Sound volume is perceptual (logarithmic, -10 dB per halving like Windows Frotz) instead of linear, for game volumes 1-8 and the volume setting; quiet game sounds were too loud before

---

## [1.2.0] — 2026-12-09

### Added
- Named save slots for V6 in the console: `save`/`restore` ask for the slot name in the game text (Enter = default, Up/Down cycles through existing slot names)
- V6 graphics in the console via Sixel (half-block fallback); config section `graphics`, CLI `--graphics`
- V6 graphics in the browser (`--web`): canvas renderer (`WebGraphicIO`), graphics font bitmaps
  for frames, per-window fonts, `[MORE]` handling like Frotz
- Picture scalers via SharpScaler (scale2x, mmpx, scalefx, depixel, hqx, xbrz): config
  `graphics.scaler`, CLI `--scaler <id>`, terminal and web settings
- Journey: frame overlay drawn as 1-px Sixel lines (`graphics.frameOverlay`), inverted menu selection
- `[MORE]` prompt per window (Frotz line counting)
- Web client: character input mode (Enter, arrow keys as ZSCII 129-132), font size follows settings
- CLI `--help` / `-h`
- Program icon (exe, MSI incl. Apps & Features, AppImage) and banner: shown as Sixel in the console
  (startup output incl. `--web`, main menu, About; ASCII logo without Sixel or below 90 columns), in
  the web game-select overlay and About dialog; web favicon. Generated from `assets/` by `assets/make-assets.py`
- Walkthrough tests: ZorkZero (complete, 1000/1000), Shogun, Journey (part I), Arthur (to Crystal cave), Sherlock, Trinity (V4 prologue), Starcross
- MSI: desktop shortcuts for Skald and Skald Web; users may write to the GAME folder
- MSI: setup dialogs (licence, progress, completion) with Skald artwork, German on German systems
  (embedded language transform, English otherwise); uninstall optionally deletes all Skald data
  (games, saves, settings, `%APPDATA%\Skald`), default keeps everything
- `build.ps1` in the repository root: publish to `publish/`, MSI and AppImage to `release/`;
  setups carry the Git state in the file name and metadata (e.g. `skald-1.2.0-cd74230-win-x64.msi`)
- Console without story files: translated hint, `O`/`0` creates and opens the GAME folder
- README: screenshots (V6 games in the terminal with Sixel and in the browser, colour themes) in `docs/screenshots/`

### Changed
- Interpreter number 4 (Amiga, as WinFrotz) for Journey and in the web client
- Arthur uses WinFrotz colours (white on black, inverted status line)
- GAME, SAVE or DATA not writable next to the exe (e.g. Program Files): Skald uses
  `%APPDATA%\Skald\<folder>` (Linux `~/.config/Skald`) instead
- `--web` also restarts in Windows Terminal when the console has no Sixel
- Build scripts: publish without debug symbols to `publish/`, setups to `release/`
- MSI removes any installed Skald version (older, same or newer) before installing; data is kept
- Publisher "Skald Interactive Fiction Interpreter", copyright "© 2026 Alexander Feuster"

### Fixed
- Cancelling the save dialog (V3-8, web V6) no longer saves to the default slot anyway
- Settings were not saved when the install folder is not writable
- MSI was a 32-bit package and installed to `Program Files (x86)`; now x64
- Web: untranslated runtime texts ("No games found", "Disconnected", ...), wrong version 1.0.0
  in About, restore dialog without preselected save game (Load stayed disabled)
- AppImage build script used the wrong binary name (`skald` instead of `Skald`)
- Web: Restart in V6 games showed an empty page (canvas and picture cache were reset)
- Web: a replaced connection ("Load game" while playing, restart after a font size change) could set
  the status to "Disconnected" and block input
- V6 restart resets window, cursors and text style like Frotz (restore prompt appeared shifted right)
- Quetzal `Stks` chunk now follows the specification; saves are interchangeable with Frotz
  (old Skald saves still load)
- Many V6 layout fixes found by pixel comparison with WinFrotz (ZorkZero, Arthur, Shogun, Journey):
  window positions, margins, status line width (header 0x30), `erase_window -3`, signed picture
  coordinates, `window_style` bits, custom alphabet A1 in the dictionary encoder

---

## [1.0.0] — Unreleased

### Added

**Core Engine**
- Z-Machine versions 3, 4, 5 fully implemented (`ClassicMachine`)
- Z-Machine version 8 support (`LargeMachine`, max 512 KB story files)
- Z-Machine version 6 boot and execution (`GraphicMachine`, text-only, Phase 4)
- Complete opcode set: all 2OP, 1OP, 0OP, VAR and common EXT opcodes
- Correct `EnterRoutine` return address (critical bugfix)

**Memory & Addressing**
- Dynamic/Static/High memory regions with write protection
- Packed address resolution for all versions (v3×2, v4/v5×4, v6/v7×4+offset, v8×8)
- Delta snapshots (XOR against story original, trailing-zero trimmed)

**Z-Machine CPU**
- `ZStack`: evaluation stack + call frames, Quetzal serialisation/deserialisation
- `OpcodeDispatcher`: all four instruction forms (LONG/SHORT/VAR/EXT)
- `ExecutionLoop`: stream 3 (memory output), output streams, status line

**Text**
- `ZsciiEncoder`: alphabets A0/A1/A2, abbreviations (recursive), 10-bit ZSCII literals
- ZSCII–Unicode mapping including Appendix C extra characters (ZSCII 155–251)
- `DictionaryParser`: tokeniser with binary search, v3/v4+ word lengths

**Object Tree**
- v3 (255 objects, 32 attrs) and v4+ (65535 objects, 48 attrs) dual-mode
- Full property read/write, tree manipulation (insert/remove), null-object safety

**Save/Restore**
- Quetzal 1.4 IFF FORM/IFZS save/load
- CMem (XOR-delta RLE compressed) write; CMem + UMem read
- Call stack serialisation via `ZStack.SerialiseFrames` / `DeserialiseFrames`
- Configurable undo slots (default 50) with `@save_undo` / `@restore_undo`

**Sound**
- Blorb 2.0 IFF FORM/IFRS parser (RIdx, AIFF, PNG, Reso chunks)
- Windows: NAudio `AiffFileReader` + `WaveOutEvent`
- Linux: `aplay` process wrapper
- macOS: `afplay` process wrapper
- `NullSoundPlayer` singleton (no-op, used when no Blorb present)

**Terminal UI** (`Skald.Terminal`)
- Spectre.Console TUI: game picker, about screen, main menu
- `TerminalIO`: word-wrap buffer, ANSI colours, bold/italic/fixed/reverse styles
- Status line (cursor-repositioned), split window (basic), erase window
- Transcript writer (stream 2), command recording/playback (stream 4)
- `ReadLineAsync` / `ReadCharAsync` with timeout support

**Web Interface** (`Skald.Web`, Phase 3)
- ASP.NET Core WebSocket game host
- `WebSocketIO`: full `IZMachineIO` adapter over WebSocket
- JSON message protocol (`ServerMessage` / `ClientMessage`, polymorphic)
- Routes: `GET /` (status), `GET /games` (story list), `GET /ws` (WebSocket), `GET /play` (browser client)
- Embedded single-page browser client (HTML/CSS/JS, no external assets)

**Configuration**
- `DATA/config.json` with all options (language, theme, font, sound, undo slots, etc.)
- Language auto-detection from OS culture; English and German strings
- 7 colour themes

**Testing (205+ Tests)**
- `ResultTests` (10), `LocaleDetectorTests` (5), `RuntimeErrorPolicyTests` (5)
- `NullSoundPlayerTests` (5), `QuetzalServiceTests` (8)
- `ZHeaderTests` (8), `MemoryManagerTests` (16), `ZStackTests` (19)
- `BlorbResourceMapTests` (8), `LargeMachineTests` (7)
- `ObjectTreeTests` (12), `DictionaryParserTests` (10), `ZsciiEncoderTests` (12)
- `ClassicMachineIntegrationTests` (7), `TerminalIOTests` (10)
- `PrintOpcodeTests` (6), `SpecComplianceTests` (10)
- `FullPipelineTests` (8), `GameLoopTests` (4)
- `ExecutionLoopTests` (20), `VariableAccessTests` (9)

**Packaging** (Phase 5)
- Windows: self-contained `.exe`, WiX 5 `.msi` installer
- Linux: self-contained binary, AppImage
- GitHub Actions CI: build+test (Windows+Linux matrix), release publishing

### Known Limitations

- v6 (GraphicMachine): boots and executes but graphic rendering is not yet implemented
- `@save` / `@restore` use a single "save" slot (no interactive slot picker yet)
- Transcript-bit restore after `@restore` relies on memory snapshot (correct)
- Sound timing for The Lurking Horror (TLH) not yet tuned to Amiga rhythm

---

*See `CLAUDE.md` for full architecture documentation and development notes.*
