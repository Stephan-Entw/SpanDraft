"""Reproduce the pinned DEV-79 synthetic investigation."""
import argparse
from collections import Counter
import csv
import hashlib
import json
import math
import os
from pathlib import Path
import shutil
import subprocess
import sys

from result import check_row, FAIL, OPEN, PASS
from verify_acadsharp import acadsharp_results

ROOT = Path(__file__).resolve().parent
PUBLIC = ROOT / "fixtures"
BASELINE = ROOT / "results/fixture-status.csv"
KEYS = ("library", "fixture", "area", "check", "status")
LOCAL_DWG = ("07-oda-transform-2018.dwg", "08-oda-inch-2000.dwg", "09-oda-R14.dwg")


def load(path):
    return json.loads(path.read_bytes())


def write_rows(path, rows, fields=None):
    with path.open("w", encoding="utf-8", newline="") as stream:
        writer = csv.DictWriter(stream, fieldnames=fields or list(rows[0]), lineterminator="\n",
                                extrasaction="ignore")
        writer.writeheader()
        writer.writerows(rows)


def compare_status(rows, expected, libraries, fixtures):
    def counts(values):
        return Counter(tuple(r[key] for key in KEYS) for r in values
                       if r["library"] in libraries and r["fixture"] in fixtures)
    actual, reference = counts(rows), counts(expected)
    if not reference or actual != reference:
        for label, delta in (("Missing or changed", reference-actual), ("Unexpected", actual-reference)):
            for key, n in sorted(delta.items())[:15]:
                print(f"{label} ({n}): {' / '.join(key)}", file=sys.stderr)
        raise ValueError("The recorded fixture status matrix did not reproduce.")


def prepare_inputs(args):
    dest=args.output/"input"
    dest.mkdir()
    fixtures=[]
    for line in (PUBLIC/"SHA256SUMS").read_text(encoding="ascii").splitlines():
        expected,name=line.split("  ",1)
        p=args.fixtures/name
        if args.fixtures==PUBLIC and hashlib.sha256(p.read_bytes()).hexdigest()!=expected:
            raise ValueError(f"Fixture checksum changed: {name}")
        shutil.copyfile(p,dest/name)
        fixtures.append(name)
    if args.local_dwg:
        for name in LOCAL_DWG:
            shutil.copyfile(args.local_dwg/name,dest/name)
            fixtures.append(name)
    return dest,fixtures


def run_rust(bin_dir, input_dir, output, fixtures, oracle, gaps):
    from verify_rust import Compare, cadkit_data
    verify=Compare()
    for library in ("acadrust","cadkit"):
        candidate=output/library
        candidate.mkdir()
        records={}
        exe=bin_dir/(library+"-adapter"+(".exe" if os.name=="nt" else ""))
        for name in fixtures:
            report=candidate/(name+".json")
            p=subprocess.run([str(exe),str(input_dir/name),str(report),"fixture"],
                             timeout=90,capture_output=True,check=True)
            data=load(report)
            if p.stderr:
                data["stderr"]=p.stderr.decode("utf-8","replace")
            records[name]=cadkit_data(data) if data["ok"] and library=="cadkit" else data
        verify.fixtures(library,records,oracle,gaps,input_dir)
    return verify.rows


def run_libredwg(bin_dir,input_dir,output,fixtures,oracle,gaps):
    import ezdxf
    from libredwg.capture import capture
    from libredwg.capture_native import capture_native
    from verify_libredwg import Compare, handle
    capture(bin_dir,input_dir,output)
    capture_native(bin_dir/"dev79-native.exe",input_dir,output)
    verifier=Compare()
    source="Independent source DXF via ezdxf"
    for name in fixtures:
        f=output/name
        cli=load(f.with_suffix(f.suffix+".status.json"))
        native=load(f.with_suffix(f.suffix+".native.json"))
        dump=load(f.with_suffix(f.suffix+".candidate.json")) if cli["parsed"] else {}
        ok=native.get("readerCode",99999)<128
        if "invalid" in name:
            verifier.row(name,"Error isolation","Reader rejects invalid file",PASS if not ok and cli["code"]==1 else FAIL,
                         "Deliberately invalid fixture",f"CLI exit {cli['code']}, C API {native.get('readerCode')}")
            continue
        verifier.row(name,"Reader","Native API accepts file",PASS if ok else FAIL,"Fixture input")
        verifier.row(name,"Reader","CLI produces readable JSON",PASS if cli["parsed"] else FAIL,"Fixture input")
        typed=native.get("entities",[])
        if name=="06-transform-binary.dxf" and ok:
            try:
                load(f.with_suffix(f.suffix+".native-dump.json"))
                valid=True
            except (OSError,ValueError):
                valid=False
            verifier.row(name,"Reader","Native JSON export has valid syntax",PASS if valid else FAIL,"JSON syntax",
                         f"Export return code {native.get('writeCode')}")
            verifier.row(name,"Raw inventory","Full binary DXF inventory",OPEN,source,"No valid candidate JSON export")
            dump={"FILEHEADER":{"version":native["version"]},"HEADER":{"INSUNITS":native["units"]},"OBJECTS":[]}
        elif not dump:
            continue
        elif name.endswith(".dxf"):
            verifier.reader(name,dump,typed,ezdxf.readfile(input_dir/name),source)
        if name in oracle:
            verifier.analytic(name,dump,typed,oracle[name])
        if name=="05-proxy.dxf":
            notes=cli["notes"]+native.get("stderr","")
            reported="ACAD_PROXY_ENTITY" in notes and ("2F" in notes.upper() or "47" in notes)
            verifier.row(name,"Reader diagnostic","Proxy diagnostic with type and handle",PASS if reported else FAIL,
                         "ezdxf source object 2F")
        if name=="10-endpoints.dxf":
            by_handle={q["handle"]:q for q in typed}

            def endpoint(h,k):
                e=by_handle[h]
                return e["samples"][0 if k=="A" else -1] if "samples" in e else e["start" if k=="A" else "end"]

            for a,i,z,j,k,want in gaps:
                error=math.dist(endpoint(a,i),endpoint(z,j))
                verifier.row(name,"Endpoint distances",k,PASS if error==want else FAIL,
                             "Exactly representable reference distance",err=error,limit=want)
            cli_x=next(e["start"][0] for e in dump["OBJECTS"] if handle(e)=="30")
            verifier.num(name,"CLI precision","LINE 30 start X",1+2**-42,cli_x,source)
    return verifier.rows


def main(args):
    if args.output == ROOT or ROOT in args.output.parents:
        raise ValueError("Use a scratch directory outside the investigation for generated output.")
    args.output.mkdir(parents=True)
    input_dir,fixtures=prepare_inputs(args)
    oracle=load(PUBLIC/"oracle.json")
    gaps=load(PUBLIC/"endpoint-oracle.json")
    libraries=["ACadSharp"]
    ac=args.output/"acadsharp"
    p=subprocess.run(["dotnet",str(args.acadsharp),str(input_dir),str(ac),"--probes"],timeout=240)
    if p.returncode!=1:
        raise ValueError(f"Expected audit exit 1 because the suite contains invalid files, got {p.returncode}.")
    artifacts=[load(f) for f in ac.glob("cad-*.json")]
    if Counter(d["file"] for d in artifacts)!=Counter(fixtures):
        raise ValueError("ACadSharp did not produce exactly one result per input.")
    rows=acadsharp_results(ac,oracle,gaps)
    if args.rust_bin:
        libraries.extend(("acadrust","cadkit"))
        rows.extend(run_rust(args.rust_bin,input_dir,args.output,fixtures,oracle,gaps))
    if args.libredwg_bin:
        libraries.append("LibreDWG")
        rows.extend(run_libredwg(args.libredwg_bin,input_dir,args.output/"libredwg",fixtures,oracle,gaps))
    rows.sort(key=lambda r:tuple(r[key] for key in KEYS))
    write_rows(args.output/"checks.csv",rows)
    write_rows(args.output/"fixture-status.csv",rows,KEYS)
    for library in libraries:
        print(library,dict(Counter(r["status"] for r in rows if r["library"]==library)))
    with BASELINE.open(encoding="utf-8",newline="") as stream:
        compare_status(rows,list(csv.DictReader(stream)),libraries,fixtures)
    print("The pinned status matrix reproduced. Known library failures are still failures.")


if __name__=="__main__":
    parser=argparse.ArgumentParser(description=__doc__)
    for arg in ("acadsharp","output","fixtures","local-dwg","rust-bin","libredwg-bin"):
        options={"type":lambda p:Path(p).resolve()}
        if arg in ("acadsharp","output"): options["required"]=True
        if arg=="fixtures": options["default"]=PUBLIC
        parser.add_argument("--"+arg,**options)
    main(parser.parse_args())
