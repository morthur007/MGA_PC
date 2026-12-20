# SPDX-License-Identifier: MPL-2.0
"""Static UI string coverage check. Run before packaging, from any directory."""
from pathlib import Path
import re

src = Path(__file__).resolve().parents[1] / 'MGA_PC.KSP'
pairs = dict(re.findall(r'\{"([^"]+)","([^"]+)"\}', (src/'MgaLoc.cs').read_text()))
pattern = re.compile(r'MgaLoc\.(?:T|Format)\("([^"]+)"')
seen = set()
for file in 'FlightView FlightHarness Presentation PlanningJob Workbench FlightSession MoonPanel FlightMemory Feedback LunarFlight'.split():
    for n, line in enumerate((src/(file+'.cs')).read_text().splitlines(),1):
        for key in pattern.findall(line):
            assert key in pairs and pairs[key].strip(), (file,n,key)
            seen.add(key)
        if any(marker in line for marker in ('Debug.Log','throw new','Contains(','IndexOf(', 'static readonly string[] Languages')):
            continue
        # These strings describe warp eligibility in the original invariant diagnostic log.
        if file == 'FlightSession' and line.strip().startswith('return "'):
            continue
        line = pattern.sub('',line)
        assert not re.search(r'"[^"]*[áãíúâõçêóé][^"]*"',line,re.I), (file,n,line)
print(len(pairs),'pairs,',len(seen),'distinct UI references')
