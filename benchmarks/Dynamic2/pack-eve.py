from pathlib import Path
from zipfile import ZipFile,ZIP_DEFLATED
import difflib,hashlib,re
out=Path('eve-sync')
out.mkdir(exist_ok=True)
root=Path('../..')
def text(p):
 return p.read_text(encoding="utf-8").splitlines(True) if p.exists() else []
def write(p,s):p.write_bytes(s.encode('utf-8'))
# Restore the previous experiment in memory to emit a separate incremental diff.
prior={}
lines=text(Path('aplicacao/dev.diff'))
for j in range(len(lines)-1,0,-1):
 if lines[j].startswith(chr(92)+' No newline'):
  lines[j-1]=lines[j-1].rstrip(chr(10))
  del lines[j]
i=0
while i<len(lines):
 assert lines[i].startswith('--- '),lines[i]
 path=Path(lines[i+1][6:].strip())
 old=text(root/path);curr=[];pos=0;i+=2
 while i<len(lines) and lines[i].startswith('@@'):
  off=int(re.match(r'@@ -(\d+)',lines[i])[1]); off=max(0,off-1)
  curr+=old[pos:off];pos=off;i+=1
  while i<len(lines) and not lines[i].startswith(('@@','--- ')):
   s=lines[i];i+=1
   if s[0]!='+':
    assert old[pos]==s[1:],(path,pos)
    pos+=1
   if s[0]!='-':curr.append(s[1:])
 prior[path]=curr+old[pos:]
files=[p for folder in ['MGA_PC.Core','MGA_PC.KSP'] for p in sorted(Path(folder).rglob('*')) if p.suffix in ['.cs','.csproj'] and not set(p.parts)&{'obj','bin'}]
files+=list(map(Path,['MGA_PC.Tests/ReturnApplicability.cs','MGA_PC.Tests/Fixtures/ReturnProbe.json','MGA_PC.Tests/Fixtures/ReturnKaren.json','MGA_PC.Tests/Fixtures/ReturnEveSync.json']))
for name in ['dev','incremental']:
 patch=[];changes=[]
 for p in files:
  old=prior.get(p,text(root/p)) if name=='incremental' else text(root/p)
  new=text(p)
  if old==new:continue
  changes.append(p.as_posix())
  for line in difflib.unified_diff(old,new,'a/'+p.as_posix() if old else '/dev/null','b/'+p.as_posix()):
   patch.append(line if line.endswith('\n') else line+'\n\\ No newline at end of file\n')
 write(out/(name+'.diff'),''.join(patch))
 write(out/(name+'.txt'),'\n'.join(changes)+'\n')
core='MGA_PC.Core.dll'
flight='MGA_PC.KSP.dll'
classic=Path('exp/Classic')
ret=Path('exp/Retooled')
assert (classic/core).read_bytes()==(ret/core).read_bytes()
assert (classic/flight).read_bytes()!=(ret/flight).read_bytes()
for target in ('Classic-1.12.5','Retooled-1.13.0','Multi'):
 libs={core:classic/core,flight:(ret if target.startswith('Retooled') else classic)/flight}
 if target=='Multi':libs['MGA_PC.KSP.zRetooled.dll']=ret/flight
 f=out/('MGA_PC-EveSync-'+target+'.zip')
 content={'GameData/MGA_PC/Plugins/'+k:p.read_bytes() for k,p in libs.items()}
 assert all(v[:2]==b'MZ' and b'netstandard' not in v for v in content.values())
 for doc in ('LICENSE','THIRD_PARTY_NOTICES.md'):content['GameData/MGA_PC/'+doc]=(root/doc).read_bytes()
 content['GameData/MGA_PC/TESTE.md']=Path('EVE-SYNC.md').read_bytes().split('## Evidências'.encode())[0]
 with ZipFile(f,'w',ZIP_DEFLATED) as z:
  for k,v in content.items():z.writestr(k,v)
 with ZipFile(f) as z:assert z.testzip() is None and {k:z.read(k) for k in z.namelist()}==content
with ZipFile(out/'Diagnostico.zip','w',ZIP_DEFLATED) as z:
 for p in [*files[-4:],Path('EVE-SYNC.md'),Path('eve-replay.py'),Path('pack-eve.py'),Path('suite-eve.log'),*Path('eveCheck').glob('*.log'),Path('replay/Program.cs'),Path('replay/replay.csproj'),Path('replay/eve.txt'),*out.glob('*.diff'),out/'dev.txt',out/'incremental.txt']:z.write(p)
write(out/'SHA256.txt',''.join(hashlib.sha256(f.read_bytes()).hexdigest()+'  '+f.name+'\n' for f in sorted(out.glob('*.zip'))))
