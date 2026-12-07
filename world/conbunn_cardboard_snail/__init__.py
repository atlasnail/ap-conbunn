"""Conbunn Cardboard (Snail Version) world, using the established ID and logic tables."""
import hashlib
import json
import pkgutil

from BaseClasses import Item, ItemClassification, Location, Region
from Options import Accessibility, OptionError
from worlds.AutoWorld import World

from .options import CDsInPool, CDsRequired, ConbunnOptions, StartWithBouncePads, StartWithCableCar, StartWithDash

GAME = "Conbunn Cardboard (Snail Version)"
DATA = json.loads(pkgutil.get_data(__name__, "data.json").decode("utf-8"))

LOCATION_ROWS = [row for kind in ("npcs", "coins", "cds", "skins") for row in DATA[kind]]
LOCATION_IDS = {row[0]: index for index, row in enumerate(LOCATION_ROWS, 1)}
ITEM_NAMES = DATA["unlocks"] + DATA["abilities"] + ["CD", "Cardboard Coin"]
ITEM_IDS = {name: index for index, name in enumerate(ITEM_NAMES, 1)}


class ConbunnItem(Item):
    game = GAME


class ConbunnLocation(Location):
    game = GAME


def requires(player, requirements):
    """Build an all-of rule; event coins model physical pickups rather than AP filler."""
    checks = tuple((name, count) for _, name, count in requirements)
    return lambda state: all(state.has(name, player, count) for name, count in checks)


class ConbunnCardboardSnailWorld(World):
    """A multiworld of cardboard coins, CDs, abilities, and destinations."""
    game = GAME
    options_dataclass = ConbunnOptions
    options: ConbunnOptions
    topology_present = True
    location_name_to_id = LOCATION_IDS
    item_name_to_id = ITEM_IDS

    def generate_early(self):
        # Regeneration must use the original resolved options, not a newly rolled YAML.
        all_passthrough = getattr(self.multiworld, "re_gen_passthrough", {}) or {}
        passthrough = all_passthrough.get(GAME, {})
        for key, cls in (("cds_required_to_goal", CDsRequired), ("cds_in_pool", CDsInPool),
                         ("start_with_dash", StartWithDash), ("start_with_bounce_pads", StartWithBouncePads),
                         ("start_with_cable_car", StartWithCableCar)):
            if key in passthrough:
                setattr(self.options, key, cls(passthrough[key]))
        if self.options.cds_in_pool.value < self.options.cds_required_to_goal.value:
            raise OptionError(f"{self.player_name}: cds_in_pool must be at least cds_required_to_goal")
        # AP removes pool-start items later; disallow duplicate requests with our toggles.
        for name, enabled in (("Dash", self.options.start_with_dash.value),
                              ("Bounce Pads", self.options.start_with_bounce_pads.value),
                              ("Cable Car", self.options.start_with_cable_car.value)):
            if enabled and self.options.start_inventory_from_pool.value.get(name, 0):
                raise OptionError(f"{self.player_name}: {name} is requested both by a start toggle and start_inventory_from_pool")
        # The upstream world forces full accessibility; preserve this behavior.
        if self.options.accessibility.value == Accessibility.option_minimal:
            self.options.accessibility = Accessibility(Accessibility.option_full)

    def create_regions(self):
        names = {name for edge in DATA["edges"] for name in edge[:2]}
        names.update(row[1] for row in LOCATION_ROWS)
        regions = {name: Region(name, self.player, self.multiworld) for name in sorted(names)}
        self.multiworld.regions.extend(regions.values())
        for source, destination, items in DATA["edges"]:
            rule = requires(self.player, [("item", item, 1) for item in items])
            regions[source].connect(regions[destination], rule=rule)
        for name, region in LOCATION_ROWS:
            rule = requires(self.player, DATA["rules"].get(name, []))
            location = ConbunnLocation(self.player, name, LOCATION_IDS[name], regions[region])
            location.access_rule = rule
            regions[region].locations.append(location)
        for name, region in DATA["coins"]:
            location = ConbunnLocation(self.player, "Event: " + name, None, regions[region])
            location.access_rule = requires(self.player, DATA["rules"].get(name, []))
            location.place_locked_item(ConbunnItem("Real Coin", ItemClassification.progression, None, self.player))
            regions[region].locations.append(location)

    def create_item(self, name):
        classification = ItemClassification.filler if name == "Cardboard Coin" else ItemClassification.progression
        return ConbunnItem(name, classification, ITEM_IDS[name], self.player)

    def get_filler_item_name(self):
        return "Cardboard Coin"

    def create_items(self):
        starts = {"Dash": self.options.start_with_dash.value,
                  "Bounce Pads": self.options.start_with_bounce_pads.value,
                  "Cable Car": self.options.start_with_cable_car.value}
        pool = []
        for name in DATA["unlocks"] + DATA["abilities"]:
            if starts.get(name, False):
                self.multiworld.push_precollected(self.create_item(name))
            else:
                pool.append(self.create_item(name))
        pool.extend(self.create_item("CD") for _ in range(self.options.cds_in_pool.value))
        remaining = len(LOCATION_ROWS) - len(pool)
        if remaining < 0:
            raise OptionError(f"{self.player_name}: item pool exceeds available checks")
        pool.extend(self.create_item("Cardboard Coin") for _ in range(remaining))
        self.multiworld.itempool.extend(pool)

    def set_rules(self):
        amount, player = self.options.cds_required_to_goal.value, self.player
        self.multiworld.completion_condition[player] = lambda state: (
            state.has("CD", player, amount) and state.can_reach("Cardbun Festival", "Region", player)
        )

    def fill_slot_data(self):
        # Hash instead of shuffling seed characters: different seeds cannot share saves
        # simply because they contain the same letters.
        identity = f"{self.multiworld.seed}:{self.player}:{self.player_name}".encode("utf-8")
        return {
            "uuid": "ap_" + hashlib.sha256(identity).hexdigest()[:32],
            "cds_required_to_goal": self.options.cds_required_to_goal.value,
            "cds_in_pool": self.options.cds_in_pool.value,
            "start_with_dash": self.options.start_with_dash.value,
            "start_with_bounce_pads": self.options.start_with_bounce_pads.value,
            "start_with_cable_car": self.options.start_with_cable_car.value,
        }
