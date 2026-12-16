# Game-specific notes

Hints for individual games when played in Skald (terminal and web).

## All games: terminal settings change the look

Skald draws text, colours, status lines, frames and pictures (Sixel) inside your terminal, so the
terminal's own settings affect how Skald looks:

- **Transparency / acrylic / background image** (Windows Terminal: Settings > profile > Appearance)
  lets the desktop or the image shine through the game's background, around pictures and in the
  margins. For the intended look set the opacity to 100 % and turn acrylic off.
- **Colour scheme, font, font size and line height** change colours, the size of pictures and how
  much text fits on a line. Use a monospace font; retro or CRT effects distort pictures.
- **Window size:** Skald reads it when a game starts. Resize the window before starting a game;
  resizing during play shifts the layout.

## TADS 3 games

- **Music and graphics questions:** According to Cain asks at the start whether you want music and graphics
  (one key each); MUTE/UNMUTE and GRAPHICS ON/OFF change it later.
- **Starting:** Return to Ditch Day waits at its first prompt for Enter (or ABOUT / RESTORE).
- **Restart:** the web restart button types the game's RESTART command; the game asks for confirmation.
- **Music:** fades and crossfades are heard in the browser and in the terminal on Windows; on Linux and macOS
  the terminal plays sounds without fades. MIDI music plays in the terminal through a small built-in synthesizer, not in the browser.
- **Saved games** are Skald's own format (`SAVE/<game>_<slot>.t3sav`) and cannot be loaded in other
  TADS interpreters.

## Level 9 games

- **Knight Orc and later (PC editions):** start the game from `gamedat1.dat`; keep `gamedat2.dat`, `gamedat3.dat`
  and the picture files (`1.pic`, `2.pic`, ...) in the same folder. The game list shows the folder name.
- **Pictures** appear in the text before the prompt; a picture the game draws again unchanged is not shown twice.
  The whole title picture is shown, including the lettering that the Windows Level9 interpreter cuts off.
- **Disk and tape images** (`.adf`, `.dsk`, `.d64`, `.cas`) are not read directly: copy the game files out first.

## Beyond Zork (Infocom, V5)

- **Keys in menus and the character setup:** the game names its keys with arrow symbols
  (↑ ↓ to select an entry, ← → to change an attribute). Use the **cursor keys**; Enter confirms.
  Older Skald versions showed these symbols as `\ ] ! "` (the characters behind the arrows in
  Infocom's graphics font). Typing those characters does not work as a replacement, except `\`.
- **Web:** menu entries in the upper window can also be clicked. The first click moves the
  highlight to the entry, a click on the highlighted entry chooses it.
