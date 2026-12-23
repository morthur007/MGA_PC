# SPDX-License-Identifier: MPL-2.0
"""Build two non-overlapping release archives and a self-contained Git checkout."""
import json
import os
from pathlib import Path
import subprocess
import tempfile
import zipfile

root = Path(__file__).resolve().parents[1]
os.chdir(root)
destination = Path(os.environ.get('MGA_RELEASE_OUT', root.parent))
destination.mkdir(parents=True, exist_ok=True)
prefix = destination / 'MGA_PC-0.9.2.1-beta-'
docs = ['README.md', 'CHANGELOG.md', 'LICENSE', 'THIRD_PARTY_NOTICES.md', 'docs/TROUBLESHOOTING.md']


def git(*args, cwd=root):
    return subprocess.check_output(['git', *args], cwd=cwd, text=True).strip()


def pack(base, name):
    archive = Path(str(prefix) + name + '.zip')
    with zipfile.ZipFile(archive, 'w', zipfile.ZIP_DEFLATED) as z:
        for p in sorted(base.rglob('*')):
            if p.is_file():
                z.write(p, p.relative_to(base))
    with zipfile.ZipFile(archive) as z:
        assert z.testzip() is None
        dest = base.parent / ('check-' + name)
        z.extractall(dest)
        for n in z.namelist():
            assert not set(Path(n).parts).intersection({'obj','bin','TestResults','.vs'})
            if '.git' not in Path(n).parts:
                data = (dest / n).read_bytes()
                for path in (str(Path.home()), str(root)):
                    assert path.encode() not in data and path.encode('utf-16le') not in data, n
    print('Verified', archive.name)
    return dest


if git('status','--porcelain'):
    raise SystemExit('Commit changes before packaging')
with tempfile.TemporaryDirectory() as tmp:
    tmp = Path(tmp)
    for env, name, game in [('KSP_CLASSIC','KSP1.12.5','1.12.5'),('KSP_RETOOLED','Retooled1.13.0','1.13.0')]:
        folder = tmp / name
        target = folder / 'GameData/MGA_PC'
        plugins = target / 'Plugins'
        plugins.mkdir(parents=True)
        output = tmp / ('build-' + game)
        subprocess.run(['dotnet','build','MGA_PC.KSP','-c','Release','-t:Rebuild',
                        '-p:KSP_ROOT='+os.environ[env],'-p:OutputPath='+str(output)+'/',
                        '-p:DebugType=None','-p:ContinuousIntegrationBuild=false','-warnaserror'],check=True)
        for dll in ('MGA_PC.Core.dll','MGA_PC.KSP.dll'):
            (plugins / dll).write_bytes((output / dll).read_bytes())
        for doc in docs:
            (target / doc).parent.mkdir(parents=True, exist_ok=True)
            (target / doc).write_bytes((root / doc).read_bytes())
        (target / 'MGA_PC.version').write_bytes((root / 'release' / (game+'.version')).read_bytes())
        check = pack(folder,name) / 'GameData/MGA_PC'
        assert all((check / d).read_bytes()==(root / d).read_bytes() for d in docs)
        expected = set(docs) | {'MGA_PC.version', 'Plugins/MGA_PC.Core.dll', 'Plugins/MGA_PC.KSP.dll'}
        actual = {str(p.relative_to(check).as_posix()) for p in check.rglob('*') if p.is_file()}
        assert actual == expected, actual ^ expected
        for dll in ('MGA_PC.Core.dll', 'MGA_PC.KSP.dll'):
            assert (check / 'Plugins' / dll).read_bytes() == (output / dll).read_bytes()
        meta = json.loads((check / 'MGA_PC.version').read_text())
        for key in ('KSP_VERSION','KSP_VERSION_MIN','KSP_VERSION_MAX'):
            assert '.'.join(str(meta[key][k]) for k in ('MAJOR','MINOR','PATCH')) == game
    src = tmp / 'src/MGA_PC'
    git('clone','--quiet','--no-hardlinks','--no-local',str(root),str(src))
    git('remote','remove','origin',cwd=src)
    # Local clone reflogs can include the absolute source path.
    git('reflog','expire','--expire=all','--all',cwd=src)
    check = pack(src.parent,'source') / 'MGA_PC'
    tracked = set(git('ls-files', '-z').rstrip('\0').split('\0'))
    extracted = {p.relative_to(check).as_posix() for p in check.rglob('*')
                 if p.is_file() and p.relative_to(check).parts[0] != '.git'}
    assert tracked == extracted, tracked ^ extracted
    git('fsck','--full',cwd=check)
    assert git('rev-parse','HEAD',cwd=check)==git('rev-parse','HEAD')
    assert not git('status','--porcelain',cwd=check)
    print('Clean checkout',git('rev-parse','--short','HEAD',cwd=check))
