"""Execute an Archipelago script using a selected source directory (no installation changes)."""
import os
from pathlib import Path
import runpy
import sys

ap = Path(sys.argv[1]).resolve()
script = sys.argv[2]
sys.path.insert(0, str(ap))
sys.argv = [str(ap / script), *sys.argv[3:]]
os.environ['SKIP_REQUIREMENTS_UPDATE'] = '1'
os.environ['PYTHONDONTWRITEBYTECODE'] = '1'
import Utils
Utils.local_path.cached_path = str(ap)
Utils.user_path.cached_path = str(ap)
runpy.run_path(str(ap / script), run_name='__main__')
