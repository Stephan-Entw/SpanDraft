"""Reconcile raw/control dependencies and public ACadSharp observations."""
from collections import Counter
from hashlib import sha256
from pathlib import Path
from runpy import run_path
import json
import sys

stage = Path(__file__).parent
records = run_path(str(stage / "check-architecture.py"))["dxf_records"]


def load(path):
    return json.loads(path.read_bytes())


def check_manifest(directory, captures, manifest, previous=None):
    for row in (stage / manifest).read_text(encoding="utf-8").splitlines():
        digest, name = row.split(maxsplit=1)
        assert sha256((directory / name).read_bytes()).hexdigest() == digest
        report = load(captures / (name + ".json"))
        assert report["Sha256"] == digest
        if previous is not None and name.split()[0] in {"B", "C1", "C2", "D2"}:
            assert load(previous / (name + ".json"))["Sha256"] == digest
        assert {o["Name"] for o in report["EventMembers"]} == {"Message", "NotificationType", "Exception"}
        assert all(not e["IsSubject"] and e["Sender"] in ("DxfReader", "DwgReader") for e in report["Events"])
        assert report["Failure"] is None


def path_to_filter(graph, insert):
    ext = graph[insert["Extension"]]
    filters = graph[ext["Entries"]["ACAD_FILTER"]]
    assert ext["Owner"] == insert["Handle"] and filters["Owner"] == ext["Handle"]
    target = graph[filters["Entries"]["SPATIAL"]]
    assert target["Owner"] == filters["Handle"]
    return target


def control(directories, encoding):
    root = load(directories / f"reader-root{encoding}.dxf.json")
    clip = load(directories / f"reader-clip{encoding}.dxf.json")
    root_loss = [e for e in root["Events"] if e["Type"] != "None"]
    assert root_loss == [e for e in clip["Events"] if e["Type"] != "None"] and root_loss
    assert root["IsolatedControl"] == clip["IsolatedControl"]
    assert clip["IsolatedControl"]["Status"] == "Verified"
    graph = {o["Handle"]: o for o in clip["Objects"]}
    insert = graph[0xF001]
    target = path_to_filter(graph, insert)
    assert insert["Filter"] is None and target["Type"] == "UnknownNonGraphicalObject"
    assert not target["References"]
    graph = {o["Handle"]: o for o in root["Objects"]}
    target = graph[graph[0x90]["Entries"]["DISPLAY_CONTROL"]]
    assert graph[0xF001]["Extension"] is None and target["Type"] == "UnknownNonGraphicalObject"
    print(root["Encoding"], "identical loss events, different dependency path; narrow ablation alone is unsafe")


def wire_control(work):
    for case in ("root", "clip", "known-clip"):
        expected = "XRECORD" if case == "known-clip" else "ACDBDETAILVIEWSTYLE"
        fixture = work / "controls" / f"reader-{case}.dxf"
        fields = {int(dict(fs)[5], 16): (kind.decode(), dict(fs)) for _, kind, fs in records(fixture)
                  if 5 in dict(fs)}
        kind, obj = fields[0xF004]
        assert kind == expected
        ref_kind, _ = fields[int(obj[340], 16)]
        assert ref_kind == ("STYLE" if case == "root" else "LINE")
        # LibreDWG can inspect the on-wire dictionary even though ACadSharp
        # fails earlier on these independently converted R2000 controls.
        dwg = load(work / f"{case}-dwg.json")
        objects = {o["handle"][-1]: o for o in dwg["OBJECTS"] if "handle" in o}
        assert objects[0xF004].get("dxfname", objects[0xF004].get("object")) == expected
        if case == "root":
            assert objects[0x90]["items"]["DISPLAY_CONTROL"][-1] == 0xF004
        else:
            assert objects[0xF002]["items"]["ACAD_FILTER"][-1] == 0xF003
            assert objects[0xF003]["items"]["SPATIAL"][-1] == 0xF004
        capture = load(work / "controls-reader" / f"reader-{case}.dwg.json")
        assert capture["Failure"] == "EndOfStreamException" and capture["ProductRead"] == "Failed"


if __name__ == "__main__":
    work, inventor, practical, previous = map(Path, sys.argv[1:])
    check_manifest(inventor, work / "inventor-reader", "INVENTOR-SHA256SUMS", previous)
    check_manifest(practical, work / "practical-reader", "ORIGINAL-SHA256SUMS")
    historic = load(work / "practical-reader/Zwei Viereckprofile.dwg.json")
    assert historic["ProductRead"] == "Partial" and len(historic["Events"]) == 1
    assert load(work / "controls-reader/07-oda-transform-2018.dwg.json")["Failure"] is None
    for path in (work / "inventor-reader").glob("A *.json"):
        original = load(path)
        graph = {o["Handle"]: o for o in original["Objects"]}
        for handle in (0x69, 0x6B):
            unknown = graph[handle]
            assert unknown["Type"] == "UnknownNonGraphicalObject"
            assert handle in graph[unknown["Owner"]]["Entries"].values()
        if original["Encoding"] == "ASCII DXF":
            binary = load(work / "controls-reader/inventor-A-binary.dxf.json")
            assert binary["Encoding"] == "binary DXF" and binary["ProductRead"] == original["ProductRead"]
            assert Counter(e["Type"] for e in binary["Events"]) == Counter(e["Type"] for e in original["Events"])
            assert {(o["Handle"], o["ObjectName"], o["Owner"]) for o in binary["Objects"]
                    if o["Type"] == "UnknownNonGraphicalObject"} == {
                        (o["Handle"], o["ObjectName"], o["Owner"]) for o in original["Objects"]
                        if o["Type"] == "UnknownNonGraphicalObject"}
    assert load(work / "controls-reader/practice-rectangle-binary.dxf.json")["ProductRead"] == "Complete"
    for encoding in ("", "-binary"):
        control(work / "controls-reader", encoding)
        known = load(work / "controls-reader" / f"reader-known-clip{encoding}.dxf.json")
        graph = {o["Handle"]: o for o in known["Objects"]}
        obj = path_to_filter(graph, graph[0xF001])
        assert obj["Type"] == "XRecord" and graph[obj["References"][0]["Target"]]["Type"] == "Line"
        assert known["ProductRead"] == "Complete" and known["IsolatedControl"]["Status"] == "Verified"
        assert not known["Events"]
    wire_control(work)
    print("Known wrong-type DXF filter survives without a notice; adapter incorrectly sees no clip.")
    print("Independent DWG conversions preserve the test dictionary slots but fail in ACadSharp.")
    print("All 23 originals verified against the manifests.")
