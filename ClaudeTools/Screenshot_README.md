# Screenshot

A lightweight but robust CLI tool to capture screenshots on Windows.

## ✨ Features

- Full desktop capture (multi-monitor aware)
- Window capture by PID or title (partly title allowed)
- DPI-aware rendering
- Restores minimized windows automatically
- Clipboard support (CF_DIB, compatible with Paint/Office)
- Silent fallback if clipboard fails
- Window listing
- Built-in help output
- Flexible output (file only, clipboard only, or both)
- Custom cropping (clipping) of the captured area
- Delayed start for capture preparation
- Customizable image format (PNG, JPG, BMP)

---

## ▶️ Usage

### Show help

Screenshot.exe --help

### Full desktop screenshot

Screenshot.exe

### Custom output path

Screenshot.exe C:\Temp\shot.png

### Capture by PID

Screenshot.exe --pid 1234

### Capture by title

Screenshot.exe --title "Notepad"

### List windows

Screenshot.exe --list-windows

### File only (no clipboard)

Screenshot.exe --onlyfile

### Clipboard only (no file)

Screenshot.exe --onlyclipboard

### Crop the screenshot

Crop the result starting from the bottom-left corner of the image (0,0).
Format: `--clip=X,Y,Width,Height`

Screenshot.exe --clip=100,100,500,300
(Captures a 500x300 area, starting 100px from the left and 100px from the bottom)

### Delayed capture

Wait for a specified number of seconds before taking the screenshot.

Screenshot.exe --delay=5
(Wait 5 seconds, then capture)

### Custom image format

Choose the output format (Default is PNG).

Screenshot.exe --imageformat=JPG
Screenshot.exe --imageformat=BMP

---

## 📋 Arguments

--help                Show help<br />
--pid <id>            Capture window by PID<br />
--title <text>        Capture window by title<br />
--list-windows        List visible windows<br />
--onlyfile            Save to file, skip clipboard<br />
--onlyclipboard       Copy to clipboard, skip file<br />
--clip=X,Y,W,H        Crop image using bottom-left origin<br />
--delay=[seconds]     Wait before capturing<br />
--imageformat=[fmt]   Output format: PNG (default), JPG, BMP<br />
<path>                Output file path<br />

---

## Notes

- GPU apps may produce black images
- First matching window is used for --title
- Screenshot.png is saved in the executable directory by default
- If the clipping area exceeds the image boundaries, it will be automatically clamped to the maximum available area.

---

## AI Remark

- AI LLMs have been used to create this program. By use of this tool you accept every risk and circustance which could come from this AI approach!

---

