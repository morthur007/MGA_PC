$env:EXE='binB/Flight.exe'
$env:LOCAL_VARIANT='both'
$env:CASCADE='E'
python3 run.py E1 E2 E3 E4 E5
if ($LASTEXITCODE) {exit 1}
python3 fixtures.py binB/Flight.exe
python3 coverage.py binB/Flight.exe
python3 check.py
if ($LASTEXITCODE) {exit 1}
python3 summarize.py
