"""Copy a built client into a Conbunn Cardboard install. Build it first with package.py."""
import argparse
from datetime import datetime
from pathlib import Path
import shutil

ROOT = Path(__file__).resolve().parent
CLIENT = ROOT / 'client' / 'bin' / 'Release' / 'net472'
FILES = ('ConbunnArchipelago.dll', 'Data/LocationIds.txt', 'Data/TransitionIds.txt',
         'Data/LocationDoors.txt', 'Data/world-data.json')

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('--game-dir', required=True, help='folder with ConbunnCardboard.exe')
args = parser.parse_args()
game = Path(args.game_dir).expanduser().resolve()

if not (game / 'ConbunnCardboard.exe').is_file():
    raise SystemExit(f"couldn't find ConbunnCardboard.exe in {game}")
if not (game / 'BepInEx' / 'core' / 'BepInEx.dll').is_file():
    raise SystemExit('BepInEx 5 isn\'t installed there yet. pop it in first, then run this again.')
if not (game / 'BepInEx' / 'plugins').is_dir() or not (game / 'BepInEx' / 'config').is_dir():
    raise SystemExit('Run the game once through Steam after installing BepInEx, then close it before installing the mod.')
for name in FILES:
    if not (CLIENT / name).is_file():
        raise SystemExit(f'missing {name}; build the client first (see README).')

target = game / 'BepInEx' / 'plugins' / 'ConbunnArchipelago'
backup = None
if target.exists():
    backup = game / 'BepInEx' / 'ConbunnArchipelago-backups' / datetime.now().strftime('%Y%m%d-%H%M%S')
    backup.parent.mkdir(parents=True, exist_ok=True)
    shutil.copytree(target, backup)

for name in FILES:
    source = CLIENT / name
    destination = target / name
    destination.parent.mkdir(parents=True, exist_ok=True)
    shutil.copy2(source, destination)

print(f'installed into {target}')
if backup is not None:
    print(f'your old plugin folder is backed up at {backup}')
if (game / 'MelonLoader').is_dir():
    print('heads up: this game also has MelonLoader. remove or disable the older')
    print('Conbunnipelago client before playing — two clients will fight.')
print('start the game, press F8 on the title screen, and connect.')
