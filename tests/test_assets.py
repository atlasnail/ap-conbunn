"""Checks that release artifacts agree with source and contain no game assemblies."""
import json
from pathlib import Path
import unittest
from zipfile import ZipFile

ROOT = Path(__file__).resolve().parents[1]


class ReleaseAssets(unittest.TestCase):
    def test_tables_match(self):
        self.assertEqual((ROOT / 'world/conbunn_cardboard_snail/data.json').read_bytes(),
                         (ROOT / 'client/Data/world-data.json').read_bytes())
        data = json.loads((ROOT / 'client/Data/world-data.json').read_text(encoding='utf-8'))
        self.assertEqual(set(data['regions']), set(data['region_keys'].values()))
        for region in data['starting_regions']:
            self.assertIn(region, data['start_triggers'])

    def test_packages(self):
        with ZipFile(ROOT / 'ConbunnArchipelago-Snail-client.zip') as archive:
            self.assertIn('BepInEx/plugins/ConbunnArchipelago/ConbunnArchipelago.dll', archive.namelist())
            self.assertEqual(sum(name.endswith('.dll') for name in archive.namelist()), 1)
            self.assertEqual(archive.read('BepInEx/plugins/ConbunnArchipelago/ConbunnArchipelago.dll'),
                             (ROOT / 'client/bin/Release/net472/ConbunnArchipelago.dll').read_bytes())
            self.assertIn('start the game once', archive.read('INSTALL.txt').decode())
        with ZipFile(ROOT / 'world/conbunn_cardboard_snail.apworld') as archive:
            self.assertEqual(archive.read('conbunn_cardboard_snail/data.json'),
                             (ROOT / 'client/Data/world-data.json').read_bytes())
        with ZipFile(ROOT / 'ConbunnArchipelago-Snail-setup.zip') as archive:
            names = archive.namelist()
            self.assertIn('Install.ps1', names)
            self.assertIn('licenses/UnityDoorstop-4.5.0-source.zip', names)
            self.assertIn('licenses/BepInEx.txt', names)
            self.assertFalse(any('Assembly-CSharp' in name or 'UnityPlayer' in name for name in names))
            self.assertEqual(archive.read('payload/ConbunnArchipelago-Snail-client.zip'),
                             (ROOT / 'ConbunnArchipelago-Snail-client.zip').read_bytes())


if __name__ == '__main__':
    unittest.main()
