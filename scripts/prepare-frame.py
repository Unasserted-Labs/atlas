"""Fetch the exact reviewed FRAME commit and build a private, repository-local NuGet source."""
from pathlib import Path
import subprocess
import sys

commit = '486ee3319ebfd0273c27ae6043a740a22718d0fb'
remote = 'https://github.com/Unasserted-Labs/frame.git'
root = Path(__file__).resolve().parents[1] / '.frame'
source = root / commit
source.mkdir(parents=True, exist_ok=True)


def git(*args):
    return subprocess.check_output(['git', *args], cwd=source, text=True).strip()


if not (source / '.git').exists():
    git('init', '-q')
if not (source / 'eng/pack.py').exists():
    git('fetch', '--depth=1', remote, commit)
    git('checkout', '--detach', commit)
if git('rev-parse', 'HEAD') != commit or git('status', '--porcelain'):
    sys.exit('Unexpected FRAME checkout. Use a fresh checkout or move the local .frame directory aside.')
subprocess.run([sys.executable, str(source / 'eng/pack.py'), str(root / 'feed')], cwd=source, check=True)
print('Prepared FRAME', commit)
