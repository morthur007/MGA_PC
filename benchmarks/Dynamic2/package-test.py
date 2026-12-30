import difflib,hashlib,zipfile
from pathlib import Path
out=Path("entrega")
out.mkdir(exist_ok=True)
root=Path("../..")
changes=[];patch=[]
for name in ("MGA_PC.Core","MGA_PC.KSP"):
 for p in sorted(Path(name).rglob("*")):
  if p.suffix not in (".cs",".csproj") or {"bin","obj"}&set(p.parts):continue
  q=root/p
  old=q.read_bytes().decode("utf8").splitlines(True) if q.exists() else []
  new=p.read_bytes().decode("utf8").splitlines(True)
  new=[l.replace("\r\n","\n") for l in new]
  if old and old[0].endswith("\r\n"):new=[l.replace("\r\n","\n").replace("\n","\r\n") for l in new]
  if old==new:continue
  path=p.as_posix()
  changes.append(("M " if q.exists() else "A ")+path)
  patch.extend(difflib.unified_diff(old,new,'a/'+path if q.exists() else '/dev/null','b/'+path))
(out/'experimental.diff').write_bytes(''.join(patch).encode())
(out/'arquivos.txt').write_text('\n'.join(changes)+'\n\nFerramentas e documentação em benchmarks/Dynamic2/\nmicro.py\ninstrument.py\npackage-test.py\nKSP.md\nAUDITORIA.md\nshort/*.log\ntimed/*.log\n',encoding="utf8")
assert Path("exp/Classic/MGA_PC.KSP.dll").read_bytes()!=Path("exp/Retooled/MGA_PC.KSP.dll").read_bytes()
for target,version in [('Classic','1.12.5'),('Retooled','1.13.0')]:
 f=out/f'MGA_PC-Dynamic-Test-{target}-{version}.zip'
 with zipfile.ZipFile(f,'w',zipfile.ZIP_DEFLATED) as z:
  for lib in ['MGA_PC.Core.dll','MGA_PC.KSP.dll']:
   raw=Path("exp",target,lib).read_bytes()
   assert raw[:2]==b'MZ' and b'netstandard' not in raw
   z.writestr('GameData/MGA_PC/Plugins/'+lib,raw)
  for doc in ['LICENSE','THIRD_PARTY_NOTICES.md']:z.write(root/doc,'GameData/MGA_PC/'+doc)
  z.write('KSP.md','GameData/MGA_PC/TESTE.md')
 with zipfile.ZipFile(f) as z:
  assert z.testzip() is None and len(z.namelist())==5
  for lib in ['MGA_PC.Core.dll','MGA_PC.KSP.dll']:
   assert z.read('GameData/MGA_PC/Plugins/'+lib)==Path("exp",target,lib).read_bytes()
 print(f,hashlib.sha256(f.read_bytes()).hexdigest())
if Path("AUDITORIA.md").exists():
 with zipfile.ZipFile(out/'Diagnostico.zip','w',zipfile.ZIP_DEFLATED) as z:
  for file in [out/'experimental.diff',out/'arquivos.txt',*map(Path,('AUDITORIA.md','KSP.md','micro.py','instrument.py','package-test.py'))]:z.write(file,file.name)
  for folder in ("short","timed"):
   for f in Path(folder).glob("*.log"):z.write(f)
