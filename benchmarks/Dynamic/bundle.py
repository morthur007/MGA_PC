from pathlib import Path
import difflib,zipfile
root=Path(__file__).resolve().parent
out=[]
for part in ("MGA_PC.Core","MGA_PC.KSP","release"):
 for f in sorted(Path(part).rglob("*")):
  if f.suffix not in [".cs",".csproj",".py"] or {"obj","bin"}&set(f.parts):continue
  old=root.parent.parent/f
  a=old.read_text(encoding="utf-8-sig").splitlines(True) if old.exists() else []
  b=f.read_text(encoding="utf-8-sig").splitlines(True)
  if a!=b:
   print(f)
   out.extend(difflib.unified_diff(a,b,fromfile="a/"+f.as_posix() if old.exists() else "/dev/null",tofile="b/"+f.as_posix()))
Path("experimental.diff").write_text("".join(out),encoding="utf8")
with zipfile.ZipFile("../Dynamic-resultados.zip","w",zipfile.ZIP_DEFLATED,6) as z:
 for f in sorted(Path(".").rglob("*")):
  if not f.is_file() or set(f.parts)&{"bin","obj","build","original","probe","__pycache__","MGA_PC.Tests","MGA_PC.Cli"}:continue
  if f.suffix in (".exe",".dll",".pdb",".cache"):continue
  z.write(f,"Dynamic/"+f.as_posix())
 for name in ["Input.cs","Opm.cs"]:
  z.write("../LegDP/"+name,"LegDP/"+name)
 z.write("../../Directory.Build.props","Directory.Build.props")
with zipfile.ZipFile("../Dynamic-resultados.zip") as z:assert z.testzip() is None
