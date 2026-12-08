# Graph Report - Skald  (2026-12-08)

## Corpus Check
- 239 files · ~0 words
- Verdict: corpus is large enough that graph structure adds value.

## Summary
- 3729 nodes · 8731 edges · 222 communities (124 shown, 98 thin omitted)
- Extraction: 82% EXTRACTED · 18% INFERRED · 0% AMBIGUOUS · INFERRED: 1565 edges (avg confidence: 0.84)
- Token cost: 79,639 input · 0 output

## Community Hubs (Navigation)
- Z-Machine Execution Loop
- Frotz Frame Window
- FrameOverlay
- Frotz App Commands
- V6 Window Manager
- FrotzCore.cpp
- Frotz App Init & Settings
- Frotz Text Window
- Frotz Screen Output
- Terminal Graphic IO
- Execution Loop Tests
- ISoundPlayer
- Frotz Memory & Restart
- Terminal Text IO
- Journey Part I
- IZMachineIO Interface
- Frotz Dialogs & Dark Mode
- Object Tree
- Z-Stack & Call Frames
- Frotz Process & Math Ops
- Frotz Translation DLLs
- MemoryManager
- FrotzWnd.cpp
- Quetzal Save/Restore
- Solution & Project Files
- PNG Decoding & Pictures
- Frotz Streams & Files
- WebSocket Messages
- Frotz Options Pages
- Game Walkthroughs & Scripts
- MockIO & Terminal IO Tests
- Frotz About Dialogs
- IntPtr
- Frotz Text Decoding
- Frotz Docs & Options
- ZSCII & Dictionary Parsing
- Frotz Game Patches
- Image Compositor
- Frotz Blorb Library
- Frotz Options Dialog
- Frotz Image Loading
- Frotz Object Ops
- Frotz Graphics (FrotzGfx)
- Frotz Sound
- Skald.Tests
- Web Graphic IO (Canvas)
- OpcodeDispatcher
- Frotz Variables & Tables
- SherlockWalkthroughTests
- TerminalApp.LoadAndPlayAsync
- SixelEncoder.Encode
- OnDpiChanged
- DictionaryParser
- InterpreterConfig
- TerminalIOTests
- OptionsDisplayPage
- TextToSpeech
- Walkthrough Test Harness
- ScriptIO
- WebSocketHandler.cs
- JourneyIO
- ZHeader
- FrotzSound.h
- FullPipelineTests
- Skald.Memory
- ZColor
- print_string
- MemoryManager.Load
- GameInfo
- WebSocket Handler & Plugins
- Skald.IO
- ClassicMachine
- BlorbResourceMap
- Result
- FrotzSound
- BlorbResourceMap.Load
- Paint
- WebSocketIO
- FrotzApp::OnViewOptions
- FrotzSoundAIFF
- zdis.py
- TerminalApp.cs
- Previously uncharted masses (UM series
- PictureScalerTests
- GraphicMachine
- PictureScaler
- InterpreterConfig (DATA/config.json
- Type
- WebGraphicIO.Put
- RealStoryTests.RunSteps
- wf-lib.ps1
- FrotzSoundOGG
- PngDecoder
- LargeMachine
- JourneyWalkthroughTests.Play
- WebGraphicIO (V6 canvas, server-side pix
- ScrollbackDialog
- GetDefaultColour
- TerminalApp.ShowSettings
- TextStyle
- Zork Zero in Windows Frotz (Reference Sc
- ResxLocalizer
- RuntimeErrorPolicy
- PictureScalerTests (107)
- GraphicMachine (v6
- ThemeConfig
- InlineData
- SpecComplianceTests.Boot
- VariableAccessTests.MakeLoop
- ClassicMachine (v3-v5
- TerminalGraphicIO
- pw-live.js
- PngDecoder (117)
- ClassicMachine Core
- PrintOpcodeTests
- GameFileDialog
- Shogun.z6 vs WinFrotz alignment
- _SIGDN
- FrotzWnd.h
- CreateMODFromSONG
- WebSocketHandlerOptions
- AppDirectoryService
- ZorkZero compass (9 layers pic 17..24, 4
- ExecutionLoop
- CLAUDE_HISTORY.md (Skald archive
- Skald Z-Machine Interpreter (project spe
- ListFonts
- SampleData
- Dictionary
- MachinePluginBase
- IGraphicIO (SetColourRaw, AmigaInterpret
- Changelog 1.0.0
- QuetzalService (Quetzal 1.4 save/restore
- WinFrotz reference interpreter (Frotz.ex
- Arthur.z6
- BlorbTaskCallback
- GUI automation pitfalls (SendKeys, wt.ex
- Window 7 banner and pillars (pic 5, 497,
- sg-lib.ps1
- Frotz.sln
- Toolbar Icon Strip (restart, open, save,
- zz-lib.ps1
- Charted asteroids (AX series
- List
- GraphicMachine (148)
- Screenshot.exe CLI tool
- option
- SetModalDialog
- BlorbTaskState
- run-cmds.ps1
- ExitStatus
- Show_iFiction
- Fonts
- ExecutionLoop.Op_Restart
- fallback-screenshot.ps1
- SixelLayerTest.csproj
- FrotzSoundMP3::Impl
- Input mode line vs char (InputRequestMes
- Required CI test stories (czech, praxix,
- Infocom Logo Bitmap 256x256
- build-appimage.sh
- Object tree (v3/v4+ dual mode
- Frotz
- Help Icon (purple book
- New Icon (blank page
- Options Icon (dialog with checkboxes
- Margin reset fix (cursor follows left ma

## God Nodes (most connected - your core abstractions)
1. `Result` - 197 edges
2. `ExecutionLoop` - 168 edges
3. `FrotzWnd` - 133 edges
4. `FrotzApp` - 126 edges
5. `TerminalGraphicIO` - 117 edges
6. `WebGraphicIO` - 86 edges
7. `FrotzFrameWnd` - 76 edges
8. `TerminalIO` - 65 edges
9. `MockIO` - 56 edges
10. `ObjectTree` - 49 edges

## Surprising Connections (you probably didn't know these)
- `sherlock-cmds.txt (root copy of Sherlock command script)` --semantically_similar_to--> `Sherlock command script (Sherlock_Commands.txt)`  [INFERRED] [semantically similar]
  sherlock-cmds.txt → GAME/Sherlock_Commands.txt
- `Interpreter number 4 (Amiga) like WinFrotz` --semantically_similar_to--> `Interpreter number 4 (Amiga) as web default`  [INFERRED] [semantically similar]
  CLAUDE.md → docs/WEB_GRAFIK.md
- `Test suites (czech, praxix, etude, strictz, unicode, curses, ZorkZero)` --semantically_similar_to--> `Required CI test stories (czech, praxix, etude, strictz, unicode)`  [INFERRED] [semantically similar]
  docs/REFERENCE.md → src/Skald.Tests/testfiles/README.md
- `CLI options (--story, --web, --port, --lang, --theme, --graphics, --scaler)` --references--> `PictureScaler (graphics.scaler)`  [INFERRED]
  README.md → docs/REFERENCE.md
- `J2: Journey walkthrough unit tests` --semantically_similar_to--> `ZorkZeroWalkthroughTests (Prolog to step 3, seed 1)`  [INFERRED] [semantically similar]
  CLAUDE.md → docs/WEB_GRAFIK.md

## Import Cycles
- None detected.

## Hyperedges (group relationships)
- **ZorkZero parser crash/stack fix chain (#54-#59)** — claude_history_store_byte_opcode_bugs, claude_history_v6_user_stack, claude_history_bug_59_push_pop_stack, claude_history_bug_55_restart_v6 [EXTRACTED 1.00]
- **Zork Zero V6 framed layout (banner, compass, pillars)** — claudetools_windowsfrotz_src_zork0_banner_status_line, claudetools_windowsfrotz_src_zork0_compass_rose, claudetools_windowsfrotz_src_zork0_pillar_border [EXTRACTED 1.00]
- **Frotz output stream pipeline (decode, buffer, distribute to streams)** — claudetools_windowsfrotz_src_generic_guide_output_streams, claudetools_windowsfrotz_src_generic_guide_redirect_c, claudetools_windowsfrotz_src_generic_guide_screen_c, claudetools_windowsfrotz_src_generic_guide_file_types [EXTRACTED 1.00]
- **Navigable targets plotted by range/theta/phi** — game_starcross_map_uncharted_masses, game_starcross_map_asteroids, game_starcross_map_polar_coordinates [EXTRACTED 1.00]
- **Z-Machine plugin hierarchy (MachinePluginBase implementations)** — docs_reference_machinepluginbase, docs_reference_classicmachine, docs_reference_largemachine, docs_reference_graphicmachine [EXTRACTED 1.00]
- **Riddle locations yielding inscribed gems** — game_sherlock_walkthrough_under_london_bridge, game_sherlock_walkthrough_big_ben, game_sherlock_walkthrough_wax_museum, game_sherlock_walkthrough_trafalgar_square, game_sherlock_walkthrough_bank_vault, game_sherlock_walkthrough_tower_of_london, game_sherlock_walkthrough_gems [EXTRACTED 1.00]
- **Terminal V6 picture rendering pipeline** — docs_reference_terminalgraphicio, docs_reference_sixelcapability, docs_reference_sixelencoder, docs_reference_picturescaler, docs_reference_frameoverlay [EXTRACTED 1.00]
- **Walkthrough command-script DSL (!key, @if, @until, @re, # comments)** — game_sherlock_commands_key_directive, game_sherlock_commands_if_directive, game_sherlock_commands_until_directive, game_sherlock_commands_re_directive [EXTRACTED 1.00]
- **Web V6 canvas architecture** — docs_web_grafik_webgraphicio, docs_web_grafik_websocketio, docs_web_grafik_clienthtml, docs_web_grafik_draw_ops, docs_web_grafik_metric_handshake, docs_web_grafik_igraphicio [EXTRACTED 1.00]
- **Windows Frotz Infocom application icon assets** — claudetools_windowsfrotz_src_win_icon_infocom_bitmaps_256x256_infocom_logo_256, claudetools_windowsfrotz_src_win_icon_infocom_infocom_infocom_logo, claudetools_windowsfrotz_src_win_res_toolbar_toolbar_strip [INFERRED 0.55]
- **Game walkthrough/command test data** — game_sherlock_commands_document, game_starcross_commands_document, game_zorkzero_commands_document, game_shogun_walkthrough_document [INFERRED 0.75]
- **Keeping graphics visible after scroll (#73/#79/#82/#114)** — claude_history_decstbm_scroll_region, claude_history_window7history_replay, claude_history_window1_text_redraw, claude_history_frame_batching [INFERRED 0.85]
- **v6 picture rendering pipeline (decode, composite, encode)** — claude_history_blorbresourcemap, claude_history_pngdecoder, claude_history_imagecompositor, claude_history_sixelencoder, claude_history_terminalgraphicio [INFERRED 0.85]
- **Frotz interpreter options (core variables and WinFrotz dialog)** — claudetools_windowsfrotz_src_generic_guide_option_expand_abbreviations, claudetools_windowsfrotz_src_generic_guide_option_margins, claudetools_windowsfrotz_src_generic_guide_option_context_lines, claudetools_windowsfrotz_src_win_help_options_expand_abbreviations, claudetools_windowsfrotz_src_win_help_options_display_margins, claudetools_windowsfrotz_src_win_help_options_more_prompt [INFERRED 0.85]
- **Journey party members** — game_journey_walkthrough_praxix, game_journey_walkthrough_minar, game_journey_walkthrough_esher, game_journey_walkthrough_bergon, game_journey_walkthrough_tag [INFERRED 0.85]
- **Handling game randomness in scripted walkthroughs** — game_sherlock_commands_heartbeat_branch, game_sherlock_commands_safe_dial, game_sherlock_commands_tower_password, game_starcross_commands_um_branch, game_zorkzero_commands_random_seed [INFERRED 0.85]
- **Windows Frotz help-page toolbar/menu icon set** — claudetools_windowsfrotz_src_win_help_about_about_icon, claudetools_windowsfrotz_src_win_help_help_help_icon, claudetools_windowsfrotz_src_win_help_new_new_icon, claudetools_windowsfrotz_src_win_help_open_open_icon, claudetools_windowsfrotz_src_win_help_options_options_icon, claudetools_windowsfrotz_src_win_help_save_save_icon, claudetools_windowsfrotz_src_win_help_scroll_scroll_icon [INFERRED 0.85]

## Communities (222 total, 98 thin omitted)

### Community 0 - "Z-Machine Execution Loop"
Cohesion: 0.06
Nodes (17): ExecutionLoop, GetPictureCount, GetPictureData, GetPictureDims, GetPictureRelease, OnRestore, OnRestoreUndo, OnRuntimeError (+9 more)

### Community 1 - "Frotz Frame Window"
Cohesion: 0.04
Nodes (23): FrotzFrameWnd::OnBackWord(), FrotzFrameWnd::OnHotDebug(), FrotzFrameWnd::OnHotHelp(), FrotzFrameWnd::OnHotPlayback(), FrotzFrameWnd::OnHotQuit(), FrotzFrameWnd::OnHotRecord(), FrotzFrameWnd::OnHotRestart(), FrotzFrameWnd::OnHotSeed() (+15 more)

### Community 2 - "FrameOverlay"
Cohesion: 0.06
Nodes (11): FrameOverlay, CellH, Cells, CellW, Count, MidLine, SixelCapability, TerminalRelauncher (+3 more)

### Community 3 - "Frotz App Commands"
Cohesion: 0.03
Nodes (38): FrotzApp, m_blorbFile, m_blorbMap, m_colours, m_defaultBack, m_defaultFore, m_exitPause, m_fastScroll (+30 more)

### Community 4 - "V6 Window Manager"
Cohesion: 0.08
Nodes (11): IGraphicIO, AmigaInterpreter, FontPixelHeight, FontPixelWidth, ManualWindow0Scroll, NewlineObserver, WindowLayout, WindowManager (+3 more)

### Community 5 - "FrotzCore.cpp"
Cohesion: 0.07
Nodes (46): is_terminator(), read_number(), read_string(), z_make_menu(), z_read_mouse(), console_read_input(), pad_status_line(), screen_char() (+38 more)

### Community 6 - "Frotz App Init & Settings"
Cohesion: 0.05
Nodes (11): FrotzApp::ExitInstance(), FrotzApp::InitInstance(), FrotzApp::OnAppAbout(), FrotzApp::OnAppAboutGame(), FrotzApp::OnFileNew(), FrotzApp::OnFileOpen(), FrotzApp::OnFileSave(), CResString::CResString() (+3 more)

### Community 7 - "Frotz Text Window"
Cohesion: 0.04
Nodes (42): FrotzWnd, DrawCursor, m_visible, m_wnd, m_allowResize, m_bitmap, m_buildMenus, m_charBitmap (+34 more)

### Community 8 - "Frotz Screen Output"
Cohesion: 0.09
Nodes (52): flush_buffer(), amiga_screen_model(), colour_in_use(), console_read_key(), erase_screen(), erase_window(), get_current_window(), get_max_width() (+44 more)

### Community 9 - "Terminal Graphic IO"
Cohesion: 0.09
Nodes (11): TerminalGraphicIO, BlackWhiteTheme, BoldIsBright, EraseLineCellPixels, FrameCaptureEnabled, IsShogun, ManualWindow0Scroll, NewlineObserver (+3 more)

### Community 11 - "ISoundPlayer"
Cohesion: 0.07
Nodes (16): ISoundPlayer, IsAvailable, IsTlhMode, NullSoundPlayer, IsAvailable, IsTlhMode, SoundPlayerFactory, LinuxSoundPlayer (+8 more)

### Community 12 - "Frotz Memory & Restart"
Cohesion: 0.07
Nodes (30): init_buffer(), free_undo(), get_default_name(), get_header_extension(), init_memory(), init_undo(), mem_diff(), mem_undiff() (+22 more)

### Community 13 - "Terminal Text IO"
Cohesion: 0.07
Nodes (14): IoTrace, Enabled, TerminalIO, BoldIsBright, EraseLineCellPixels, FrameCaptureEnabled, GameOwnsColors, LowerTop (+6 more)

### Community 14 - "Journey Part I"
Cohesion: 0.05
Nodes (44): Bergon, Cave scene (glow on staff, enter pool), Control Room teleporter (dials, pits), Demon (final scene), Elves, Erik Futtrup, Esher, Hurth (+36 more)

### Community 15 - "IZMachineIO Interface"
Cohesion: 0.06
Nodes (15): NullIO, GameOwnsColors, ScreenHeight, ScreenWidth, SupportsColor, IZMachineIO, GameOwnsColors, ScreenHeight (+7 more)

### Community 16 - "Frotz Dialogs & Dark Mode"
Cohesion: 0.06
Nodes (20): AboutDialog::AboutDialog(), AboutGameDialog::AboutGameDialog(), CDCONTROLSTATEF, COMDLG_FILTERSPEC, _COMDLG_FILTERSPEC, pszName, pszSpec, DECLSPEC_UUID (+12 more)

### Community 17 - "Object Tree"
Cohesion: 0.14
Nodes (9): ObjectTree, AttrBytes, ChildOffset, EntrySize, ParentOffset, PropAddrOff, PropDefaults, SiblingOffset (+1 more)

### Community 18 - "Z-Stack & Call Frames"
Cohesion: 0.12
Nodes (12): CallFrame, ArgumentCount, EvalBase, Locals, ReturnPC, StoreVariable, ZStack, CurrentFrame (+4 more)

### Community 19 - "Frotz Process & Math Ops"
Cohesion: 0.07
Nodes (29): z_add(), z_and(), z_art_shift(), z_div(), z_log_shift(), z_mod(), z_mul(), z_not() (+21 more)

### Community 20 - "Frotz Translation DLLs"
Cohesion: 0.05
Nodes (11): DllMain(), IsEnabled(), DllMain(), IsEnabled(), DllMain(), IsEnabled(), DllMain(), IsEnabled() (+3 more)

### Community 21 - "MemoryManager"
Cohesion: 0.09
Nodes (8): Stream3Slot, TraceLog, MemoryManager, Header, PackingFactor, RoutineOffset, Size, StringOffset

### Community 22 - "FrotzWnd.cpp"
Cohesion: 0.07
Nodes (5): unicode_tolower(), FrotzFrameWnd::OnEditPaste(), FrotzWnd::OnNcPaint(), FrotzWnd::UnicodeString::UnicodeString(), UnicodeString

### Community 23 - "Quetzal Save/Restore"
Cohesion: 0.12
Nodes (4): MachineSnapshot, QuetzalService, SavePath, QuetzalServiceTests

### Community 24 - "Solution & Project Files"
Cohesion: 0.10
Nodes (27): Microsoft.Extensions.DependencyInjection (8.0.0), Microsoft.Extensions.Localization (8.0.0), Microsoft.NET.Test.Sdk (17.8.0), Moq (4.20.69), NAudio (2.2.1), SharpScaler.All (1.0.0), Spectre.Console (0.49.1), xunit (2.7.0) (+19 more)

### Community 25 - "PNG Decoding & Pictures"
Cohesion: 0.14
Nodes (7): PngImage, Height, Indices, Palette, Pixels, Width, WindowPictureBuffer

### Community 26 - "Frotz Streams & Files"
Cohesion: 0.14
Nodes (31): record_char(), record_close(), record_code(), record_write_input(), record_write_key(), replay_char(), replay_close(), replay_code() (+23 more)

### Community 27 - "WebSocket Messages"
Cohesion: 0.10
Nodes (15): ClientMessage, CommandMessage, DialogRequestMessage, DialogResponseMessage, ErrorMessage, GameEndedMessage, GameOutputMessage, GfxInitMessage (+7 more)

### Community 28 - "Frotz Options Pages"
Cohesion: 0.07
Nodes (26): OptionsInterpreterPage, m_expand, m_expandCheck, m_ignore, m_ignoreCheck, m_interpreter, m_interpreterCombo, m_reportErrors (+18 more)

### Community 29 - "Game Walkthroughs & Scripts"
Cohesion: 0.09
Nodes (28): Sherlock command script (Sherlock_Commands.txt), Random heartbeat branch (orange pill vs. yellow pill), Bank safe dial via stethoscope (@until click), Sherlock: The Riddle of the Crown Jewels (V5), Tower of London password (@re capture), Shogun Walkthrough (Graeme Cree), Graphics annotations per command (pictures shown), Scene 10 - Osaka street maze (random layout) (+20 more)

### Community 30 - "MockIO & Terminal IO Tests"
Cohesion: 0.06
Nodes (20): MockIO, FontPixelHeight, FontPixelWidth, GameOwnsColors, LastBg, LastCursorCol, LastCursorRow, LastEraseX (+12 more)

### Community 31 - "Frotz About Dialogs"
Cohesion: 0.07
Nodes (18): AboutDialog, m_border, m_dpi, m_info, m_logo, m_ok, AboutGameDialog, m_coverBitmap (+10 more)

### Community 32 - "IntPtr"
Cohesion: 0.13
Nodes (10): AutomationSocket, COORD, INPUT_RECORD, KEY_EVENT_RECORD, CONSOLE_FONT_INFO_EX, COORD, FontPixelHeight, FontPixelWidth (+2 more)

### Community 33 - "Frotz Text Decoding"
Cohesion: 0.14
Nodes (27): new_line(), print_char(), z_read(), alphabet(), completion(), decode_text(), encode_text(), load_string() (+19 more)

### Community 34 - "Frotz Docs & Options"
Cohesion: 0.06
Nodes (29): FASTMEM.C undo/restart/save/restore/verify, Frotz file types (FILE_RESTORE, FILE_SAVE, FILE_PLAYBACK, FILE_RECORD, FILE_SCRIPT, AUX), Frotz core (platform-independent ANSI C), Frotz IO interface (os_ functions), Frotz Technical Guide (Stefan Jokisch), Infocom story bug fixes (Beyond Zork, Lurking Horror, Sherlock, Wishbringer, Zork I German), Input stream architecture (input.c -> stream.c switch: replay/console/script/record), Memory access macros (LOW_BYTE, LOW_WORD, CODE_BYTE, SET_PC...) (+21 more)

### Community 36 - "Frotz Game Patches"
Cohesion: 0.08
Nodes (14): apply_patch(), apply_patches(), f_bool, Patch, checksum, release, replacements, story_id (+6 more)

### Community 37 - "Image Compositor"
Cohesion: 0.22
Nodes (3): ImageCompositor, WindowLayer, ImageCompositorTests

### Community 38 - "Frotz Blorb Library"
Cohesion: 0.15
Nodes (17): bb_count_resources(), bb_create_map(), bb_destroy_map(), bb_err_to_string(), bb_get_palette(), bb_get_release_num(), bb_get_zheader(), bb_id_to_string() (+9 more)

### Community 40 - "Frotz Options Dialog"
Cohesion: 0.11
Nodes (9): OptionsDialog::OnInitDialog(), OptionsDisplayPage::OnInitDialog(), ScrollbackDialog::OnInitDialog(), OptionsDialog, m_dpi, m_font, m_fontHeightPerDpi, m_logFont (+1 more)

### Community 41 - "Frotz Image Loading"
Cohesion: 0.08
Nodes (13): errorJPEGExit(), JPEGErrorInfo, base, errorJump, memJPEGFillInput(), memJPEGInit(), memJPEGSkipInput(), memJPEGTerm() (+5 more)

### Community 42 - "Frotz Object Ops"
Cohesion: 0.23
Nodes (26): init_err(), print_long(), runtime_error(), will_print_error(), first_property(), next_property(), object_address(), object_name() (+18 more)

### Community 43 - "Frotz Graphics (FrotzGfx)"
Cohesion: 0.09
Nodes (18): FrotzGfx, m_adaptive, m_adaptiveMode, m_cache, m_colorChanger, m_fromLinear, m_gamma, m_height (+10 more)

### Community 44 - "Frotz Sound"
Cohesion: 0.10
Nodes (13): DECLSPEC_UUID, FrotzSound::FrotzSound(), FrotzSoundAIFF::FrotzSoundAIFF(), FrotzSoundMOD::FrotzSoundMOD(), FrotzSoundMP3::FrotzSoundMP3(), FrotzSoundOGG::FrotzSoundOGG(), ISpObjectTokenCategory, SPDATAKEYLOCATION (+5 more)

### Community 46 - "Web Graphic IO (Canvas)"
Cohesion: 0.08
Nodes (19): WebGraphicIO, AmigaInterpreter, CellH, CellW, Cols, FontPixelHeight, FontPixelWidth, FontPx (+11 more)

### Community 47 - "OpcodeDispatcher"
Cohesion: 0.10
Nodes (23): Instruction, Class, Form, Opcode, Operands, Types, InstructionForm, Ext (+15 more)

### Community 48 - "Frotz Variables & Tables"
Cohesion: 0.10
Nodes (14): storeb(), storew(), memory_close(), memory_new_line(), memory_open(), memory_word(), z_copy_table(), z_scan_table() (+6 more)

### Community 49 - "SherlockWalkthroughTests"
Cohesion: 0.16
Nodes (4): SherlockWalkthroughTests, StarcrossWalkthroughTests, StarIO, ZorkZeroWalkthroughTests

### Community 50 - "TerminalApp.LoadAndPlayAsync"
Cohesion: 0.13
Nodes (5): ILocalizer, ActiveLocale, NullLocalizer, ActiveLocale, TerminalApp

### Community 52 - "OnDpiChanged"
Cohesion: 0.10
Nodes (8): TextSettings, back, backDefault, backTransparent, font, fore, foreDefault, style

### Community 53 - "DictionaryParser"
Cohesion: 0.23
Nodes (4): DictionaryParser, EncodedWords, ZCharsPerWord, DictionaryParserTests

### Community 54 - "InterpreterConfig"
Cohesion: 0.09
Nodes (21): FontConfig, Family, LineHeight, SizePt, InterpreterConfig, AllowGameColors, ErrorLevel, ExpandAbbreviations (+13 more)

### Community 57 - "OptionsDisplayPage"
Cohesion: 0.09
Nodes (18): OptionsDisplayPage::OnOK(), OptionsDisplayPage, m_backColour, m_fastScroll, m_fastScrollCheck, m_fixedFont, m_fixedFontName, m_fontSize (+10 more)

### Community 58 - "TextToSpeech"
Cohesion: 0.11
Nodes (10): GetAllVoices(), TextToSpeech, Available, NotAvailable, NotTested, SAPI5, engine, m_available (+2 more)

### Community 59 - "Walkthrough Test Harness"
Cohesion: 0.09
Nodes (9): ScriptIO, FontPixelHeight, FontPixelWidth, GameOwnsColors, Pending, Score, ScreenHeight, ScreenWidth (+1 more)

### Community 60 - "ScriptIO"
Cohesion: 0.09
Nodes (11): ScriptIO, FontPixelHeight, FontPixelWidth, GameOwnsColors, LastTime, Pending, Score, ScreenHeight (+3 more)

### Community 61 - "WebSocketHandler.cs"
Cohesion: 0.12
Nodes (7): Skald.Config, Skald.Web, AboutResponse, AppJsonContext, StringsResponse, ClientHtml, WsJsonContext

### Community 62 - "JourneyIO"
Cohesion: 0.09
Nodes (8): JourneyIO, FontPixelHeight, FontPixelWidth, GameOwnsColors, ManualWindow0Scroll, ScreenHeight, ScreenWidth, SupportsColor

### Community 63 - "ZHeader"
Cohesion: 0.10
Nodes (19): ZHeader, AbbrevTableAddr, Checksum, DictionaryAddr, FileLength, Flags1, Flags2, GameWantsSampledSound (+11 more)

### Community 64 - "FrotzSound.h"
Cohesion: 0.10
Nodes (10): CSoundFile, FrotzSoundMOD, m_duration, m_player, FrotzSoundMP3, m_decoderOpen, m_duration, m_impl (+2 more)

### Community 66 - "Skald.Memory"
Cohesion: 0.21
Nodes (7): Skald.Graphics, Skald.Text, Skald.Memory, Skald.Objects, Skald.Persistence, Skald.IO, Skald.CPU

### Community 67 - "ZColor"
Cohesion: 0.12
Nodes (10): ZColor, Black, Blue, Cyan, Default, Green, Magenta, Red (+2 more)

### Community 68 - "print_string"
Cohesion: 0.24
Nodes (18): record_open(), replay_open(), script_open(), handle_hot_key(), hot_key_debugging(), hot_key_help(), hot_key_playback(), hot_key_quit() (+10 more)

### Community 70 - "GameInfo"
Cohesion: 0.11
Nodes (14): CResString, CResStringW, f_bool, GameInfo, author, cover, coverFormatWrong, description (+6 more)

### Community 73 - "ClassicMachine"
Cohesion: 0.12
Nodes (10): ClassicMachine, OnRestorePrompt, OnSavePrompt, Version, ErrorLevel, All, Fatal, None (+2 more)

### Community 74 - "BlorbResourceMap"
Cohesion: 0.18
Nodes (8): BlorbResourceMap, AdaptivePictures, HasPictureResources, HasSoundResources, PictureCount, PictureRelease, ResoHeight, ResoWidth

### Community 75 - "Result"
Cohesion: 0.12
Nodes (5): Skald, Result, Error, IsOk, Value

### Community 76 - "FrotzSound"
Cohesion: 0.15
Nodes (10): os_tick(), FrotzSound, m_data, m_delete, m_eos, m_length, m_repeat, m_sound (+2 more)

### Community 81 - "WebSocketIO"
Cohesion: 0.14
Nodes (6): WebSocketIO, AllowGameColors, GameOwnsColors, ScreenHeight, ScreenWidth, SupportsColor

### Community 82 - "FrotzApp::OnViewOptions"
Cohesion: 0.13
Nodes (3): FrotzApp::OnViewOptions(), FrotzApp::FrotzApp(), os_init_screen()

### Community 83 - "FrotzSoundAIFF"
Cohesion: 0.19
Nodes (5): FrotzSoundAIFF, m_duration, m_renderMax, m_renderMin, m_renderPtr

### Community 84 - "zdis.py"
Cohesion: 0.22
Nodes (10): Bad, decode(), dis(), fmt(), pack_r(), routine_header(), try_run(), unpack_r() (+2 more)

### Community 85 - "TerminalApp.cs"
Cohesion: 0.19
Nodes (4): Skald.Classic, Skald.Terminal, Skald.Graphic, Skald.Large

### Community 86 - "Previously uncharted masses (UM series"
Cohesion: 0.14
Nodes (16): Starcross Mass Detector Map, Mars (planet, phi 012), M.C.S. Starcross (observer ship), Navigation computer instructions (COMPUTER, RANGE IS ... / CONFIRM NEW COURSE), Range/Theta/Phi navigation coordinates, Mystery mass destination (likely the alien Starcross artifact), UM08 (phi 017), UM12 (phi 107) (+8 more)

### Community 87 - "PictureScalerTests"
Cohesion: 0.12
Nodes (11): GraphicsConfig, FrameOverlay, LegacyScale2x, LegacyXBrz, Mode, Scaler, SixelColorLevels, GraphicsMode (+3 more)

### Community 88 - "GraphicMachine"
Cohesion: 0.21
Nodes (8): GraphicMachine, OnRestorePrompt, OnSavePrompt, ShogunPictureMap, TraceLog, Version, GraphicMachineHeaderTests, GraphicMachineRestartTests

### Community 89 - "PictureScaler"
Cohesion: 0.15
Nodes (3): PictureScaler, Families, PictureScalerInfo

### Community 90 - "InterpreterConfig (DATA/config.json"
Cohesion: 0.15
Nodes (15): Arthur.z6 vs WinFrotz alignment (bugs #123-#139), TerminalGraphicIO.BlackWhiteTheme (Arthur), CLAUDE_HISTORY.md (outsourced bug history), J1: Journey frame drawn as Sixel overlay, J2: Journey walkthrough unit tests, Sherlock walkthrough comparison (SherlockWalkthroughTests, wf-run.ps1), WinFrotz reference comparison, FrameOverlay (graphics.frameOverlay, Journey) (+7 more)

### Community 91 - "Type"
Cohesion: 0.13
Nodes (14): Input, in, FrotzWnd::Input::Input(), modify, mousex, mousey, Type, BackWord (+6 more)

### Community 94 - "wf-lib.ps1"
Cohesion: 0.26
Nodes (10): WF(), WFBtn(), WFClick(), WFDlg(), WFId(), WFKey(), WFScriptOn(), LogName() (+2 more)

### Community 95 - "FrotzSoundOGG"
Cohesion: 0.14
Nodes (5): FrotzSoundOGG, m_duration, m_renderPtr, m_stream, m_streamOpen

### Community 97 - "LargeMachine"
Cohesion: 0.25
Nodes (3): LargeMachine, Version, LargeMachineTests

### Community 99 - "WebGraphicIO (V6 canvas, server-side pix"
Cohesion: 0.18
Nodes (11): Frotz source code (reference implementation), PictureScaler (graphics.scaler), Canvas dimensions and font size (1764x1105, 20 px default), ClientHtml canvas renderer (gfxDispatch), Draw-ops protocol (T/F/S/P/D/K), Frotz z_set_colour colour model in SetColourRaw, Metric handshake (gfx-init / gfx-metrics), Web picture pipeline (APal palette, no gamma) (+3 more)

### Community 100 - "ScrollbackDialog"
Cohesion: 0.15
Nodes (10): FrotzApp::OnViewScrollback(), ScrollbackDialog::OnCopy(), ScrollbackDialog, m_closeButton, m_copyButton, m_dpi, m_edit, m_text (+2 more)

### Community 102 - "TerminalApp.ShowSettings"
Cohesion: 0.23
Nodes (3): LocaleDetector, SupportedLocales, LocaleDetectorTests

### Community 103 - "TextStyle"
Cohesion: 0.19
Nodes (6): TextStyle, Bold, Fixed, Italic, Reverse, Roman

### Community 104 - "Zork Zero in Windows Frotz (Reference Sc"
Cohesion: 0.21
Nodes (11): Banner Status Line (Banquet Hall, Moves 0, Flatheadia, Score 0), Banquet Hall Opening Scene (Dimwit, hellhound bones), Bold Room Heading, Compass Rose Exit Indicator (W, E, S), Illuminated Drop Cap 'A' (Zierbuchstabe), Copper Pillar Side Border Frame, Proportional Font Text Window on Grey Background, Banquet Hall Room Icon (+3 more)

### Community 105 - "ResxLocalizer"
Cohesion: 0.18
Nodes (3): Skald.Localization, ResxLocalizer, ActiveLocale

### Community 108 - "GraphicMachine (v6"
Cohesion: 0.20
Nodes (10): Blorb 2.0 parser (BlorbResourceMap), AppDirectoryService (GAME/SAVE/DATA), Blorb 2.0.4 specification, GraphicMachine (v6), Internationalization (shared resx keys terminal+web), ILocalizer / LocaleDetector / NullLocalizer, MachinePluginBase, Web endpoints (/play, /about, /strings, /games, /saves, /ws) (+2 more)

### Community 109 - "ThemeConfig"
Cohesion: 0.18
Nodes (5): ThemeConfig, Default, ThemeFont, Default, ThemeService

### Community 113 - "ClassicMachine (v3-v5"
Cohesion: 0.22
Nodes (8): TerminalIO (word wrap, ANSI styles), Solution structure (Core/Classic/Large/Graphic/Sound/Persistence/Terminal/Web/Tests), ClassicMachine (v3-v5), IZMachineIO, LargeMachine (v8), WebSocketIO (unsealed, virtual hooks), Self-contained single-file publish, Optional smoke test stories (zork1, trinity, curses, jigsaw)

### Community 114 - "TerminalGraphicIO"
Cohesion: 0.22
Nodes (9): Bug #43 transparency in PngDecoder tRNS / Sixel P2 / HalfBlock, ConPTY Win32/VT cursor channel desync, HalfBlock rendering fallback (RenderHalfBlock), ImageCompositor (Over, OverAt, ComposeOverlapping), _maxWin0Row high-water mark (ClampTargetRowPastHighWaterMark), Side-flow text beside inline pictures (GetEffectiveWidth/AfterLineBreak), SixelEncoder, TerminalGraphicIO (+1 more)

### Community 115 - "pw-live.js"
Cohesion: 0.22
Nodes (6): { chromium }, fs, path, { chromium }, path, root

### Community 120 - "GameFileDialog"
Cohesion: 0.22
Nodes (5): GameFileDialog::OnInitDone(), GameFileDialog::OnUseQuetzal(), GameFileDialog, m_quetzal, m_title

### Community 121 - "Shogun.z6 vs WinFrotz alignment"
Cohesion: 0.22
Nodes (9): DictionaryParser (tokeniser), ZsciiEncoder (alphabets, abbreviations), [MORE] prompt via Frotz-style per-window line_count, Shogun.z6 vs WinFrotz alignment, ZsciiEncoder.EncodeForDictionary A1 custom alphabet search, Web graphics debug workflow (SKALD_WEBGFX_DEBUG/TRACE, /gfx-cmd), Web graphics open points (MORE, left margin, glyph baseline, cursor), Playwright driver pw-web.js (+1 more)

### Community 122 - "_SIGDN"
Cohesion: 0.22
Nodes (9): _SIGDN, SIGDN_DESKTOPABSOLUTEEDITING, SIGDN_DESKTOPABSOLUTEPARSING, SIGDN_FILESYSPATH, SIGDN_NORMALDISPLAY, SIGDN_PARENTRELATIVEEDITING, SIGDN_PARENTRELATIVEFORADDRESSBAR, SIGDN_PARENTRELATIVEPARSING (+1 more)

### Community 123 - "FrotzWnd.h"
Cohesion: 0.22
Nodes (3): FrotzWnd, FrotzFrameWnd, FrotzGfx

### Community 124 - "CreateMODFromSONG"
Cohesion: 0.28
Nodes (3): MODBuilder, m_mod, m_samples

### Community 125 - "WebSocketHandlerOptions"
Cohesion: 0.22
Nodes (8): WebSocketHandlerOptions, AllowGameColors, DefaultScreenHeight, DefaultScreenWidth, GameDirectory, Localizer, SaveDirectory, Scaler

### Community 126 - "AppDirectoryService"
Cohesion: 0.28
Nodes (5): AppDirectoryService, DataPath, GamePath, SavePath, ThemePath

### Community 127 - "ZorkZero compass (9 layers pic 17..24, 4"
Cohesion: 0.32
Nodes (6): Blorb Rect placeholder chunk (pic 387), BlorbResourceMap, Bug #68 Rect chunk dimensions (compass centering), ZorkZero compass (9 layers pic 17..24, 481), PngDecoder, ClaudeTools/SixelLayerTest isolated compositing test

### Community 128 - "ExecutionLoop"
Cohesion: 0.32
Nodes (8): Bug #59 push_stack/pop_stack branch and sign errors, ExecutionLoop, Frotz source (DavidGriffith/frotz variable.c), Newline countdown / interrupt (P_INTERRUPT, CallInterrupt), Version-dependent store-byte opcode bugs (pull/catch), txd disassembler (ecliptik/ztools), v6 user stack (push_stack/pull/pop_stack, one-word spare header), WindowManager (v6 8-window model)

### Community 129 - "CLAUDE_HISTORY.md (Skald archive"
Cohesion: 0.25
Nodes (7): Bug table #1-#29 (web, installer, i18n, core), CLAUDE_HISTORY.md (Skald archive), Full file list v1.1.0 (section 18), Git repo cleanup (commit 97ce655, sdk/ untracked), v6 default theme light grey (GetEffectiveThemeColors, #B5B5B5), WinFrotz comparison round 2 (R2-1..R2-7), winfrotz-reference-banquethall.png

### Community 130 - "Skald Z-Machine Interpreter (project spe"
Cohesion: 0.25
Nodes (7): Skald Z-Machine Interpreter (project spec), ISoundPlayer / NullSoundPlayer, Result<T> / Result, SoundPlayerFactory (NAudio/aplay/afplay), Z-Machine spec core requirements (Flags1, read_char timeout, set_cursor), Z-Machine Standard 1.1, Skald README

### Community 132 - "SampleData"
Cohesion: 0.25
Nodes (8): SampleData, bits, channels, data, rate, repeat1, repeat2, samples

### Community 135 - "IGraphicIO (SetColourRaw, AmigaInterpret"
Cohesion: 0.33
Nodes (6): ExecutionLoop (output streams, status line), OpcodeDispatcher (LONG/SHORT/VAR/EXT), Interpreter number 4 (Amiga) like WinFrotz, erase_window -3 = current window (V6), IGraphicIO (SetColourRaw, AmigaInterpreter, TextPixelWidth), Arthur status line fix (stream 3 proportional width, header 0x30)

### Community 136 - "Changelog 1.0.0"
Cohesion: 0.33
Nodes (7): Known limitations v1.0.0 (no v6 rendering, single save slot), Changelog 1.0.0, Phase plan 1a-6, Version management (VERSION file single source of truth), Linux AppImage build, Windows MSI build (WiX 5, build-msi.ps1), Release process (VERSION, CHANGELOG, tag, GitHub Actions)

### Community 137 - "QuetzalService (Quetzal 1.4 save/restore"
Cohesion: 0.29
Nodes (7): ZStack (evaluation stack + call frames), AutomationSocket (port 5199, SCREENDUMP, KEY:), ZorkZero playthrough automation (run-cmds.ps1, autosave), MemoryManager, Quetzal 1.4 specification, QuetzalService (Quetzal 1.4 save/restore), ZHeader

### Community 138 - "WinFrotz reference interpreter (Frotz.ex"
Cohesion: 0.29
Nodes (5): APal adaptive palette (shared 16-colour screen palette), Blorb Reso reference resolution (320x200), FontPixelWidth/Height and real cell size (CSI 16 t), WinFrotz comparison round 1 (0.2b TODO list), WinFrotz reference interpreter (Frotz.exe, source 1.29)

### Community 139 - "Arthur.z6"
Cohesion: 0.29
Nodes (7): Arthur.z6, Arthur window 3 message bar (scroll region above, invert, repaint), Arthur savegames and command sequence, DECSTBM scroll region for window 0, WinFrotz gamma 0.822 / PictureGamma per game, _window1TextHistory + RedrawWindow1Text (OnTextChunkWritten), _window7History + BeforeBlockingRead replay

### Community 141 - "GUI automation pitfalls (SendKeys, wt.ex"
Cohesion: 0.33
Nodes (5): AutomationSocket (SKALD_AUTOMATION_PORT, SCREENDUMP), ClaudeTools Screenshot.exe and fallback-screenshot.ps1, SKALD_IO_TRACE / IoTrace.cs, --story CLI direct-start flag, ZorkZero playthrough automation (run-cmds.ps1, autosave)

### Community 142 - "Window 7 banner and pillars (pic 5, 497,"
Cohesion: 0.33
Nodes (6): Bug #78 multiple picture regions per window, Batched window 1/7 frame rendering (_pendingWin7Wb, FlushPendingWin7), ResizeBilinear for final Sixel stretch (dither banding), Window 7 banner and pillars (pic 5, 497, 498), _windowBuffers per-window picture buffers, ZorkZero.z6 / ZorkZero.blb

### Community 143 - "sg-lib.ps1"
Cohesion: 0.47
Nodes (4): SK(), SKList(), WF(), WFList()

### Community 145 - "Frotz.sln"
Cohesion: 0.33
Nodes (5): FrotzDeutsch, FrotzEspañol, FrotzFrançais, FrotzItaliano, FrotzRussian

### Community 146 - "Toolbar Icon Strip (restart, open, save,"
Cohesion: 0.33
Nodes (6): About Icon (yellow question mark), Open Icon (folder with arrow), Save Icon (green floppy disk), Scroll Icon (window with scrollbar), Dark-Mode Check Mark Glyph, Toolbar Icon Strip (restart, open, save, options check, scrollback, help)

### Community 147 - "zz-lib.ps1"
Cohesion: 0.73
Nodes (5): Cmd(), Dump(), Run(), RunP(), WaitPrompt()

### Community 148 - "Charted asteroids (AX series"
Cohesion: 0.33
Nodes (6): AB40 Ceres (inhabited asteroid, phi 022), Charted asteroids (AX series), AX01 (phi 134), AX32 (phi 105), AX71 (phi 047), AX87 (phi 102)

### Community 151 - "GraphicMachine (148)"
Cohesion: 0.40
Nodes (5): Bug #55 @restart crash in v6 (ZMachineRestartException), ClassicMachine, GraphicMachine, IGraphicIO interface, UNDO for GraphicMachine (#111/#112)

### Community 152 - "Screenshot.exe CLI tool"
Cohesion: 0.40
Nodes (5): --clip=X,Y,W,H cropping (bottom-left origin), Clipboard support (CF_DIB) with silent fallback, Output modes --onlyfile / --onlyclipboard, Screenshot.exe CLI tool, Window capture by PID or title (--pid/--title)

### Community 154 - "option"
Cohesion: 0.40
Nodes (4): option, flag, has_arg, val

### Community 156 - "BlorbTaskState"
Cohesion: 0.40
Nodes (5): BlorbTaskState, BlorbTaskCanShow, BlorbTaskNeverShow, BlorbTaskNotInit, BlorbTaskShown

### Community 159 - "ExitStatus"
Cohesion: 0.50
Nodes (3): ExitStatus, Exited, Restarting

### Community 160 - "Show_iFiction"
Cohesion: 0.50
Nodes (4): Show_iFiction, Show_iF_Always, Show_iF_First_Time, Show_iF_Never

### Community 162 - "Fonts"
Cohesion: 0.50
Nodes (4): Fonts, FixedFont, GraphicsFont, TextFont

### Community 171 - "Input mode line vs char (InputRequestMes"
Cohesion: 0.67
Nodes (3): Input mode line vs char (InputRequestMessage), WebSocket protocol (game-output, input-request, command), Web client char-mode fix (Enter LF, arrows ZSCII 129-132)

### Community 172 - "Required CI test stories (czech, praxix,"
Cohesion: 0.67
Nodes (3): Test suites (czech, praxix, etude, strictz, unicode, curses, ZorkZero), Required CI test stories (czech, praxix, etude, strictz, unicode), zifmia git submodule

## Knowledge Gaps
- **701 isolated node(s):** `GetPictureCount`, `GetPictureData`, `GetPictureDims`, `GetPictureRelease`, `OnRestore` (+696 more)
  These have ≤1 connection - possible missing edges or undocumented components. (Counts symbols only; 1190 node(s) total have ≤1 connection when file, concept and rationale nodes are included.)
- **98 thin communities (<3 nodes) omitted from report** — run `graphify query` to explore isolated nodes.

## Suggested Questions
_Questions this graph is uniquely positioned to answer:_

- **Why does `Result` connect `Z-Machine Execution Loop` to `V6 Window Manager`, `MachinePluginBase`, `ISoundPlayer`, `Terminal Text IO`, `Object Tree`, `Z-Stack & Call Frames`, `MemoryManager`, `MemoryManager.ReadWord`, `Quetzal Save/Restore`, `ExecutionLoop.Op_Restart`, `Task`, `MemoryManager.Load`, `BlorbResourceMap`, `Result`, `RealStoryTests.RunSteps`, `RuntimeErrorPolicy`, `ThemeConfig`, `InlineData`, `AppDirectoryService`?**
  _High betweenness centrality (0.032) - this node is a cross-community bridge._
- **Are the 6 inferred relationships involving `ExecutionLoop` (e.g. with `ClassicMachine.Boot()` and `GraphicMachine.Boot()`) actually correct?**
  _`ExecutionLoop` has 6 INFERRED edges - model-reasoned connections that need verification._
- **What connects `GetPictureCount`, `GetPictureData`, `GetPictureDims` to the rest of the system?**
  _701 weakly-connected nodes found - possible documentation gaps or missing edges._
- **Should `Z-Machine Execution Loop` be split into smaller, more focused modules?**
  _Cohesion score 0.05667152957019414 - nodes in this community are weakly interconnected._
- **Why does `FrotzWnd` connect `Frotz Text Window` to `Frotz Frame Window`, `Fonts`, `Frotz App Commands`, `OnSoundNotify`, `GetDefaultColour`, `Frotz Screen Output`, `Type`, `OnEraseBkgnd`, `Paint`, `FrotzApp::OnViewOptions`, `OnDpiChanged`, `FrotzWnd.cpp`, `Frotz Input & Layout`, `FrotzWnd.h`?**
  _High betweenness centrality (0.029) - this node is a cross-community bridge._
- **Should `Frotz Frame Window` be split into smaller, more focused modules?**
  _Cohesion score 0.03702818920210225 - nodes in this community are weakly interconnected._
- **Why does `TerminalGraphicIO` connect `Terminal Graphic IO` to `IntPtr`, `FrameOverlay`, `IGraphicIO`, `Dictionary`, `TerminalApp.ShowSettings`, `WindowLayout`, `TextStyle (166)`, `Result`, `TerminalApp.LoadAndPlayAsync`, `TerminalApp.cs`, `List`, `TerminalIOTests`, `PNG Decoding & Pictures`, `JourneyIO`?**
  _High betweenness centrality (0.029) - this node is a cross-community bridge._