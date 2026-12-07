"""Prepare a disposable runtime copy. Large, unmodified assets use hard links.

Pass the real Steam game directory, optionally reusing an existing test-game copy.
Every file that will be patched is copied independently. Headless-unsafe title
videos are disabled only in copied scene files.
"""
import argparse
import os
from pathlib import Path
import shutil
import UnityPy

ROOT = Path(__file__).resolve().parents[1]
parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('--test-game', type=Path)
parser.add_argument('--steam-game', type=Path, required=True)
args = parser.parse_args()
source = args.test_game or args.steam_game
target = ROOT / '.test-work/runtime-test/game'
if target.exists():
    raise SystemExit('Disposable game already exists; reuse it or select a new test workspace.')
target.mkdir(parents=True)
for name in ('ConbunnCardboard.exe', 'UnityPlayer.dll', 'winhttp.dll', 'doorstop_config.ini', '.doorstop_version'):
    shutil.copy2(source / name, target / name)
for dirname in ('ConbunnCardboard_Data', 'MonoBleedingEdge'):
    for src in (source / dirname).rglob('*'):
        relative = src.relative_to(source)
        if not src.is_file() or src.name.lower() == 'steam_api64.dll':
            continue
        dest = target / relative
        dest.parent.mkdir(parents=True, exist_ok=True)
        if src.name in ('Assembly-CSharp.dll', 'Assembly-CSharp-firstpass.dll'):
            shutil.copy2(args.steam_game / relative, dest)
        elif src.name in ('globalgamemanagers', 'level0', 'level1'):
            shutil.copy2(src, dest)
        else:
            os.link(src, dest)
shutil.copytree(args.steam_game / 'BepInEx/core', target / 'BepInEx/core')
shutil.copytree(ROOT / 'client/bin/Release/net472', target / 'BepInEx/plugins/ConbunnArchipelago')
settings = target / 'ConbunnCardboard_Data/globalgamemanagers'
env = UnityPy.load(str(settings))
for obj in env.objects:
    if obj.type.name == 'PlayerSettings':
        data = obj.read_typetree()
        data.update(companyName='SnailModTests', productName='SnailContent050', submitAnalytics=False)
        obj.save_typetree(data)
settings.write_bytes(env.file.save())
for name in ('level0', 'level1'):
    scene = target / 'ConbunnCardboard_Data' / name
    env = UnityPy.load(str(scene))
    changed = False
    for obj in env.objects:
        if obj.type.name == 'VideoPlayer':
            data = obj.read_typetree()
            for key in ('m_PlayOnAwake', 'm_Enabled'):
                if key in data:
                    data[key] = False
            obj.save_typetree(data)
            changed = True
    if changed:
        scene.write_bytes(env.file.save())
print(target)
