# XML Config Fix

*A patch for ModItemExplorer 2.6.0, not a plugin on its own. Take it out when ModItemExplorer writes its settings as UTF-8.*

Stops [ModItemExplorer](https://github.com/kidonaru/COM3D2.ModItemExplorer.Plugin) losing its settings every time the game starts on a Windows that does not use the Japanese system locale.

**Symptom:** `BepInEx\LogOutput.log` contains `'???' is not a valid value for ContentMode`, and item history or favourites with Japanese or Chinese folder names stop working.

**Cause:** the Mono version in Unity 5.6 writes these XML files with the Windows system encoding. Characters it cannot represent become `?`, so the next start cannot read them.

**Fix:** the same files are written as UTF-8. Only the plugins listed in the config are affected. Nothing on disk is patched.

## Use

Copy `COM3D2.XmlConfigFix.dll` to `BepInEx\plugins`.

Files that are already damaged are not repaired. ModItemExplorer resets its settings one last time, then keeps them. History entries that already contain `?` stay broken.

`BepInEx\config\com3d2.xmlconfigfix.cfg` → `Assemblies` lists the plugin DLL names without `.dll`, separated by commas. Another plugin can be added if it saves settings with `XmlSerializer` and shows the same `???` problem.

## Tested

Save and load of settings and history from ModItemExplorer 2.6.0.0, on the Mono of game 2.49.5, outside the game.
