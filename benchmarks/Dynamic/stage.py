from pathlib import Path
def put(n,s):Path(n).write_text(s,encoding="utf8")
for part in ("MGA_PC.Core","MGA_PC.KSP"):
 for p in Path("../..",part).rglob("*"):
  if p.suffix not in (".cs",".csproj") or "obj" in p.parts or "bin" in p.parts:continue
  dest=Path(part)/p.relative_to(Path("../..",part))
  dest.parent.mkdir(parents=True,exist_ok=True)
  if not dest.exists():put(dest,p.read_text(encoding="utf-8-sig"))
