import os,subprocess,sys
for variant in sys.argv[1:]:
 subprocess.run([sys.executable,"local.py",variant,"binB/Flight.exe"],env=dict(os.environ,LOCAL_VARIANT=variant),check=True)
