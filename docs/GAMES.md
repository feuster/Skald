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

## Beyond Zork (Infocom, V5)

- **Keys in menus and the character setup:** the game names its keys with arrow symbols
  (↑ ↓ to select an entry, ← → to change an attribute). Use the **cursor keys**; Enter confirms.
  Older Skald versions showed these symbols as `\ ] ! "` (the characters behind the arrows in
  Infocom's graphics font). Typing those characters does not work as a replacement, except `\`.
- **Web:** menu entries in the upper window can also be clicked. The first click moves the
  highlight to the entry, a click on the highlighted entry chooses it.
