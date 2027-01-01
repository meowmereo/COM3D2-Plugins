# Fast Mod Scan

*A patch for MaidLoader 1.5.0, not a plugin on its own. Take it out when MaidLoader lists a large `Mod` folder fast by itself.*

Shortens game startup when the `Mod` folder is large.

The Mono version in Unity 5.6 lists folders slowly, and MaidLoader 1.5.0 lists the whole `Mod` folder twice at every start: once to look for `.ks`/`.ogg`, once to build its mod list. This plugin answers those requests with the scanner that [EditAccelerator](../EditAccelerator/README.md) also uses, which reads folders with up to four threads. Other plugins that list all of `Mod` benefit too.

Measured with 260,373 files on one PC, outside the game: **17.8 s → about 2.5 s** per scan, with the same paths in the same order.

- Works for the `Mod` folder and its subfolders only. Other folders and file patterns such as `*.menu` use the original method.
- If something is unusual, for example a linked folder inside `Mod`, the original scan is used.
- Nothing is saved between scans, so new and deleted mods are always seen.
- No effect on scans made by the game's own native code.

## Use

Copy `COM3D2.FastModScan.dll` to `BepInEx\plugins`. `BepInEx\LogOutput.log` shows a `Fast Mod Scan` line with the time of each scan. To turn it off, set `Enabled = false` in `BepInEx\config\com3d2.fastmodscan.cfg`.
