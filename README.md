# ap-conbunn

![release](https://img.shields.io/github/v/release/atlasnail/ap-conbunn?label=release&color=c98a4b)
![archipelago](https://img.shields.io/badge/archipelago-0.6.7-4b6b57)
![game](https://img.shields.io/badge/game-Conbunn%20Cardboard-c98a4b)

a homemade archipelago world and BepInEx client for **Conbunn Cardboard** on windows. it registers as its own game, `Conbunn Cardboard (Snail Version)`, so the generator can tell it apart from the original `Conbunn Cardboard`. both worlds can sit in the same multiworld and mind their own business.

this is a fan project and still a bit scrappy. make a save backup, test on a throwaway run, and don't be surprised if something acts up. the item logic is the same as before; most of this is a rename and a fresh coat of cardboard.

## download

the current build is in [releases](https://github.com/atlasnail/ap-conbunn/releases/latest). grab:

- `ConbunnArchipelago-Snail-client.zip` — the client. goes in the game folder. **does not include BepInEx.**
- `conbunn_cardboard_snail.apworld` — the world. install it with the Archipelago launcher.
- `test.yaml` — sample player file. lives in `world/test.yaml` in the repo.

## what you need

- the windows steam version of Conbunn Cardboard
- [BepInEx 5.4.23.5, windows x64](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5) — the `BepInEx_win_x64_5.4.23.5.zip` one
- Archipelago **0.6.7** (what i tested with; the world asks for 0.6.5 minimum, but older versions haven't been checked)
- python 3 and the .NET sdk, only if you want to build it yourself

## install

1. close the game. back up your saves and any multiworld you actually care about.
2. install BepInEx 5 x64 into the folder with `ConbunnCardboard.exe`, following BepInEx's own instructions. if a loader or `winhttp.dll` is already there, don't stomp on it blindly.
3. **pick one client.** this one replaces the old BepInEx client (and doesn't use MelonLoader). turn off or remove the original Conbunnipelago mod before playing. the generator can hold both worlds fine; the game itself should only have one of these clients loaded.
4. extract `ConbunnArchipelago-Snail-client.zip` into the game folder. you should end up with `BepInEx/plugins/ConbunnArchipelago/ConbunnArchipelago.dll` and a `Data` folder beside it.
5. in the Archipelago launcher, hit **Install APWorld** and pick `conbunn_cardboard_snail.apworld`. restart the launcher afterwards if it asks. keep the original `conbunn_cardboard.apworld` installed too if you want to play both.
6. copy `world/test.yaml` into the launcher's player-files folder (usually `Players`), change `name:` to something that's yours, and generate a **new** multiworld. this isn't a renamed old seed.
7. start the game. on the title screen, press **F8**, type the server address + slot + password, and hit **Connect**.

if you built from source instead, `py -3 install.py --game-dir "C:/path/to/Conbunn Cardboard"` handles step 4 for you and backs up any old plugin folder first.

### switching clients

close the game before swapping clients. don't try to run this and the original BepInEx client together — they patch the same game and will get on each other's nerves. to go back, put the old client back; the snail apworld can stay installed.

## how it plays

- **F8** opens/closes the panel. it also releases your cursor, so close it before walking.
- checks only pop up once the server confirms them. no more "check queued" noise.
- notification cards show the item you got, the check it came from (in solo), and a timestamp. items sent by other players say "received". they fade in and out on their own.
- in a solo seed, the check and its item share one card. in a multiplayer seed they stay separate, so it doesn't claim someone else's item as yours.
- try to walk through a transition you haven't unlocked and you'll get a brick wall and a very polite **nuh uh!**, plus a reminder of what you're missing. the wall is just a visual; you can keep walking around.
- the connection screen is plain, high-contrast, and uses a readable font. the notification cards and wall keep the cardboard look.

the goal is to collect the required number of CDs, get to the Cardbun Festival, and talk to the DJ. `test.yaml` uses the normal 25-CD goal; lower `cds_required_to_goal` for a shorter run.

saves are kept per seed/team/slot in a file named `ConbunnArchipelagoSnail_...es3`, and unsent checks live under `BepInEx/config/ConbunnArchipelagoSnail`. disconnecting leaves the AP save active; plug back into the same slot, or restart for vanilla. if save setup goes sideways, restart the game instead of carrying on. **none of this has been proven to keep your vanilla save 100% untouched in every situation**, so keep that backup.

## options

| option | what it does |
| --- | --- |
| `cds_required_to_goal` | how many CDs before the DJ lets you finish (5–40, default 25) |
| `cds_in_pool` | how many CDs get shuffled around (5–40, default 40, can't be under the goal) |
| `start_with_dash` | start with Dash; the pool's copy becomes a filler coin |
| `start_with_bounce_pads` | same deal for Bounce Pads |
| `start_with_cable_car` | same deal for the Cable Car |

the usual Archipelago options (`start_inventory`, `local_items`, accessibility, etc.) still work.

## repo layout

```
ap-conbunn/
├─ client/                          BepInEx client source
│  ├─ ConbunnArchipelago.csproj
│  ├─ ArchipelagoClient.cs          protocol, inventory, pending checks
│  ├─ ConnectionUI.cs               cardboard panel + notification cards + wall
│  ├─ GameHooks.cs                  game-side patches and save redirection
│  ├─ Plugin.cs                     wiring
│  └─ Data/                         item/location/transition tables
├─ world/
│  ├─ conbunn_cardboard_snail/      APWorld source
│  ├─ conbunn_cardboard_snail.apworld
│  ├─ test.yaml
│  └─ test_world.py
├─ ConbunnArchipelago-Snail-client.zip
├─ install.py                       copies a built client into a game folder
├─ package.py                       builds + verifies + packages both artifacts
├─ CHANGELOG.md
└─ README.md
```

## building it yourself

you need the game, BepInEx, python 3 and the .NET sdk. from this folder:

```sh
py -3 package.py --game-dir "C:/path/to/Conbunn Cardboard"
```

that builds the client, checks its mapping data against the world, and writes both the `.apworld` and the client zip. if BepInEx lives somewhere else, add `--bepinex-core-dir "C:/path/to/BepInEx/core"`. on systems without `py`, use `python3`.

the build references your installed game and BepInEx assemblies. don't commit those, and don't ship them. `package.py` doesn't bundle BepInEx either; people install that themselves.

## tests

with the snail apworld installed in an Archipelago 0.6.7 source checkout (dependencies installed), from the Archipelago folder:

```sh
python -m unittest discover -s "C:/path/to/ap-conbunn/world" -p test_world.py -v
```

the coexistence test skips itself if the original apworld isn't installed. the original v0.1.3 world was tested under python 3.12; it didn't want to import under 3.11 in earlier tests.

## if it breaks

- **game doesn't load / plugin missing:** check `BepInEx/LogOutput.txt`, and make sure BepInEx 5 x64 is actually installed.
- **can't connect:** make sure the slot uses game `Conbunn Cardboard (Snail Version)`, not plain `Conbunn Cardboard`. old seeds from before the rename won't work.
- **two clients fighting:** remove the old MelonLoader or BepInEx Conbunn client, keep one.
- **weird save:** restart the game. if it keeps happening, restore your backup and open an issue with the log.

## changelog

see [CHANGELOG.md](CHANGELOG.md).

## credits and the fine print

the world tables and item/location mappings are derived from [Conbunnipelago v0.1.3](https://github.com/SWCreeperKing/Conbunnipelago/releases/tag/v0.1.3). that repo doesn't state a source license, so **don't publish this as a licensed project or redistribute the derived data until you've asked the author or had someone look at it**. no license is claimed here. BepInEx is its own thing with its own license.

archipelago 0.6.7 generated a two-player seed with the original and snail entries side by side, and a local server test sent items/checks both ways. the client compiles against the real game and has been played locally. the renamed client and the new cardboard UI haven't had a full start-to-finish playthrough, and native UI interaction, save isolation and remote servers are still "probably fine, haven't proven it" territory. the client also doesn't do compressed websockets; Archipelago warns about that and may stop accepting it someday.
