from pathlib import Path
import subprocess,sys,os
os.chdir(Path(__file__).parent)
for target,date,system,h in [('Jool',0,'stock',120000000),('Jool',2160000,'stock',120000000),('Neidon',0,'opm',500000000)]:
    if len(sys.argv)>1 and target not in sys.argv[1:]:continue
    name=f'{target}-{date}'
    for mode,argument in [('bench',h),('replay',name+'.txt')]:
        path=Path(name+('.txt' if mode=='bench' else '.replay'))
        with path.open('wb') as out:
            ret=subprocess.run([sys.executable,'mono.py','out/Flight.exe'],input=f'{mode} {target} {date} {system} {argument}\n'.encode(),stdout=out)
        ret.check_returncode()
        data=path.read_text(encoding='utf8').replace('\ufeff','')
        path.write_text(data,encoding='utf8',newline='\n')
        if mode=='bench':
            print(name,*[x for x in data.splitlines() if x.startswith(('GRID','ROUND','TIME total','END','FAIL'))],sep='\n',flush=True)
        else: print('Replayed',data.count('REPLAY '),flush=True)
