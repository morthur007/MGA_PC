from pathlib import Path
from zipfile import ZipFile,ZIP_DEFLATED
import difflib,hashlib,re
out=Path("dsm-build")
root=Path("../..")
core='MGA_PC.Core.dll'
flight='MGA_PC.KSP.dll'
classic=Path('dsm-build/Classic')
ret=Path('dsm-build/Retooled')
assert (classic/core).read_bytes()==(ret/core).read_bytes()
assert (classic/flight).read_bytes()!=(ret/flight).read_bytes()
for target in ('Classic-1.12.5','Retooled-1.13.0','Multi'):
 libs={core:classic/core,flight:(ret if target.startswith('Retooled') else classic)/flight}
 if target=='Multi':libs['MGA_PC.KSP.zRetooled.dll']=ret/flight
 f=out/('MGA_PC-DSM-'+target+'.zip')
 content={'GameData/MGA_PC/Plugins/'+k:p.read_bytes() for k,p in libs.items()}
 assert all(v[:2]==b'MZ' and b'netstandard' not in v for v in content.values())
 for doc in ('LICENSE','THIRD_PARTY_NOTICES.md'):content['GameData/MGA_PC/'+doc]=(root/doc).read_bytes()
 content['GameData/MGA_PC/TESTE.md']=Path('DSM-TESTE.md').read_bytes().split('## Evidências'.encode())[0]
 with ZipFile(f,'w',ZIP_DEFLATED) as z:
  for k,v in content.items():z.writestr(k,v)
 with ZipFile(f) as z:assert z.testzip() is None and {k:z.read(k) for k in z.namelist()}==content

(out/'SHA256.txt').write_text(''.join(hashlib.sha256(f.read_bytes()).hexdigest()+'  '+f.name+'\n' for f in sorted(out.glob('*.zip'))))
