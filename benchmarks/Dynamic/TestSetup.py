from pathlib import Path
import shutil
for name in ("MGA_PC.Tests","MGA_PC.Cli"):
 root=Path("../..",name)
 for path in root.rglob("*"):
  if not path.is_file() or "bin" in path.parts or "obj" in path.parts:continue
  dest=Path(name)/path.relative_to(root)
  dest.parent.mkdir(exist_ok=True,parents=True)
  if path.suffix==".csproj":
   s=path.read_text(encoding="utf8").replace("../examples/","../../../examples/")
   if name=="MGA_PC.Tests":
    s=s.replace("</Project>",'<ItemGroup><Compile Include="../MGA_PC.KSP/Dynamic*.cs"/></ItemGroup></Project>')
   dest.write_text(s,encoding="utf8")
  else:shutil.copyfile(path,dest)
