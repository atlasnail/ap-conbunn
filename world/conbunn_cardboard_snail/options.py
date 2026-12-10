from dataclasses import dataclass
from Options import Choice, DefaultOnToggle, PerGameCommonOptions, Range, StartInventoryPool, Toggle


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


class CostumeChecks(DefaultOnToggle):
    """Costume rewards send checks. Off leaves costumes as ordinary local rewards."""
    display_name = "Costume checks"


class CDChecks(DefaultOnToggle):
    """CD pickups send checks and CDs are shuffled. Off keeps all 40 CDs in their vanilla places."""
    display_name = "CD checks"


class VisitChecks(Toggle):
    """Add one check for arriving in each of the 22 regions, including the starting region."""
    display_name = "Region visit checks"


class Traps(Toggle):
    """Allow traps to replace a small amount of filler. Individual trap switches also apply."""
    display_name = "Enable traps"


class MovementTrap(DefaultOnToggle):
    """Scramble movement directions for 10 seconds, for keyboard and controller alike."""
    display_name = "Movement trap"


class TeleportTrap(DefaultOnToggle):
    """Send Connie to a random unlocked transition arrival point."""
    display_name = "Teleport trap"


class SluggishTrap(DefaultOnToggle):
    """Slow movement to half speed for 10 seconds. Jump and Dash remain available."""
    display_name = "Sluggish trap"


class TrapPercentage(Range):
    """Percent of filler replaced by traps, rounded down; capped at 5 traps per player."""
    display_name = "Trap percentage of filler"
    range_start = 0
    range_end = 2
    default = 1


class StartingLocation(Choice):
    """Start at home, or choose a safe main-region entrance. Random chooses one of the five regions.
    The chosen region's entrance item starts unlocked and is replaced by filler.
    Reached loading zones are recorded for F6 fast travel, so downhill backtracking
    cannot strand you below missed coins. Gates use the same unlock and movement
    requirements in both directions. Bounce Pads remain subject to their own option.
    """
    display_name = "Starting location"
    option_vanilla = 0
    option_cutout_forest = 1
    option_ribbon_village = 2
    option_paper_bay = 3
    option_clay_canyon = 4
    option_polystyrene_peak = 5
    option_random_region = 6
    default = 0


class BouncePadPlacement(Choice):
    """Shuffle Bounce Pads normally, start with them, keep them local, or request an early
    placement locally/globally. Early uses Archipelago's early-item placement rules.
    The legacy start_with_bounce_pads toggle takes priority when true.
    """
    display_name = "Bounce Pad placement"
    option_normal = 0
    option_start = 1
    option_local = 2
    option_early_local = 3
    option_early_global = 4
    default = 0


class RandomStartingCostume(Toggle):
    """Start wearing one random non-default costume. This cosmetic grant does not collect its check."""
    display_name = "Random starting costume"


class RandomizeCostumeOnTransition(Toggle):
    """Wear a different random costume after each transition, without collecting costume checks."""
    display_name = "Randomize costume on transition"


@dataclass
class ConbunnOptions(PerGameCommonOptions):
    start_inventory_from_pool: StartInventoryPool
    cds_required_to_goal: CDsRequired
    cds_in_pool: CDsInPool
    start_with_dash: StartWithDash
    start_with_bounce_pads: StartWithBouncePads
    start_with_cable_car: StartWithCableCar
    costume_checks: CostumeChecks
    cd_checks: CDChecks
    visit_checks: VisitChecks
    traps: Traps
    movement_trap: MovementTrap
    teleport_trap: TeleportTrap
    sluggish_trap: SluggishTrap
    trap_percentage: TrapPercentage
    starting_location: StartingLocation
    bounce_pad_placement: BouncePadPlacement
    random_starting_costume: RandomStartingCostume
    randomize_costume_on_transition: RandomizeCostumeOnTransition
