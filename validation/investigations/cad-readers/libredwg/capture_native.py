"""Capture exact native fields and public numeric probes in a separate process."""
import json
import subprocess


def capture_native(executable,fixtures,output):
    for path in sorted(fixtures.iterdir()):
        prefix=output/path.name
        command=[str(executable),path.suffix[1:].lower(),str(path)]
        if path.name=="06-transform-binary.dxf":
            command.append(str(prefix)+".native-dump.json")
        p=subprocess.run(command,capture_output=True,timeout=90,check=True)
        data=json.loads(p.stdout)
        data["stderr"]=p.stderr.decode("utf-8","replace")
        prefix.with_suffix(prefix.suffix+".native.json").write_text(json.dumps(data),encoding="utf-8")
