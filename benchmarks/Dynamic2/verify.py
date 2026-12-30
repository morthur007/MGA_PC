from controls import run
run("finalrun","stress","j0","stress/stop.log")
run("finalrun","dynamic","j0","scale/8.log",WORKERS="8")
