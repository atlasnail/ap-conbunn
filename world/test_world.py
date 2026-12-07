"""Run from an Archipelago source installation where both APWorlds are installed."""
from collections import Counter
import unittest

from Options import OptionError
from test.general import setup_multiworld
from worlds.AutoWorld import AutoWorldRegister
from worlds.conbunn_cardboard_snail import ConbunnCardboardSnailWorld, DATA, GAME, ITEM_IDS, LOCATION_IDS


class SnailWorldTests(unittest.TestCase):
    def generate(self, **options):
        return setup_multiworld(ConbunnCardboardSnailWorld, seed=73451, options=options)

    def test_identity_and_ids(self):
        self.assertEqual(GAME, 'Conbunn Cardboard (Snail Version)')
        self.assertIs(AutoWorldRegister.world_types[GAME], ConbunnCardboardSnailWorld)
        self.assertEqual(len(LOCATION_IDS), 296)
        self.assertEqual(len(ITEM_IDS), 24)
        self.assertEqual(LOCATION_IDS['Cutout Forest Coin #1'], 2)
        self.assertEqual(ITEM_IDS['Dash'], 21)
        self.assertEqual(ITEM_IDS['CD'], 23)

    def test_options_and_pool(self):
        world = self.generate(cds_required_to_goal=5, cds_in_pool=5, start_with_dash=True,
                              start_with_bounce_pads=True, start_with_cable_car=True)
        counts = Counter(item.name for item in world.itempool)
        self.assertEqual(counts['CD'], 5)
        self.assertEqual(len(world.itempool), len(LOCATION_IDS))
        self.assertEqual({item.name for item in world.precollected_items[1]}, {'Dash', 'Bounce Pads', 'Cable Car'})
        self.assertTrue(all(counts[name] == 0 for name in ('Dash', 'Bounce Pads', 'Cable Car')))
        self.assertEqual(world.worlds[1].fill_slot_data()['cds_required_to_goal'], 5)

    def test_invalid_options(self):
        with self.assertRaises(OptionError):
            self.generate(cds_required_to_goal=40, cds_in_pool=5)
        with self.assertRaises(OptionError):
            self.generate(start_with_dash=True, start_inventory_from_pool={'Dash': 1})

    def test_completion_requires_festival_and_cds(self):
        world = self.generate()
        state = world.state
        for _ in range(25): state.collect(world.worlds[1].create_item('CD'))
        self.assertFalse(world.completion_condition[1](state))
        for name in DATA['unlocks'] + DATA['abilities']:
            state.collect(world.worlds[1].create_item(name))
        self.assertTrue(world.completion_condition[1](state))

    def test_original_can_coexist(self):
        original = AutoWorldRegister.world_types.get('Conbunn Cardboard')
        if original is None:
            self.skipTest('Install the original APWorld to test coexistence')
        self.assertEqual(original.item_name_to_id, ITEM_IDS)
        self.assertEqual(original.location_name_to_id, LOCATION_IDS)
        self.assertIsNot(original, ConbunnCardboardSnailWorld)


if __name__ == '__main__':
    unittest.main()
