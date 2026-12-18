Gargoyle (Windows build) as a reference interpreter for comparisons with Skald (Glulx, Z-Machine, TADS, ...).
Not part of Skald and not installed with it. Gargoyle is free software (GPL/BSD/MIT and others, see the license
files in this folder); source code: https://github.com/garglk/garglk
Start: gargoyle.exe <story file>. Input from scripts: WScript.Shell AppActivate + SendKeys with about 80 ms between
characters (faster input loses characters); the window title is the game title plus the author.
