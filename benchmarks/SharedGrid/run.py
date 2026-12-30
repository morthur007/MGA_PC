"""Serial Stock experiment. Launch a fresh Mono host for every sample."""
import os
from pathlib import Path
import subprocess
import sys

here = Path(__file__).resolve().parent
output = here.parents[1] / "dist" / "grid430"
exe = here / "bin" / "Release" / "net472" / "Flight.exe"


def measure(command, target):
    result = subprocess.run([sys.executable, str(here / "mono.py"), str(exe)],
                            input=(command + "\n").encode(), stdout=subprocess.PIPE,
                            check=True)
    text = result.stdout.decode("utf-8-sig").replace("\ufeff", "")
    target.write_bytes(result.stdout)
    if "ERROR " in text or "END " not in text:
        raise RuntimeError(text)
    print(command, *(s for s in text.splitlines() if s.startswith(("SUM ", "CONTROL_WIN "))))


if __name__ == "__main__":
    if not os.environ.get("RET"):
        raise SystemExit("Set RET to the KSP Retooled folder.")
    output.mkdir(parents=True, exist_ok=True)
    args = sys.argv[1:] or ["32", "64", "96", "control"]
    for step in args:
        if step == "control":
            for dt in (0, 2160000):
                for dest, via, years in [("Jool", "Eve-Kerbin-Kerbin", 2), ("Moho", "Eve-Eve", 1)]:
                    measure(f"{dest} {dt} 0 Kerbin-{via}-{dest} {years}",
                            output / f"control {dest} {dt}.txt")
        else:
            if step not in ("32", "64", "96"):
                raise SystemExit("Use 32, 64, 96 or control")
            for dt in (0, 2160000):
                for dest in ("Jool", "Moho", "Duna"):
                    case = f"{dest} {dt} {step}"
                    measure(case, output / f"{case}.txt")
    subprocess.run([sys.executable, str(here / "compare.py"), str(output)], check=True)
