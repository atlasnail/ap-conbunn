"""Build the client and world, optionally including a verified BepInEx setup bundle. No game files are packaged."""
import argparse
import hashlib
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

0. close the game and back up your saves.
1. install BepInEx 5.4.23.5 x64 first, if it isn't already there:
   https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5
2. FIRST INSTALL ONLY: start the game once through Steam, then close it. BepInEx
   must create its plugins and config folders BEFORE adding any mod files.
3. extract this zip straight into that folder. you should end up with:
   BepInEx/plugins/ConbunnArchipelago/ConbunnArchipelago.dll
   ...and a Data folder next to it.
4. don't run the old MelonLoader client, or an older BepInEx client, at the same
   time. this replaces it. (generator-side worlds can both be installed fine.)
5. install conbunn_cardboard_snail.apworld with the Archipelago launcher
   ("Install APWorld"). keep the original apworld too if you want both games.
6. drop test.yaml into the player files folder, rename the slot, and generate a
   brand new multiworld. this isn't a rename of an old seed.
7. start the game, press F8 on the title screen, and connect.
   F6 travels to learned loading zones; F7 switches toast/feed; F9 shows checks.
   Hosted archipelago.gg addresses automatically use secure WebSockets.

v0.5.1 connects to v0.5.0 seeds with their original gate rules. Install the new
APWorld and generate a new seed for bidirectional gates. Pre-v0.5.0 seeds need
their matching older client.
the full readme is included as ConbunnArchipelago-README.md and lives in the repo:
https://github.com/atlasnail/ap-conbunn

have fun, and don't stand on the cables.
"""

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('--game-dir', required=True, help='Conbunn Cardboard game installation folder')
parser.add_argument('--bepinex-core-dir', help='BepInEx/core, if different from game installation')
parser.add_argument('--bepinex-zip', type=Path, help='official BepInEx 5.4.23.5 x64 ZIP; enables the all-in-one setup package')
parser.add_argument('--doorstop-source', type=Path, help='UnityDoorstop v4.5.0 source ZIP, required for the setup package')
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
    archive.write(ROOT / 'README.md', 'ConbunnArchipelago-README.md')
print('built world/conbunn_cardboard_snail.apworld and ConbunnArchipelago-Snail-client.zip')

if args.bepinex_zip:
    def verified(path, digest):
        if path is None or not path.is_file() or hashlib.sha256(path.read_bytes()).hexdigest() != digest:
            raise SystemExit(f'installer dependency failed SHA256 verification: {path}')
    verified(args.bepinex_zip, '82f9878551030f54657792c0740d9d51a09500eeae1fba21106b0c441e6732c4')
    verified(args.doorstop_source, '7f0c963104aa08bf5fefef8ff85e7fecd8306838f5af3101487d9db4e9188d63')
    with ZipFile(ROOT / 'ConbunnArchipelago-Snail-setup.zip', 'w', ZIP_DEFLATED) as archive:
        for name in ('Install.cmd', 'Install.ps1'):
            archive.write(ROOT / 'installer' / name, name)
        archive.write(args.bepinex_zip, 'payload/BepInEx_win_x64_5.4.23.5.zip')
        archive.write(ROOT / 'ConbunnArchipelago-Snail-client.zip', 'payload/ConbunnArchipelago-Snail-client.zip')
        archive.write(ROOT / 'world/conbunn_cardboard_snail.apworld', 'conbunn_cardboard_snail.apworld')
        archive.write(ROOT / 'world/test.yaml', 'test.yaml')
        archive.write(ROOT / 'README.md', 'README.md')
        archive.write(ROOT / 'RELEASE_NOTES.md', 'RELEASE_NOTES.md')
        archive.write(ROOT / 'installer/README.md', 'INSTALLER-README.md')
        for path in sorted((ROOT / 'third_party').iterdir()):
            archive.write(path, 'licenses/' + path.name)
        archive.write(args.doorstop_source, 'licenses/UnityDoorstop-4.5.0-source.zip')
        archive.writestr('START-HERE.txt', 'Extract this setup ZIP to a separate folder. Run Install.cmd and select your game folder.\n'
            'On first installation it installs BepInEx only. Run the game once through Steam, close it, then rerun Install.cmd.\n'
            'The second pass installs the mod. Install the APWorld and generate a new v0.5.1 seed for bidirectional gates.\n'
            'Existing v0.5.0 seeds retain their original rules. F6 travels to reached zones; F7 changes notifications; F9 shows checks.\n')
    print('built ConbunnArchipelago-Snail-setup.zip (BepInEx, notices, Doorstop source, two-stage installer)')
