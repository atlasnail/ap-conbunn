# Windows setup package

Download `ConbunnArchipelago-Snail-setup.zip` from the [latest release](https://github.com/atlasnail/ap-conbunn/releases/latest) and extract it into a separate folder. Close Conbunn Cardboard before installing.

1. Run `Install.cmd` and enter the folder containing `ConbunnCardboard.exe` (Steam → Manage → Browse local files).
2. On a first installation, the script installs BepInEx only and stops. Launch the game once through Steam, then close it. BepInEx must generate its `plugins` and `config` folders before any mod goes into `plugins`.
3. Run `Install.cmd` again to install the mod. Existing initialized BepInEx installations can install the mod in one pass. An existing `ConbunnArchipelago` plugin folder is backed up before replacement.
4. Install `conbunn_cardboard_snail.apworld` with the Archipelago launcher, copy and customize `test.yaml`, and generate a new v0.5.1 seed for the bidirectional gate rules. Existing v0.5.0 seeds still work with their original gate logic.
5. Start the game, press F8 on the title screen, enter the server and slot, and connect. Hosted addresses select secure WebSockets automatically. F6 opens learned loading-zone travel, F7 switches toast/feed notifications, and F9 opens the check browser.

You can also pass the game directory directly:

```bat
Install.cmd "C:\path\to\Conbunn Cardboard"
```

Keep one Conbunnipelago client enabled at a time. The setup script preserves an existing BepInEx loader and stops if it finds an unfamiliar `winhttp.dll` without BepInEx. Back up your saves before changing mods.

The package includes the unmodified official BepInEx 5.4.23.5 Windows x64 archive, its third-party notices, and the corresponding UnityDoorstop 4.5.0 source. The client-only ZIP is available separately for existing BepInEx installations. No Conbunn Cardboard game assemblies are distributed.

The included root `README.md` documents every YAML option, save behavior, and troubleshooting. `RELEASE_NOTES.md` is preserved from the previous release for the maintainer to update.
