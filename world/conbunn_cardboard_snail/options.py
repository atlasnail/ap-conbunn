from dataclasses import dataclass
from Options import PerGameCommonOptions, Range, StartInventoryPool, Toggle


class CDsRequired(Range):
    """How many CDs you need before the DJ lets you finish. 5–40; 25 is the usual."""
    display_name = "CDs required to goal"
    range_start = 5
    range_end = 40
    default = 25


class CDsInPool(Range):
    """How many CDs get shuffled into the pile. Can't be lower than the goal."""
    display_name = "CDs in item pool"
    range_start = 5
    range_end = 40
    default = 40


class StartWithDash(Toggle):
    """Start with Dash. The pool's copy turns into a filler coin instead."""
    display_name = "Start with Dash"


class StartWithBouncePads(Toggle):
    """Start with Bounce Pads. The pool's copy turns into a filler coin instead."""
    display_name = "Start with Bounce Pads"


class StartWithCableCar(Toggle):
    """Start with Cable Car. The pool's copy turns into a filler coin instead."""
    display_name = "Start with Cable Car"


@dataclass
class ConbunnOptions(PerGameCommonOptions):
    start_inventory_from_pool: StartInventoryPool
    cds_required_to_goal: CDsRequired
    cds_in_pool: CDsInPool
    start_with_dash: StartWithDash
    start_with_bounce_pads: StartWithBouncePads
    start_with_cable_car: StartWithCableCar
