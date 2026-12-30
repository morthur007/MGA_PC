# SPDX-License-Identifier: MPL-2.0
"""Static UI string coverage check. Run before packaging, from any directory."""
from pathlib import Path
import re

src = Path(__file__).resolve().parents[1] / 'MGA_PC.KSP'
pairs = dict(re.findall(r'\{"([^"]+)","([^"]+)"\}', (src/'MgaLoc.cs').read_text(encoding='utf-8')))
pattern = re.compile(r'MgaLoc\.(?:T|Format)\("([^"]+)"')
# Existing diagnostic/status tokens are consumed by node tracking and logs.
# Match only these literals, not whole files or future messages on the same line.
diagnostics = {
    'NodeChain': (
        'Ejeção criada. Aguardando SOI', 'Ejeção criada', 'Sem patch de saída',
        'após nó TCM',
    ),
    'LiveAdjustment': (
        'Nós removidos. Confirme o ajuste para reconstruir as etapas futuras.',
        'Próximo encontro ', 'SOI secundária ',
    ),
}
seen = set()
for file in 'FlightView FlightHarness Presentation PlanningJob Workbench FlightSession ApplySession MoonPanel FlightMemory Feedback LunarFlight NodeChain LiveAdjustment EncounterProbe StreamingPanel'.split():
    for n, line in enumerate((src/(file+'.cs')).read_text(encoding='utf-8').splitlines(),1):
        for key in pattern.findall(line):
            assert key in pairs and pairs[key].strip(), (file,n,key)
            seen.add(key)
        if any(marker in line for marker in ('Debug.Log','throw new','Contains(','IndexOf(', 'static readonly string[] Languages')):
            continue
        # These strings describe warp eligibility in the original invariant diagnostic log.
        if file == 'FlightSession' and line.strip().startswith('return "'):
            continue
        line = pattern.sub('""',line)
        if file == 'NodeChain' and 'Status = $"Saída dt={' in line:
            line = line.replace('Saída dt=', 'dt=')
        if file == 'LiveAdjustment' and '$"Leitura incompatível para {kind} err=' in line:
            line = line.replace('Leitura incompatível para {kind} err=', '{kind} err=')
        for token in diagnostics.get(file, ()):
            line = line.replace(f'"{token}"', '""')
        assert not re.search(r'"[^"]*[áãíúâõçêóé][^"]*"',line,re.I), (file,n,line)
print(len(pairs),'pairs,',len(seen),'distinct UI references')
