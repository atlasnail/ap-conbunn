"""Build and package the client and world without bundling game files or BepInEx."""
import argparse
from pathlib import Path
import subprocess
from zipfile import ZIP_DEFLATED, ZipFile

ROOT = Path(__file__).resolve().parent
WORLD = ROOT / 'world' / 'conbunn_cardboard_snail'
CLIENT = ROOT / 'client' / 'bin' / 'Release' / 'net472'
WORLD_FILES = ('__init__.py', 'options.py', 'data.json', 'archipelago.json')
CLIENT_FILES = ('ConbunnArchipelago.dll', 'Data/LocationIds.txt', 'Data/TransitionIds.txt',
                'Data/LocationDoors.txt', 'Data/world-data.json')

INSTALL_TEXT = """\
conbunn archipelago — snail version
-----------------------------------

this zip goes in the game folder, the one with ConbunnCardboard.exe.

0. close the game. back up your saves if you're the cautious type (you should be).
1. install BepInEx 5.4.23.5 x64 first, if it isn't already there:
   https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5
2. extract this zip straight into that folder. you should end up with:
   BepInEx/plugins/ConbunnArchipelago/ConbunnArchipelago.dll
   ...and a Data folder next to it.
3. don't run the old MelonLoader client, or an older BepInEx client, at the same
   time. this replaces it. (generator-side worlds can both be installed fine.)
4. install conbunn_cardboard_snail.apworld with the Archipelago launcher
   ("Install APWorld"). keep the original apworld too if you want both games.
5. drop test.yaml into the player files folder, rename the slot, and generate a
   brand new multiworld. this isn't a rename of an old seed.
6. start the game, press F8 on the title screen, and plug in.

the full readme lives in the repo. have fun, and don't stand on the cables.
"""

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('--game-dir', required=True, help='Conbunn Cardboard game installation folder')
parser.add_argument('--bepinex-core-dir', help='BepInEx/core, if different from game installation')
args = parser.parse_args()

world_data = WORLD / 'data.json'
client_data = ROOT / 'client' / 'Data' / 'world-data.json'
if world_data.read_bytes() != client_data.read_bytes():
    raise SystemExit('world and client mapping data differ; reconcile them before packaging.')

command = ['dotnet', 'build', str(ROOT / 'client' / 'ConbunnArchipelago.csproj'),
           '-c', 'Release', '-p:GameDir=' + str(Path(args.game_dir).resolve())]
if args.bepinex_core_dir:
    command.append('-p:BepInExCoreDir=' + str(Path(args.bepinex_core_dir).resolve()))
subprocess.run(command, cwd=ROOT, check=True)

for path in [*(WORLD / name for name in WORLD_FILES), *(CLIENT / name for name in CLIENT_FILES)]:
    if not path.is_file():
        raise SystemExit(f'missing {path}; cannot package the release.')
if world_data.read_bytes() != (CLIENT / 'Data' / 'world-data.json').read_bytes():
    raise SystemExit('built client mapping data does not match the world.')

with ZipFile(ROOT / 'world' / 'conbunn_cardboard_snail.apworld', 'w', ZIP_DEFLATED) as archive:
    for name in WORLD_FILES:
        archive.write(WORLD / name, f'conbunn_cardboard_snail/{name}')

with ZipFile(ROOT / 'ConbunnArchipelago-Snail-client.zip', 'w', ZIP_DEFLATED) as archive:
    for name in CLIENT_FILES:
        archive.write(CLIENT / name, f'BepInEx/plugins/ConbunnArchipelago/{name}')
    archive.writestr('INSTALL.txt', INSTALL_TEXT)
print('built world/conbunn_cardboard_snail.apworld and ConbunnArchipelago-Snail-client.zip')
