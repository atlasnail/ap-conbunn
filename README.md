# ap-conbunn

![release](https://img.shields.io/github/v/release/atlasnail/ap-conbunn?label=release&color=c98a4b)
![archipelago](https://img.shields.io/badge/archipelago-0.6.7-4b6b57)
![game](https://img.shields.io/badge/game-Conbunn%20Cardboard-c98a4b)

a homemade Archipelago world and BepInEx client for **Conbunn Cardboard** on Windows. it registers as `Conbunn Cardboard (Snail Version)`, so it can share a multiworld with the original `Conbunn Cardboard` world.

**v0.5.1 fixes secure hosted connections and adds saved F6 fast travel and bidirectional gates.** the client can connect to existing v0.5.0 seeds. generate a new seed with the v0.5.1 APWorld to use the corrected bidirectional gate logic; existing seeds keep their original gate rules. physical pickup and item IDs are unchanged.

## download

get the files from [releases](https://github.com/atlasnail/ap-conbunn/releases/latest):

- `ConbunnArchipelago-Snail-setup.zip`: the two-stage Windows installer, including BepInEx 5.4.23.5 x64, the client, APWorld, sample YAML, licenses, and UnityDoorstop source.
- `ConbunnArchipelago-Snail-client.zip`: just the client, for an existing BepInEx installation.
- `conbunn_cardboard_snail.apworld`: install through the Archipelago launcher.
- `test.yaml`: documented player options. also available as [world/test.yaml](world/test.yaml).
- `Conbunn-Cardboard-Snail-v0.5.1.mediawiki`: paste-ready source for the Archipelago community wiki article.

you need the Windows Steam game and Archipelago. generation and local-server testing use **Archipelago 0.6.7**; the world declares 0.6.5 minimum. building from source also needs Python 3 and the .NET SDK.

## upgrading from v0.4.4 or earlier

close the game, keep a copy of your old client if you still play a pre-v0.5.0 seed, and install the v0.5.1 client and APWorld together. update your player YAML and generate a new multiworld. a seed generated before v0.5.0 cannot enable the new checks or items.

an existing, initialized BepInEx installation does not need another first-run setup. the setup installer backs up the previous mod folder; the client-only ZIP can also update an existing installation. your server and slot settings remain in the local BepInEx config. the normal YAML defaults still use a 25-CD goal, 40 CDs in the pool, CD/costume checks on, and traps/visit checks/random starts off.

## install with the setup package

1. close the game and back up your saves. extract `ConbunnArchipelago-Snail-setup.zip` into a separate folder.
2. run `Install.cmd` and enter the game folder from Steam → Manage → Browse local files. you can also run `Install.cmd "C:\path\to\Conbunn Cardboard"`.
3. on a fresh install, the installer adds **BepInEx only** and stops. **launch the game once through Steam, then close it. BepInEx must generate its folders before any mods go in `BepInEx/plugins`.**
4. run `Install.cmd` again. it now installs the client, backing up an existing `ConbunnArchipelago` plugin folder. an already initialized BepInEx installation can go straight to this step.
5. disable the old Conbunnipelago client if you have it. use one game client at a time; the two APWorlds can remain installed together.
6. in the Archipelago launcher, choose **Install APWorld**, select the included `conbunn_cardboard_snail.apworld`, and restart the launcher if prompted.
7. copy `test.yaml` into Archipelago's `Players` folder, change `name:`, choose your options, and generate a **new** multiworld.
8. start the game. on the title screen, press **F8**, enter the server, slot, and password, then connect.

the installer preserves an existing loader. if it finds an unfamiliar `winhttp.dll` without BepInEx, it stops so you can resolve that loader first. it does not install over a running game.

## manual install

1. close the game and back up your saves.
2. extract the official [BepInEx 5.4.23.5 Windows x64 release](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5) into the folder containing `ConbunnCardboard.exe`.
3. **start the game once through Steam, then close it.** this creates BepInEx's `plugins` and `config` folders. do this **before** putting the mod in the plugins folder.
4. disable any other Conbunnipelago client. extract `ConbunnArchipelago-Snail-client.zip` into the game folder. check for `BepInEx/plugins/ConbunnArchipelago/ConbunnArchipelago.dll` and its adjacent `Data` folder.
5. install the APWorld, customize the YAML, and generate a new seed as above.

for source builds, `py -3 install.py --game-dir "C:/path/to/Conbunn Cardboard"` installs the built client and backs up the previous plugin. it also checks that BepInEx's first-run folders exist.

## playing

- **F6**: fast travel to loading zones you have already reached. stops are saved with the AP session. you can return after a one-way drop without needing to climb back with Bounce Pads. unvisited zones stay unavailable; travel does not grant gate items or collect pickups. the starting region and current area are recorded, and confirmed visit checks can restore known stops from v0.5.0 saves. travel waits until you are out of menus, dialogue, cutscenes, and transitions.
- **F8**: connection panel. remembers your last server, slot, and password locally. the password is stored in plain text in the BepInEx config.
- **F7**: switch between cardboard toast cards and a compact text feed. the choice is remembered locally. the feed uses green for items, blue for checks, purple for players, and pink for traps. it keeps the latest 80 entries in memory, including items sent to other players.
- **F9**: check browser. search by name or region, and filter Available, Remaining, or Done. it includes server-confirmed checks, locally queued checks, and locked checks. disabled check categories are omitted.

panels release the cursor and block gameplay input. close them to move again. checks queue durably during a connection outage and send after reconnecting to the same seed and slot. the browser and learned travel stops still work from the data already in memory while disconnected.

hosted addresses such as `archipelago.gg:59311` automatically use secure WebSockets. explicit `wss://` addresses are also supported. local servers can use plain `ws://`; a failed plain handshake gets a secure attempt. a failed connection stops after three attempts and keeps the error visible so you can correct the address and retry. valid saves and pending checks are retained.

“Available” uses your current region, saved fast-travel stops, current items, and physically collected coins. uphill return routes still require Bounce Pads unless you have learned a loading-zone stop there. pad-dependent pickups remain locked until you have pads. the browser is an estimate of logical access, not a platforming route guide; it does not reveal rewards or ask the server for hints.

the goal is to collect the required number of CDs, reach the Cardbun Festival, and talk to the DJ. locked transitions still show the brick wall and **nuh uh!** reminder.

## YAML options

all custom options live under `Conbunn Cardboard (Snail Version):`. the sample YAML explains each one.

| option | default | effect |
| --- | --- | --- |
| `cd_checks` | `true` | CDs are checks and the CD items are shuffled. off leaves all 40 CDs in their normal places, collected locally for the goal. |
| `costume_checks` | `true` | costume rewards send checks. off leaves them as local rewards. |
| `visit_checks` | `false` | add 22 checks, one for arriving in each region, including your starting region. Connie's house shares Cutout Forest's visit. |
| `cds_required_to_goal` | `25` | required CDs, 5–40. |
| `cds_in_pool` | `40` | shuffled CDs, 5–40, at least the goal. ignored when CD checks are off. |
| `traps` | `false` | master switch for traps. |
| `trap_percentage` | `1` | 0–2 percent of filler becomes traps, rounded down, capped at **5 total** per player. normally about 2 traps at 1%. |
| `movement_trap` | `true` | enable the movement-direction scramble. only used when `traps` is on. |
| `teleport_trap` | `true` | enable a surprise trip to a reachable, unlocked transition arrival point. |
| `sluggish_trap` | `true` | enable half-speed movement. jumping and Dash remain available. |
| `starting_location` | `vanilla` | home, a chosen main region, or `random_region`; details below. |
| `bounce_pad_placement` | `normal` | normal, start, local, early_local, or early_global. |
| `start_with_dash` | `false` | precollect Dash; replace the pool copy with filler. |
| `start_with_bounce_pads` | `false` | legacy start toggle; takes priority over `bounce_pad_placement`. |
| `start_with_cable_car` | `false` | precollect Cable Car; replace the pool copy with filler. |
| `random_starting_costume` | `false` | start wearing a seed-selected non-default costume. does not collect that costume's check. |
| `randomize_costume_on_transition` | `false` | choose a different costume after each transition. cosmetic only; costumes need not have been collected. |

filler is split evenly between **Cardboard Coin, Fans, Junk Vinyl, and Broken Headphones**. “Fans” means music fans; these are themed filler items and do not grant extra game currency or progression.

with both pickup categories on and visits off, there are the usual **296 checks**. disabling CDs removes 40, disabling costumes removes 5, and visits add 22, up to **318**. coins and the Museum Book remain checks. physical coins also drive the local coin-count requirements.

### traps

movement traps swap and flip the game's two movement axes, so the same scramble affects keyboard and controller. movement and sluggish traps last **10 gameplay seconds** with a visible countdown. timers pause in menus, dialogue, the CD collection screen, and AP panels. traps queue instead of stacking, with at least five gameplay seconds between effects.

teleport traps use the game's own arrival, lighting, camera, and music pipeline. they select an unlocked destination reachable under your current items, and avoid respawn and special-case transitions. traps wait until ordinary gameplay is active. consumed traps and queued traps are saved per AP save so reconnecting does not replay them. an interrupted active timed effect ends on restart.

turning every individual type off produces no traps even if the master switch is on. trap items replace filler only; they never replace abilities, entrance unlocks, or CDs.

### starting locations

`starting_location` accepts `vanilla`, `cutout_forest`, `ribbon_village`, `paper_bay`, `clay_canyon`, `polystyrene_peak`, and `random_region`. random chooses one of those five regions, using a normal transition arrival point. `vanilla` keeps Connie's house.

the selected region becomes the generator's root. its entrance unlock, when applicable, is precollected and replaced by filler. in newly generated v0.5.1 seeds, both ends of a gate require the same unlock and associated movement abilities; a free reverse exit can no longer strand you behind a locked entrance. seamless downhill paths and uphill Bounce Pad requirements are represented separately. F6 records reached loading zones so you can return for missed coins without silently granting Bounce Pads or overriding their placement option. an existing save resumes at its checkpoint.

the v0.5.1 client keeps v0.5.0 seeds' original gate rules to avoid changing the logic they were generated with. secure connections, fast travel, the current-area browser, and clearer errors still work on those seeds. generate a new seed for the symmetric gate rules.

### jump pads

Bounce Pads are the jump-pad unlock, as in Conbunnipelago. they stay hidden and inactive until you receive `Bounce Pads`. choose:

- `normal`: ordinary multiworld placement.
- `start`: access from the beginning.
- `local`: the item stays in your own world.
- `early_local`: local placement with Archipelago's early-item request.
- `early_global`: an early-item request anywhere in the multiworld.

“early” follows Archipelago's early-item placement rules, so it is not a promised number of minutes. local modes conflict with placing Bounce Pads in `non_local_items`. `start_with_bounce_pads: true` overrides the placement choice. avoid requesting the same starting ability again in `start_inventory_from_pool`.

standard Archipelago options such as `start_inventory`, `local_items`, accessibility, and hints still work. this world forces minimal accessibility back to full.

## saves

AP saves are named `ConbunnArchipelagoSnail_...es3` and separated by seed/team/slot. pending checks live under `BepInEx/config/ConbunnArchipelagoSnail`. disconnecting leaves the AP save attached: reconnect to the same slot, or restart for vanilla. if save setup fails, restart before trying again.

keep a save backup. local automated tests use redirected disposable saves; they do not prove that every production-game save interaction is isolated.

## repo and building

- `client/`: C# BepInEx plugin. `ArchipelagoClient.cs` handles protocol and inventory; `GameHooks.cs` patches progression and saves; `ContentRuntime.cs` handles new content, traps, and local access rules; `ConnectionUI*.cs` draws the panels, feed, cards, and browser.
- `world/conbunn_cardboard_snail/`: Python APWorld, options, and shared tables.
- `world/test_world.py`, `tests/`: world tests and the disposable Unity runtime harness.
- `package.py`, `install.py`, `installer/`: build, packaging, and installation.
- `third_party/`: notices for the optional BepInEx bundle.

build the ordinary client and APWorld:

```sh
py -3 package.py --game-dir "C:/path/to/Conbunn Cardboard"
```

add `--bepinex-core-dir` if BepInEx lives elsewhere. to also build the setup ZIP, supply the unmodified official BepInEx archive and the matching UnityDoorstop source archive:

```sh
py -3 package.py --game-dir "C:/path/to/Conbunn Cardboard" --bepinex-zip "BepInEx_win_x64_5.4.23.5.zip" --doorstop-source "UnityDoorstop-4.5.0-source.zip"
```

both dependencies are checked against pinned SHA256 values. the setup ZIP includes all notices and the LGPL UnityDoorstop source. game assemblies are build references only and are never packaged.

run world tests with an Archipelago source checkout and its dependencies available in your Python environment:

```sh
python tests/run_world_tests.py --ap-root "C:/path/to/Archipelago"
```

see [tests/README.md](tests/README.md) for runtime-test scope and limitations.

## community wiki

the [atlasnail wiki link](https://archipelago.miraheze.org/wiki/Conbunn_Cardboard_%28atlasnail%29) redirects to [Conbunn Cardboard (Snail Version)](https://archipelago.miraheze.org/wiki/Conbunn_Cardboard_%28Snail_Version%29). editable MediaWiki source for the v0.5.1 article is in [docs/wiki/Conbunn-Cardboard-Snail-v0.5.1.mediawiki](docs/wiki/Conbunn-Cardboard-Snail-v0.5.1.mediawiki), with paste instructions in [docs/wiki/README.md](docs/wiki/README.md). the original redirect can stay in place.

## if it breaks

- plugin missing: check `BepInEx/LogOutput.log` (or `LogOutput.txt` on some installations), the DLL path, and whether you completed BepInEx's first game launch.
- connection refused: the slot must use `Conbunn Cardboard (Snail Version)` with a v0.5.0 or v0.5.1 seed. hosted rooms use `wss://`; a scheme-less `archipelago.gg:PORT` address selects that automatically. a stable error replaces endless reconnect loops.
- two clients fighting: disable the old MelonLoader or BepInEx Conbunnipelago client.
- unexpected save state: restart; if it persists, restore your backup and include the log when reporting it.

## credits and licensing

world tables and item/location mappings are derived from [Conbunnipelago v0.1.3](https://github.com/SWCreeperKing/Conbunnipelago/releases/tag/v0.1.3). that upstream project has no stated source license; no license is claimed here for the derived project.

BepInEx is separately [MIT licensed](https://github.com/BepInEx/BepInEx/blob/v5.4.23.5/LICENSE) and permits redistribution with its notice. its bundled libraries have their own licenses. the setup package includes those notices and UnityDoorstop 4.5.0's LGPL source archive. see [third_party/README.txt](third_party/README.txt).

not a full start-to-finish playthrough. remote servers, physical controller interaction, and production-save isolation still need broader playtesting. the client currently uses uncompressed WebSockets.

see [CHANGELOG.md](CHANGELOG.md) for the release history.
