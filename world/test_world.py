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
        self.assertEqual(len(LOCATION_IDS), 318)
        self.assertEqual(len(ITEM_IDS), 30)
        self.assertEqual(LOCATION_IDS['Cutout Forest Coin #1'], 2)
        self.assertEqual(ITEM_IDS['Dash'], 21)
        self.assertEqual(ITEM_IDS['CD'], 23)

    def test_cd_checks_use_disc_titles(self):
        cd_names = [row[0] for row in DATA['cds']]
        self.assertEqual(len(cd_names), 40)
        self.assertTrue(all(name.endswith(' (CD)') for name in cd_names))
        self.assertIn('Bunbun Rush B(un) (CD)', LOCATION_IDS)
        self.assertIn("Fuya's Dedication EP (CD)", LOCATION_IDS)
        self.assertNotIn('Cutout Forest CD #1', LOCATION_IDS)
        self.assertTrue(all(name in LOCATION_IDS for name in cd_names))

    def test_options_and_pool(self):
        world = self.generate(cds_required_to_goal=5, cds_in_pool=5, start_with_dash=True,
                              start_with_bounce_pads=True, start_with_cable_car=True)
        counts = Counter(item.name for item in world.itempool)
        self.assertEqual(counts['CD'], 5)
        self.assertEqual(len(world.itempool), 296)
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
        self.assertTrue(all(ITEM_IDS[name] == code for name, code in original.item_name_to_id.items()))
        # The Snail Version intentionally uses readable CD titles, so names differ;
        # the stable location IDs are what the two worlds share.
        self.assertEqual(set(original.location_name_to_id.values()), set(range(1, 297)))
        self.assertIsNot(original, ConbunnCardboardSnailWorld)

    def test_check_category_combinations(self):
        for cds in (False, True):
            for skins in (False, True):
                for visits in (False, True):
                    with self.subTest(cds=cds, skins=skins, visits=visits):
                        mw = self.generate(cd_checks=cds, costume_checks=skins, visit_checks=visits)
                        expected = 251 + 40 * cds + 5 * skins + 22 * visits
                        real = [loc for loc in mw.get_locations(1) if loc.address is not None]
                        self.assertEqual(len(real), expected)
                        self.assertEqual(len(mw.itempool), expected)
                        self.assertEqual(sum(i.name == 'CD' for i in mw.itempool), 40 if cds else 0)
                        events = [loc for loc in mw.get_locations(1) if loc.name.startswith('Local CD: ')]
                        self.assertEqual(len(events), 0 if cds else 40)
                        self.assertTrue(all(LOCATION_IDS[loc.name] == loc.address for loc in real))

    def test_traps_and_filler(self):
        for options in ({}, {'traps': True}, {'traps': True, 'trap_percentage': 2},
                        {'traps': True, 'movement_trap': False, 'teleport_trap': False, 'sluggish_trap': False},
                        {'traps': True, 'movement_trap': False, 'teleport_trap': False}):
            mw = self.generate(**options)
            counts = Counter(i.name for i in mw.itempool)
            traps = [i for i in mw.itempool if i.name in DATA['traps']]
            self.assertLessEqual(len(traps), 5)
            if not options.get('traps') or all(options.get(key) is False for key in ('movement_trap', 'teleport_trap', 'sluggish_trap')):
                self.assertEqual(len(traps), 0)
            else:
                self.assertGreater(len(traps), 0)
            if options.get('movement_trap') is False:
                self.assertEqual(counts['Movement Trap'], 0)
            if options.get('teleport_trap') is False:
                self.assertEqual(counts['Teleport Trap'], 0)
            self.assertTrue(all(counts[name] > 0 for name in DATA['fillers']))
            self.assertLessEqual(max(counts[name] for name in DATA['fillers']) - min(counts[name] for name in DATA['fillers']), 1)

    def test_bounce_pad_placement(self):
        for mode in range(5):
            mw = self.generate(bounce_pad_placement=mode)
            self.assertEqual(sum(i.name == 'Bounce Pads' for i in mw.precollected_items[1]), mode == 1)
            self.assertEqual('Bounce Pads' in mw.worlds[1].options.local_items.value, mode in (2, 3))
            self.assertEqual(mw.local_early_items[1].get('Bounce Pads', 0), mode == 3)
            self.assertEqual(mw.early_items[1].get('Bounce Pads', 0), mode == 4)
        with self.assertRaises(OptionError):
            self.generate(bounce_pad_placement=2, non_local_items={'Bounce Pads'})

    def test_starting_regions_and_local_cds_are_beatable(self):
        for start in range(7):
            for cds in (False, True):
                mw = self.generate(starting_location=start, cd_checks=cds, visit_checks=True)
                world = mw.worlds[1]
                self.assertIn(world.start_region, DATA['starting_regions'])
                self.assertTrue(mw.state.can_reach(world.start_region, 'Region', 1))
                self.assertTrue(any(loc.can_reach(mw.state) and loc.address is not None for loc in mw.get_locations(1)))
                state = mw.get_all_state()
                self.assertTrue(mw.completion_condition[1](state))
                self.assertTrue(all(loc.can_reach(state) for loc in mw.get_locations(1)))

    def test_start_costume_and_regeneration(self):
        mw = self.generate(starting_location=6, random_starting_costume=True)
        data = mw.worlds[1].fill_slot_data()
        self.assertIn(data['starting_costume'], range(1, 6))
        self.assertEqual(data['content_version'], 6)
        world = self.generate().worlds[1]
        world.multiworld.re_gen_passthrough = {GAME: data}
        world.generate_early()
        self.assertEqual(world.start_region, data['resolved_start_region'])
        self.assertEqual(world.start_costume, data['starting_costume'])

    def test_full_fill_across_starting_regions_and_local_modes(self):
        from Fill import distribute_items_restrictive
        from worlds.generic.Rules import locality_rules
        for start in range(7):
            for cds in (False, True):
                with self.subTest(start=start, cds=cds):
                    mw = self.generate(starting_location=start, cd_checks=cds, visit_checks=True,
                                       costume_checks=False, bounce_pad_placement=3, traps=True)
                    locality_rules(mw)
                    distribute_items_restrictive(mw)
                    self.assertTrue(mw.can_beat_game())
                    self.assertFalse(mw.get_unfilled_locations())
        mw = setup_multiworld([ConbunnCardboardSnailWorld] * 2, seed=505005,
                              options=[{'bounce_pad_placement': 3, 'starting_location': 6},
                                       {'bounce_pad_placement': 4, 'cd_checks': False, 'visit_checks': True}])
        locality_rules(mw)
        distribute_items_restrictive(mw)
        self.assertTrue(mw.can_beat_game())
        self.assertEqual(next(loc.player for loc in mw.get_locations() if loc.item and loc.item.name == 'Bounce Pads' and loc.item.player == 1), 1)

    def test_backtracking_preserves_pad_option_and_gate_symmetry(self):
        for start in range(1, 6):
            mw = self.generate(starting_location=start)
            world = mw.worlds[1]
            pads = [i for i in mw.precollected_items[1] if i.name == 'Bounce Pads']
            self.assertFalse(pads)
            self.assertEqual(sum(i.name == 'Bounce Pads' for i in mw.itempool), 1)
            self.assertEqual(len(mw.itempool), 296)
            self.assertEqual(world.fill_slot_data()['logic_version'], 2)
        edges = {(a, b, tuple(items)) for a, b, items in DATA['edges']}
        for gate in DATA['gates']:
            a, b = gate['regions']
            items = tuple(gate['items'])
            self.assertIn((a, b, items), edges)
            self.assertIn((b, a, items), edges)
        late = self.generate(starting_location=5, bounce_pad_placement=3)
        self.assertIn('Bounce Pads', late.local_early_items[1])
        self.assertTrue(late.worlds[1].fill_slot_data()['fast_travel'])

    def test_legacy_regeneration_keeps_old_rules(self):
        old = self.generate().worlds[1]
        old.multiworld.re_gen_passthrough = {GAME: {'resolved_start_region': 'Polystyrene Peak', 'content_version': 5}}
        old.generate_early()
        self.assertEqual(old.logic_version, 1)


if __name__ == '__main__':
    unittest.main()
