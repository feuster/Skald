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
- **Disk images** (`.adf`, `.dsk`, `.d64`, `.ssd`) are unpacked by Skald (see "Disk images, archives and Blorb
  files" below); the line-drawn pictures are copied next to the game. Tapes (`.cas`, `.tap`) are not read: copy the
  game files out first.

## Disk images, archives and Blorb files

- **Unpacking:** terminal game selection `[Unpack disk images and archives]`, or the box button at the top right of
  the browser game selection (only from a browser on the computer Skald runs on). Found games land in
  `GAME/_extracted/<image>/` and appear in the game list; the originals stay as they are.
- **Automatically:** turn on "Auto-unpack images" in the terminal settings; new or changed images are then unpacked
  whenever the game list is shown. A spinner shows while it runs (the first run over a big GAME folder can take a few
  seconds).
- **Infocom disks** (C64, Apple II, Atari 8-bit, Amstrad CPC, Atari ST, Mac, Amiga) hold the story directly on the
  disk tracks; Skald finds it there. Two-sided Atari games need both images (`... Side A` and `... Side B`) next to each
  other.
- **Same game twice:** a Z-Machine game is skipped when GAME already holds the same version, release, serial number
  and checksum; another release or serial number is unpacked as its own game.
- **Blorb files** (`.zblorb`) in `GAME` are played directly; inside archives they are split into the story and a `.blb` with its pictures and sounds. Blorb files without a
  story (the `.blb` files of Arthur, Zork Zero, Sherlock, ...) stay as they are. Glulx games (`.gblorb`) are played
  from the file itself.
- **Not possible:** copy-protected or packed releases (some cracked disks) and the original Magnetic Scrolls disks
  (encrypted); to start over, delete `GAME/_extracted`.

## Beyond Zork (Infocom, V5)

- **Keys in menus and the character setup:** the game names its keys with arrow symbols
  (↑ ↓ to select an entry, ← → to change an attribute). Use the **cursor keys**; Enter confirms.
  Older Skald versions showed these symbols as `\ ] ! "` (the characters behind the arrows in
  Infocom's graphics font). Typing those characters does not work as a replacement, except `\`.
- **Web:** menu entries in the upper window can also be clicked. The first click moves the
  highlight to the entry, a click on the highlighted entry chooses it.
