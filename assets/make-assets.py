# Erzeugt die eingebetteten Programm-Assets aus den Vorlagen in diesem Ordner.
# Aufruf (Pillow noetig):  py -3.13 assets\make-assets.py
from pathlib import Path
from PIL import Image

here = Path(__file__).parent
pict = Image.open(here / "Pictogram_64x64.png").convert("RGBA")
icon = Image.open(here / "Icon_512x512.png").convert("RGBA")

def sized(img, s):
    return img.resize((s, s), Image.LANCZOS)

# .ico: kleine Stufen aus dem schlichten Piktogramm (das Wappen wird unter 48 px unleserlich), grosse aus dem Wappen
small, large = [16, 24, 32], [48, 64, 128, 256]
frames = [sized(pict, s) for s in small] + [sized(icon, s) for s in large]
(here / "icons").mkdir(exist_ok=True)
frames[-1].save(here / "icons" / "icon.ico", format="ICO",
                sizes=[(s, s) for s in small + large], append_images=frames[:-1])

frames[-1].save(here / "icons" / "skald-256.png", optimize=True)   # Linux AppImage (installer/build-appimage.sh)

banner = Image.open(here / "Banner_512x512.png").convert("RGBA")
banner.resize((768, 256), Image.LANCZOS).save(here / "banner.png", optimize=True)
pict.save(here / "favicon.png", optimize=True)

ico = Image.open(here / "icons" / "icon.ico")
assert sorted(ico.info["sizes"]) == sorted((s, s) for s in small + large), ico.info["sizes"]
print("ok", ico.info["sizes"])
