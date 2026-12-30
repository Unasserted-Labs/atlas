"""Build after publish-standalone and prepare-frame on the same machine."""
from pathlib import Path
import os
import shutil
import subprocess
import sys

root = Path(__file__).resolve().parents[1]
if len(sys.argv) != 2 or sys.argv[1] not in ('linux-x64', 'win-x64'):
    raise SystemExit('Usage: python scripts/publish-desktop.py <linux-x64|win-x64>')
rid = sys.argv[1]
standalone = root / 'artifacts/standalone' / rid
exe = 'Atlas.exe' if rid == 'win-x64' else 'Atlas'
if not (standalone / exe).is_file() or not (standalone / 'atlas-git').is_dir():
    raise SystemExit('Publish the standalone package and bundled Git first.')
out = root / 'artifacts/desktop' / ('AtlasDesktop-win32-x64' if rid == 'win-x64' else 'AtlasDesktop-linux-x64')
subprocess.run(['dotnet', 'publish', 'src/Atlas.Desktop', '-c', 'Release', '-r', rid, '-m:1',
                '--self-contained', 'true', '-p:AtlasDesktopBuild=true',
                '-p:DebugType=None', '-o', str(out)],
               cwd=root, check=True)
resources = out / 'resources'
resources.mkdir(exist_ok=True)
shutil.copy2(standalone / exe, resources / exe)
if os.name != 'nt':
    (resources / exe).chmod(0o755)
if (resources / 'atlas-git').exists():
    shutil.rmtree(resources / 'atlas-git')
shutil.copytree(standalone / 'atlas-git', resources / 'atlas-git', symlinks=True)
