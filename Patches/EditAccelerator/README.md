# Edit Accelerator

*A patch for ShortMenuLoader by krypto5863, not a plugin on its own. Take it out when you change to a ShortMenuLoader it does not know; until then it switches itself off.*

Makes Maid Edit handle large mod folders faster in COM3D2 JP 2.x x64. [Tiếng Việt, more detail](README.vi.md).

- Scans the `Mod` folder with up to four threads and replaces the slow mod queue of ShortMenuLoader.
- Removes repeated searches while the item list is built: game items, colour sets and icon files.
- Creates item icons for large tabs a few per frame, visible rows first, instead of all at once.
- Does not change mods, presets or saves. It does not raise FPS or shorten the game's own startup.

**Requires exactly ShortMenuLoader 1.5.9**, the build in CMI 2.6.5. With any other build the plugin turns its hooks off.

In COM3D2.5 it works with ShortMenuLoader 1.7 and only speeds up the search for ready-made colours; build it with `-GameRoot` pointing at that game.

## Settings

`BepInEx\config\local.com3d2.editaccelerator.cfg`. Restart the game after changes.

| Setting | Default | Meaning |
|---|---|---|
| `Enabled` | `true` | Turns the whole plugin on or off |
| `FastMenus` | `true` | Faster folder scan and mod queue |
| `PreloadIcons` | `0` | `0` loads icons when needed, a positive number preloads that many, `-1` keeps the original queue |
| `[Tabs] StreamIcons` | `true` | Creates icons over several frames |
| `[Tabs] BudgetMs`, `IconsPerFrame` | `4`, `12` | Limits per frame. Higher fills tabs faster but can stutter |

Timings are written to `BepInEx\EditAccelerator.csv` and `BepInEx\EditTabs.csv`.

## Compare with the original loader

```powershell
.\build.ps1 EditAccelerator -Test
python tools\mono.py EditAccelerator stock compare
```

The second command runs the original ShortMenuLoader code on the same mods and checks that both give the same items. Do not add or remove mods between the two commands.
