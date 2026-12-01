"""Capture LibreDWG's CLI result without rewriting its output."""
import json
import subprocess


def capture(bin_dir, fixtures, output):
    output.mkdir()
    for path in sorted(fixtures.iterdir()):
        local=output/path.name
        dump=local.with_suffix(local.suffix+".candidate.json")
        dwg=path.suffix.lower()==".dwg"
        command=[str(bin_dir/("dwgread.exe" if dwg else "dxfread.exe")),
                 *(["-v2","-O","JSON"] if dwg else ["-j"]),"-o",str(dump),str(path)]
        p=subprocess.run(command,capture_output=True,timeout=90)
        try:
            data=json.loads(dump.read_bytes())
            valid=isinstance(data.get("OBJECTS"),list)
        except (OSError,ValueError):
            valid=False
        record=dict(code=p.returncode,parsed=valid,notes=p.stderr.decode("utf-8","replace"))
        local.with_suffix(local.suffix+".status.json").write_text(json.dumps(record),encoding="utf-8")
