# SPDX-License-Identifier: MPL-2.0
"""Build a multiversioned release archive and a self-contained Git checkout."""
import json
import os
from pathlib import Path
import re
import subprocess
import tempfile
import xml.etree.ElementTree as ET
import zipfile

root = Path(__file__).resolve().parents[1]
os.chdir(root)
destination = Path(os.environ.get('MGA_RELEASE_OUT', root.parent))
destination.mkdir(parents=True, exist_ok=True)
version = ET.parse(root / 'Directory.Build.props').findtext('./PropertyGroup/Version')
if not re.fullmatch(r'\d+\.\d+\.\d+(?:-beta)?', version or ''):
    raise SystemExit('Expected major.minor.patch with optional -beta in Directory.Build.props')
numeric = version.split('-')[0] + '.0'
prefix = destination / f'MGA_PC-{version}'
docs = ['README.md', 'CHANGELOG.md', 'LICENSE', 'THIRD_PARTY_NOTICES.md', 'docs/TROUBLESHOOTING.md']


def validate_version():
    fields = ('MAJOR', 'MINOR', 'PATCH', 'BUILD')
    expected = dict(zip(fields, map(int, numeric.split('.'))))
    for name in ('MGA_PC', '1.12.5', '1.13.0'):
        path = root / 'release' / (name + '.version')
        meta = json.loads(path.read_text(encoding='utf-8'))
        if meta['VERSION'] != expected or any(type(v) is not int for v in meta['VERSION'].values()):
            raise SystemExit(f'{path.name}: expected VERSION {numeric}')

    changelog = (root / 'CHANGELOG.md').read_text(encoding='utf-8')
    releases = re.findall(r'^## \[([^\]]+)\](.*)$', changelog, re.M)
    if not releases or releases[0][0] != version:
        raise SystemExit(f'CHANGELOG.md: expected first heading for {version}')
    for name in ('README.md', 'docs/BUILDING.md'):
        text = (root / name).read_text(encoding='utf-8')
        if name == 'README.md':
            badge = re.search(r'/badge/version-([0-9.]+(?:--beta)?)-', text)
            if not badge or badge.group(1).replace('--', '-') != version:
                raise SystemExit(f'{name}: expected badge for {version}')
        elif f'`{numeric}`' not in text or f'`{version}`' not in text:
            raise SystemExit(f'{name}: expected {version} and {numeric}')
        archives = set(re.findall(r'MGA_PC-[\d.]+(?:-beta)?(?:-source)?\.zip', text))
        if archives != {f'MGA_PC-{version}.zip', f'MGA_PC-{version}-source.zip'}:
            raise SystemExit(f'{name}: expected plugin and source archives for {version}')


def git(*args, cwd=root):
    return subprocess.check_output(['git', *args], cwd=cwd, text=True).strip()


def pack(base, suffix=None):
    archive = Path(f'{prefix}-{suffix}.zip' if suffix else f'{prefix}.zip')
    with zipfile.ZipFile(archive, 'w', zipfile.ZIP_DEFLATED) as z:
        for p in sorted(base.rglob('*')):
            if p.is_file():
                z.write(p, p.relative_to(base))
    with zipfile.ZipFile(archive) as z:
        assert z.testzip() is None
        dest = base.parent / ('check-' + (suffix or 'plugin'))
        z.extractall(dest)
        for n in z.namelist():
            assert not set(Path(n).parts).intersection({'obj', 'bin', 'TestResults', '.vs'})
            if '.git' not in Path(n).parts:
                data = (dest / n).read_bytes()
                for path in (str(Path.home()), str(root)):
                    assert path.encode() not in data and path.encode('utf-16le') not in data, n
    print('Verified', archive.name)
    return dest


def build(env_var, output, extra_props=()):
    cmd = [
        'dotnet', 'build', 'MGA_PC.KSP', '-c', 'Release', '-t:Rebuild',
        '-p:KSP_ROOT=' + os.environ[env_var],
        '-p:OutputPath=' + str(output) + '/',
        '-p:DebugType=None',
        '-p:ContinuousIntegrationBuild=false',
        '-warnaserror',
        *extra_props,
    ]
    subprocess.run(cmd, check=True)
    return output


validate_version()
if git('status', '--porcelain'):
    raise SystemExit('Commit changes before packaging')
with tempfile.TemporaryDirectory() as tmp:
    tmp = Path(tmp)
    out_classic = build('KSP_CLASSIC', tmp / 'build-1.12.5')
    out_retooled = build('KSP_RETOOLED', tmp / 'build-1.13.0', ['-p:MgaTarget=Retooled'])

    folder = tmp / 'plugin'
    target = folder / 'GameData/MGA_PC'
    plugins = target / 'Plugins'
    plugins.mkdir(parents=True)

    dll_sources = {
        'MGA_PC.Core.dll': out_classic / 'MGA_PC.Core.dll',
        'MGA_PC.KSP.dll': out_classic / 'MGA_PC.KSP.dll',
        'MGA_PC.KSP.zRetooled.dll': out_retooled / 'MGA_PC.KSP.dll',
    }
    assert dll_sources['MGA_PC.KSP.dll'].read_bytes() != dll_sources['MGA_PC.KSP.zRetooled.dll'].read_bytes(), \
        'Classic and Retooled plugin DLLs must differ'

    for dst_name, src_path in dll_sources.items():
        (plugins / dst_name).write_bytes(src_path.read_bytes())
    for doc in docs:
        (target / doc).parent.mkdir(parents=True, exist_ok=True)
        (target / doc).write_bytes((root / doc).read_bytes())
    (target / 'MGA_PC.version').write_bytes((root / 'release/MGA_PC.version').read_bytes())

    check = pack(folder) / 'GameData/MGA_PC'
    assert all((check / d).read_bytes() == (root / d).read_bytes() for d in docs)
    expected = set(docs) | {'MGA_PC.version'} | {f'Plugins/{name}' for name in dll_sources}
    actual = {str(p.relative_to(check).as_posix()) for p in check.rglob('*') if p.is_file()}
    assert actual == expected, actual ^ expected
    for dst_name, src_path in dll_sources.items():
        assert (check / 'Plugins' / dst_name).read_bytes() == src_path.read_bytes()
    meta = json.loads((check / 'MGA_PC.version').read_text(encoding='utf-8'))
    ver = lambda key: '.'.join(str(meta[key][k]) for k in ('MAJOR', 'MINOR', 'PATCH'))
    assert ver('KSP_VERSION_MIN') == '1.12.5'
    assert ver('KSP_VERSION_MAX') == '1.13.0'

    src = tmp / 'src/MGA_PC'
    git('clone', '--quiet', '--no-hardlinks', '--no-local', str(root), str(src))
    git('remote', 'remove', 'origin', cwd=src)
    # Local clone reflogs can include the absolute source path.
    git('reflog', 'expire', '--expire=all', '--all', cwd=src)
    check = pack(src.parent, 'source') / 'MGA_PC'
    tracked = set(git('ls-files', '-z').rstrip('\0').split('\0'))
    extracted = {p.relative_to(check).as_posix() for p in check.rglob('*')
                 if p.is_file() and p.relative_to(check).parts[0] != '.git'}
    assert tracked == extracted, tracked ^ extracted
    git('fsck', '--full', cwd=check)
    assert git('rev-parse', 'HEAD', cwd=check) == git('rev-parse', 'HEAD')
    assert not git('status', '--porcelain', cwd=check)
    print('Clean checkout', git('rev-parse', '--short', 'HEAD', cwd=check))
