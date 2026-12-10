# verification

## v0.5.1 connection and travel regressions

`ProtocolHarness.csproj` tests the transport without Unity. Run
`protocol_fixture.py` with the Archipelago Python dependencies, then build the
harness and run it with `fixture` to check delayed mapping-data ordering and
stable protocol errors. `failure 127.0.0.1:39873` checks that a closed endpoint
stops after three attempts. `travel` checks both ends of all 20 gate pairs and
the directional Bounce Pad routes. These tests never send checks or goal updates.

`NetworkRegressionHarness.csproj` is a separate test-only BepInEx plugin for the
same disposable game described below. Disable the original `SnailContentTests.dll`
before installing it. Generate a loopback player named `RegressionTest`, starting
at Polystyrene Peak with normal shuffled Bounce Pads, no visit checks/traps, and
a five-CD goal/pool. Host it on 127.0.0.1:39971. The harness checks actual blocked
forward/reverse triggers, learning/persisting loading zones, refusing an unvisited
travel destination, returning to a later area without pads, and browser access.
It invokes game handlers directly; it does not claim a physical walk through each gate.

A read-only live probe is opt-in: set `SNAIL_NETWORK_LIVE=1` and explicitly supply
`SNAIL_LIVE_SERVER` and `SNAIL_LIVE_SLOT`. `SNAIL_NETWORK_ONLY=1` stops after that
handshake. It creates a separate protocol client, validates mapping data, and never
attaches GameHooks or submits progression. No live-server address is committed.

`HiddenDesktop.dll --network` selects the network harness result file for native
rendering of the F6 travel menu and current-area browser. Fresh copies of the real
DLL must have their persistent paths redirected again after every rebuild.

The world and client share identical JSON tables. Changes to check selection, IDs,
starting roots, trap pool sizes, local CDs, and Bounce Pad modes are covered by
`world/test_world.py`. `test_assets.py` checks the built archives and exact DLL/data
contents. `test_installer.ps1` exercises loader-only first installation, the required
first-run pause, later client installation, upgrade backup, and license/source copies.

Run these from the repository root after building the release packages:

```powershell
python tests/run_world_tests.py --ap-root C:/path/to/Archipelago
python -m unittest discover -s tests -p test_assets.py -v
powershell -NoProfile -File tests/test_installer.ps1
```

World tests need an Archipelago source checkout and matching Python dependencies.
The runner loads the repository world in memory without replacing your installed
APWorld. The coexistence test skips if the original world is absent. Full-fill
tests cover every starting-location choice with shuffled and local CDs, plus a
two-player seed with local and global early Bounce Pad requests.

## disposable Unity runtime test

`RuntimeHarness.cs` is a test-only BepInEx plugin. **Do not put it into the real
game.** It refuses to run unless the game data is in the disposable root. The
test's AP save must also resolve beneath that root. The harness uses game method
calls, a real loopback AP server, and deterministic input at Rewired's method
boundary. It does not send desktop input or connect to a user's multiworld.

Prepare a separate copy from your Steam installation (Python needs UnityPy):

```powershell
python tests/prepare_game.py --steam-game "C:/path/to/Conbunn Cardboard"
dotnet build tests/PrepareGame.csproj -c Release
dotnet tests/bin/PrepareGame/Release/net8.0/PrepareGame.dll .test-work/runtime-test/game .test-work/runtime-test/game/saves
dotnet build tests/RuntimeHarness.csproj -c Release
Copy-Item tests/bin/RuntimeHarness/Release/net472/SnailContentTests.dll .test-work/runtime-test/game/BepInEx/plugins/
```

The harness project currently expects the repository to be directly inside the
game folder, matching this project's development setup. Build the real client
first. `prepare_game.py` independently copies writable assemblies and scenes,
hard-links other game assets, changes the test company/product name, disables
analytics and title videos, and excludes Steam's native DLL. `PrepareGame` disables
Steam API/achievement methods in the copied game and redirects Easy Save and the
copied AP plugin's persistent paths into the test game. It never modifies the real
game assemblies. Do not edit the hard-linked assets.

Generate a disposable player named `ContentTest` with CD/costume checks off,
visit checks on, `starting_location: paper_bay`, both costume options on,
`bounce_pad_placement: early_local`, traps on, and a five-CD goal. Host the result
with AP 0.6.7 at `127.0.0.1:39971`, cheats enabled and server saves disabled.
`ap_run.py` can select an isolated AP source root for generation/server commands.

Launch the copied game with `SNAIL_TEST_GAME` set to its absolute path and
`-batchmode -nographics -logFile <a log inside the test root>`. `content-result.txt`
must begin with `PASS`; a build or game process exit alone is not evidence of a
passing run. Each repeat needs fresh disposable game saves and fresh server state.

The runtime test checks the resolved start and spawn, visit acknowledgment, optional
browser categories, pad gating/reappearance, local CD collection, the actual CD
screen close handler, Ara's reward while wearing its costume cosmetically, input
scrambling and restoration, timer pause, actual half-speed movement, teleport
consumption, durable trap state, reconnect history, and multiplayer notification
deduplication. The CD trigger and shop handler are invoked directly; this does not
claim a physics-driven pickup or a normal dialogue playthrough.

For native rendering, build and run `tests/HiddenDesktop.csproj`. It launches the
same disposable game on a new Windows desktop without switching the user's
desktop or injecting OS input. UI mode captures only the test game's browser,
feed, and HUD into `checks.png` and `feed.png` beneath the test root. These were
visually inspected for layout, wrapping, colors, and clipping. They do not prove
native clickability or physical keyboard/controller behavior.

These measures isolate managed save operations and suppress Steam integration;
they are not a comprehensive OS sandbox. The tests do not establish production
save isolation, remote-server/TLS behavior, native controller input, every possible
teleport/platforming route, or a full start-to-finish playthrough.
