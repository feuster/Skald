```
   SSSSSSSSSSSSSSS kkkkkkkk                           lllllll             d::::::d
 SS:::::::::::::::Sk::::::k                           l:::::l             d::::::d
S:::::SSSSSS::::::Sk::::::k                           l:::::l             d::::::d
S:::::S     SSSSSSSk::::::k                           l:::::l             d:::::d 
S:::::S             k:::::k    kkkkkkkaaaaaaaaaaaaa    l::::l     ddddddddd:::::d 
S:::::S             k:::::k   k:::::k a::::::::::::a   l::::l   dd::::::::::::::d 
 S::::SSSS          k:::::k  k:::::k  aaaaaaaaa:::::a  l::::l  d::::::::::::::::d 
  SS::::::SSSSS     k:::::k k:::::k            a::::a  l::::l d:::::::ddddd:::::d 
    SSS::::::::SS   k::::::k:::::k      aaaaaaa:::::a  l::::l d::::::d    d:::::d 
       SSSSSS::::S  k:::::::::::k     aa::::::::::::a  l::::l d:::::d     d:::::d 
            S:::::S k:::::::::::k    a::::aaaa::::::a  l::::l d:::::d     d:::::d 
            S:::::S k::::::k:::::k  a::::a    a:::::a  l::::l d:::::d     d:::::d 
SSSSSSS     S:::::Sk::::::k k:::::k a::::a    a:::::a l::::::ld::::::ddddd::::::dd
S::::::SSSSSS:::::Sk::::::k  k:::::ka:::::aaaa::::::a l::::::l d:::::::::::::::::d
S:::::::::::::::SS k::::::k   k:::::ka::::::::::aa:::al::::::l  d:::::::::ddd::::d
 SSSSSSSSSSSSSSS   kkkkkkkk    kkkkkkkaaaaaaaaaa  aaaallllllll   ddddddddd   ddddd
```
# Skald
Skald Z-Machine Interpreter for Z-Machine Standard 1.1

## About
In the Viking Age, a skald was a court poet and storyteller who kept sagas, heroic deeds, and history alive through oral
tradition - long before any of it was written down. Like its namesake, Skald reads stories crafted by others and brings
them to life on screen. The name also pays quiet tribute to Infocom's interactive text adventures, works of craft that
deserve to be heard again.

## Usage

```
Skald [options]

  --story <file>      Terminal mode: start a story directly, skipping the menu
                      (file name inside the GAME folder, or a path)
  --web               Run the web interface instead of the terminal UI
  --port <number>     Web server port (default 5000; a free port is used if it is busy)
  --lang <code>       UI language: en, de (default: system language)
  --theme <name>      default, dark, infocom, amber, green, paper, solarized
  --graphics <mode>   Terminal picture rendering: auto, sixel, halfBlock
  --scaler <name>     Pixel-art picture scaler (terminal and web):
                      off, scale2x, mmpx, scalefx, depixel, hqx, xbrz
  --no-restart        Do not relaunch in Windows Terminal when Sixel is unavailable
  -h, --help, -?      Show the help
```

Command-line options override `config.json` for the current run only.

## Third-party licenses

Picture scaling uses the [SharpScaler](https://github.com/feuster/SharpScaler) library. Its xBRZ part (a port of Zenju's xBRZ) is licensed under the GPLv3, so Skald binaries that include it are distributed under GPLv3-compatible terms. Details: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).