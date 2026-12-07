"""Run repository world tests using an existing Archipelago source/dependency install.

python tests/run_world_tests.py --ap-root C:/path/to/Archipelago
The runner loads this repo's world in memory without replacing an installed APWorld.
"""
import argparse
import importlib.util
from pathlib import Path
import sys
import unittest

ROOT = Path(__file__).resolve().parents[1]


def use_source_world():
    import worlds
    from worlds.AutoWorld import AutoWorldRegister
    name = 'worlds.conbunn_cardboard_snail'
    AutoWorldRegister.world_types.pop('Conbunn Cardboard (Snail Version)', None)
    for key in list(sys.modules):
        if key == name or key.startswith(name + '.'):
            del sys.modules[key]
    source = ROOT / 'world/conbunn_cardboard_snail'
    spec = importlib.util.spec_from_file_location(name, source / '__init__.py', submodule_search_locations=[str(source)])
    module = importlib.util.module_from_spec(spec)
    sys.modules[name] = module
    spec.loader.exec_module(module)
    worlds.network_data_package['games'][module.GAME] = module.ConbunnCardboardSnailWorld.get_data_package_data()
    return module


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--ap-root', required=True)
    args = parser.parse_args()
    sys.path.insert(0, str(Path(args.ap_root).resolve()))
    use_source_world()
    spec = importlib.util.spec_from_file_location('snail_world_tests', ROOT / 'world/test_world.py')
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    suite = unittest.defaultTestLoader.loadTestsFromModule(module)
    result = unittest.TextTestRunner(verbosity=2).run(suite)
    raise SystemExit(not result.wasSuccessful())
