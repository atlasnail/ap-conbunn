"""Conbunn Cardboard (Snail Version) world, using the established ID and logic tables."""
import hashlib
import json
import pkgutil

from BaseClasses import Item, ItemClassification, Location, Region
from Options import Accessibility, OptionError
from worlds.AutoWorld import World

from .options import ConbunnOptions

GAME = "Conbunn Cardboard (Snail Version)"
DATA = json.loads(pkgutil.get_data(__name__, "data.json").decode("utf-8"))

LOCATION_ROWS = [row for kind in ("npcs", "coins", "cds", "skins") for row in DATA[kind]]
LOCATION_IDS = {row[0]: index for index, row in enumerate(LOCATION_ROWS, 1)}
# Append IDs; toggling checks must never renumber the physical pickup table.
VISIT_ROWS = [("Visit: " + region, region) for region in DATA["regions"]]
LOCATION_IDS.update({name: len(LOCATION_ROWS) + i for i, (name, _) in enumerate(VISIT_ROWS, 1)})
ITEM_NAMES = DATA["unlocks"] + DATA["abilities"] + ["CD"] + DATA["fillers"] + DATA["traps"]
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
        for key, cls in self.options_dataclass.type_hints.items():
            if key in passthrough:
                setattr(self.options, key, cls(passthrough[key]))
        if self.options.cd_checks and self.options.cds_in_pool.value < self.options.cds_required_to_goal.value:
            raise OptionError(f"{self.player_name}: cds_in_pool must be at least cds_required_to_goal")
        # AP removes pool-start items later; disallow duplicate requests with our toggles.
        for name, enabled in (("Dash", self.options.start_with_dash.value),
                              ("Bounce Pads", self.options.start_with_bounce_pads.value or self.options.bounce_pad_placement == 1),
                              ("Cable Car", self.options.start_with_cable_car.value)):
            if enabled and self.options.start_inventory_from_pool.value.get(name, 0):
                raise OptionError(f"{self.player_name}: {name} is requested both by a start toggle and start_inventory_from_pool")
        # The upstream world forces full accessibility; preserve this behavior.
        if self.options.accessibility.value == Accessibility.option_minimal:
            self.options.accessibility = Accessibility(Accessibility.option_full)
        resolved = passthrough.get("resolved_start_region")
        choice = self.options.starting_location.value
        self.start_region = resolved or (self.random.choice(DATA["starting_regions"]) if choice == 6 else
                                        DATA["starting_regions"][max(0, choice - 1)])
        if self.start_region not in DATA["starting_regions"]:
            raise OptionError(f"{self.player_name}: invalid resolved starting region")
        self.start_unlock = "Transition Unlock: " + self.start_region
        if self.start_unlock not in ITEM_IDS:
            self.start_unlock = None
        self.logic_version = passthrough.get("logic_version", 1 if passthrough else 2)
        starts_with_pads = bool(self.options.start_with_bounce_pads or self.options.bounce_pad_placement == 1)
        placement = self.options.bounce_pad_placement.value
        if not starts_with_pads and placement in (2, 3):
            if "Bounce Pads" in self.options.non_local_items.value:
                raise OptionError(f"{self.player_name}: local Bounce Pads conflict with non_local_items")
            self.options.local_items.value.add("Bounce Pads")
        if not starts_with_pads and placement in (3, 4):
            early = self.multiworld.local_early_items if placement == 3 else self.multiworld.early_items
            early[self.player]["Bounce Pads"] = 1
        self.start_costume = int(passthrough.get("starting_costume", 0))
        if self.options.random_starting_costume and not self.start_costume:
            self.start_costume = self.random.randint(1, 5)

    def location_requirements(self, name, region):
        return [rule for rule in DATA["rules"].get(name, [])
                if self.logic_version < 2 or rule[1] != "Transition Unlock: " + region]

    def selected_rows(self):
        kinds = ["npcs", "coins"]
        if self.options.cd_checks:
            kinds.append("cds")
        if self.options.costume_checks:
            kinds.append("skins")
        return [row for kind in kinds for row in DATA[kind]] + (VISIT_ROWS if self.options.visit_checks else [])

    def create_regions(self):
        names = {name for edge in DATA["edges"] for name in edge[:2]}
        names.update(row[1] for row in LOCATION_ROWS)
        regions = {name: Region(name, self.player, self.multiworld) for name in sorted(names)}
        self.multiworld.regions.extend(regions.values())
        for source, destination, items in DATA["edges"] if self.logic_version >= 2 else DATA["legacy_edges"]:
            if source == "Menu":
                destination = self.start_region
            rule = requires(self.player, [("item", item, 1) for item in items])
            regions[source].connect(regions[destination], rule=rule)
        for name, region in self.selected_rows():
            rule = requires(self.player, self.location_requirements(name, region))
            location = ConbunnLocation(self.player, name, LOCATION_IDS[name], regions[region])
            location.access_rule = rule
            regions[region].locations.append(location)
        if not self.options.cd_checks:
            for name, region in DATA["cds"]:
                location = ConbunnLocation(self.player, "Local CD: " + name, None, regions[region])
                location.access_rule = requires(self.player, self.location_requirements(name, region))
                location.place_locked_item(ConbunnItem("CD", ItemClassification.progression, None, self.player))
                regions[region].locations.append(location)
        for name, region in DATA["coins"]:
            location = ConbunnLocation(self.player, "Event: " + name, None, regions[region])
            location.access_rule = requires(self.player, self.location_requirements(name, region))
            location.place_locked_item(ConbunnItem("Real Coin", ItemClassification.progression, None, self.player))
            regions[region].locations.append(location)

    def create_item(self, name):
        classification = (ItemClassification.filler if name in DATA["fillers"] else
                          ItemClassification.trap if name in DATA["traps"] else ItemClassification.progression)
        return ConbunnItem(name, classification, ITEM_IDS[name], self.player)

    def get_filler_item_name(self):
        return self.random.choice(DATA["fillers"])

    def create_items(self):
        starts = {"Dash": self.options.start_with_dash.value,
                  "Bounce Pads": self.options.start_with_bounce_pads.value or self.options.bounce_pad_placement == 1,
                  "Cable Car": self.options.start_with_cable_car.value}
        pool = []
        for name in DATA["unlocks"] + DATA["abilities"]:
            if starts.get(name, False) or name == self.start_unlock:
                if self.options.start_inventory_from_pool.value.get(name, 0):
                    raise OptionError(f"{self.player_name}: {name} already granted by the starting location")
                if not self.options.start_inventory.value.get(name, 0):
                    self.multiworld.push_precollected(self.create_item(name))
            else:
                pool.append(self.create_item(name))
        if self.options.cd_checks:
            pool.extend(self.create_item("CD") for _ in range(self.options.cds_in_pool.value))
        remaining = len(self.selected_rows()) - len(pool)
        if remaining < 0:
            raise OptionError(f"{self.player_name}: item pool exceeds available checks")
        enabled_traps = [name for name, enabled in zip(DATA["traps"],
                         (self.options.movement_trap, self.options.teleport_trap, self.options.sluggish_trap)) if enabled]
        trap_count = min(5, remaining * self.options.trap_percentage.value // 100) if self.options.traps and enabled_traps else 0
        pool.extend(self.create_item(self.random.choice(enabled_traps)) for _ in range(trap_count))
        # Cycle all four fillers evenly before shuffling; even a small pool gets variety.
        fillers = [DATA["fillers"][i % len(DATA["fillers"])] for i in range(remaining - trap_count)]
        self.random.shuffle(fillers)
        pool.extend(self.create_item(name) for name in fillers)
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
        data = {key: getattr(self.options, key).value for key in (
            "cds_required_to_goal", "cds_in_pool", "start_with_dash", "start_with_bounce_pads", "start_with_cable_car",
            "costume_checks", "cd_checks", "visit_checks", "traps", "movement_trap", "teleport_trap", "sluggish_trap",
            "trap_percentage", "starting_location", "bounce_pad_placement", "random_starting_costume", "randomize_costume_on_transition")}
        data.update({
            "content_version": 6 if self.logic_version >= 2 else 5,
            "logic_version": self.logic_version,
            "fast_travel": True,
            "resolved_start_region": self.start_region,
            "starting_costume": self.start_costume,
            "uuid": "ap_" + hashlib.sha256(identity).hexdigest()[:32],
        })
        return data
