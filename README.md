# COM3D2 plugins

Small BepInEx 5 plugins for **COM3D2 JP 2.x x64** (Unity 5.6). Developed on game 2.49.5 with CMI 2.6.5. Not made for COM3D2.5 / 3.x.

| Plugin | What it does |
|---|---|
| [DcmPlay](DcmPlay/README.md) | Song window for DanceCameraMotion that finds songs by itself and plays MMD `.vmd` dances fitted to each maid |
| [EditAccelerator](EditAccelerator/README.md) | Speeds up the mod list and large item tabs in Maid Edit. Needs ShortMenuLoader 1.5.9 |
| [FastModScan](FastModScan/README.md) | Shortens startup with a large `Mod` folder, mainly the two full scans by MaidLoader |
| [XmlConfigFix](XmlConfigFix/README.md) | Stops ModItemExplorer losing its settings on a non-Japanese Windows |

## Install

There are no ready downloads yet: build a plugin as described below. Close the game first; the DLL belongs in `BepInEx\plugins` of the game folder. To uninstall, delete it.

## Build

You need Windows, PowerShell 7 and your own installed game with BepInEx. Tests also need 64-bit Python 3.8+. The compiler is the one that ships with Windows (.NET Framework 4).

```powershell
Set-Content game.path 'C:\path\to\COM3D2'   # once; this file is not committed
.\build.ps1 XmlConfigFix -Test
.\build.ps1 XmlConfigFix -Install
.\build.ps1 XmlConfigFix -Pack              # release zip in dist\
```

Tests run in a separate process on the game's own Mono. They do not start the game and do not write to its folder.

Game DLLs are needed to compile and must never be committed, so there is no cloud build.

## Add a plugin

```text
<Name>/
  plugin.psd1     DLL name, source files, references, optional required file hashes
  Plugin.cs
  README.md
  test/Check.cs   Main(string[] args): args[0] is the game folder; return 0 on success
```

The compiler only supports C# 5: no `$"..."`, `?.` or `nameof`.

## Licence

[MIT](LICENSE) for the code. COM3D2, CM3D2 and the plugins named here belong to their makers.
