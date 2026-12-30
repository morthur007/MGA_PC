import sys, subprocess
from pathlib import Path
from run_config import scenarios
for arg in sys.argv[1:]:
    n=arg.split('-')[0]
    cmd='regions '+scenarios[n]
    if '-' in arg:
        _,factor,cap=arg.split('-')
        cmd='tiny '+scenarios[n].rsplit(' ',1)[0]+' '+cap+' '+factor
    file=Path(arg+'.log')
    with file.open('wb') as output:
        subprocess.run([sys.executable,'mono.py','out/Flight.exe'],input=(cmd+'\n').encode(),stdout=output,check=True)
    text=file.read_text(encoding='utf-8-sig').replace('\ufeff','')
    file.write_text(text,encoding='utf8',newline='\n')
    print(arg,*[x for x in text.splitlines() if x.startswith(('QUEUE','TIME','GridSearch','BRUTE','END'))],sep='\n',flush=True)
