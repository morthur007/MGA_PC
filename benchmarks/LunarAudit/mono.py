import ctypes as c,os,sys
from pathlib import Path
os.chdir(Path(__file__).parent)
r=Path(os.environ['RET'])
m=r/'MonoBleedingEdge'
managed=r/'KSP_x64_Data'/'Managed'
exe=Path(sys.argv[1]).resolve()
dll=c.CDLL(str(m/'EmbedRuntime'/'mono-2.0-bdwgc.dll'))
p=c.c_void_p
s=c.c_char_p
i=c.c_int
def fn(name,ret,*args):
 f=getattr(dll,name);f.restype=ret;f.argtypes=args;return f
fn('mono_set_dirs',None,s,s)(bytes(managed),bytes(m/'etc'))
fn('mono_set_assemblies_path',None,s)(bytes(managed)+b';'+bytes(exe.parent))
fn('mono_config_parse',None,s)(None)
probe=None
if os.getenv('ALLOC')=='1':
 probe=c.CDLL(str(Path('allocation.dll').resolve()))
 assert probe.install(p(dll._handle))
if os.getenv('PROBE')=='1':
 probe=c.CDLL(str(Path('gcprobe.dll').resolve()))
 assert probe.install(p(dll._handle))
dom=fn('mono_jit_init_version',p,s,s)(b'Bench',b'v4.0.30319')
if not dom:sys.exit(2)
asm=fn('mono_domain_assembly_open',p,p,s)(dom,bytes(exe))
if not asm:sys.exit(3)
argv=(s*2)(bytes(exe),None)
class Stats(c.Structure):
 _fields_=[('cb',c.c_uint32),('faults',c.c_uint32)]+[(name,c.c_size_t) for name in 'peak ws pp p np n peakpage page private'.split()]
def memory(label):
 st=Stats()
 st.cb=c.sizeof(st)
 if not c.windll.psapi.GetProcessMemoryInfo(c.c_void_p(-1),c.byref(st),st.cb):raise c.WinError()
 print(label, st.peak, st.ws, st.private,flush=True)
memory("START")
ret=fn('mono_jit_exec',i,p,p,i,c.POINTER(s))(dom,asm,1,argv)
memory('END')
if probe:probe.dump()
os._exit(ret)
