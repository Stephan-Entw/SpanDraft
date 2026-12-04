"""Author a same-class dependency control and transcode modern ASCII DXF locally."""
from pathlib import Path
from struct import pack
import sys


def pairs(path):
    lines = path.read_bytes().split(b"\n")
    if not lines[-1]:
        lines.pop()
    return list(zip(map(int, lines[::2]), (v.rstrip(b"\r") for v in lines[1::2]), strict=True))


def binary(records, path):
    out = bytearray(b"AutoCAD Binary DXF\r\n\x1a\x00")
    for code, value in records:
        out += pack("<H", code)
        if 310 <= code < 320 or code == 1004:
            data = bytes.fromhex(value.decode("ascii"))
            out += pack("<B", len(data)) + data
        elif 290 <= code <= 299:
            out += pack("<B", int(value))
        elif 160 <= code < 170:
            out += pack("<q", int(value))
        elif 90 <= code < 100 or 420 <= code < 460 or code == 1071:
            out += pack("<i", int(value))
        elif (60 <= code < 80 or 170 <= code < 180 or 270 <= code < 290
              or 370 <= code < 390 or 400 <= code < 410 or 1060 <= code <= 1070):
            out += pack("<h", int(value))
        elif 10 <= code < 60 or 110 <= code < 150 or 210 <= code < 240 or 460 <= code < 470 or 1010 <= code < 1060:
            out += pack("<d", float(value))
        else:
            out += value.rstrip() + b"\x00"
    path.write_bytes(out)


def control(seed, selected, known_object=False):
    text = seed.read_text(encoding="ascii")

    def fields(*args):
        return "".join(f"{value}\n" for value in args)

    text = text.replace(fields(9, "$INSUNITS", 70, 4), fields(9, "$INSUNITS", 70, 4, 9, "$DIMTXT", 40, 2.5))
    klass = fields(0, "SECTION", 2, "CLASSES", 0, "CLASS", 1, "ACDBDETAILVIEWSTYLE",
                   2, "AcDbDetailViewStyle", 3, "ObjectDBX Classes", 90, 0, 280, 0, 281, 0, 0, "ENDSEC")
    if not known_object:
        text = text.replace(fields(0, "SECTION", 2, "TABLES"), klass + fields(0, "SECTION", 2, "TABLES"))
    text = text.replace(fields(70, 2, 0, "BLOCK_RECORD"), fields(70, 3, 0, "BLOCK_RECORD"), 1)
    record = fields(0, "BLOCK_RECORD", 5, "23", 330, 1, 100, "AcDbSymbolTableRecord",
                    100, "AcDbBlockTableRecord", 2, "SELECTED")
    text = text.replace(fields(0, "ENDTAB", 0, "TABLE", 2, "LAYER"),
                        record + fields(0, "ENDTAB", 0, "TABLE", 2, "LAYER"))
    block = fields(0, "BLOCK", 5, "70", 330, 23, 100, "AcDbEntity", 8, 0, 100, "AcDbBlockBegin",
                   2, "SELECTED", 70, 0, 10, 0, 20, 0, 30, 0, 3, "SELECTED", 1, "")
    before, _, after = text.partition(fields(0, "SECTION", 2, "ENTITIES"))
    lines, _, objects = after.partition(fields(0, "ENDSEC", 0, "SECTION", 2, "OBJECTS"))
    lines = lines.replace(fields(330, 20), fields(330, 23))
    line_handle = lines.splitlines()[3]
    insert = fields(0, "INSERT", 5, "F001", 330, 20)
    if selected:
        insert += fields(102, "{ACAD_XDICTIONARY", 360, "F002", 102, "}")
    insert += fields(100, "AcDbEntity", 8, 0, 100, "AcDbBlockReference", 2, "SELECTED", 10, 0, 20, 0, 30, 0)
    outfile = before.removesuffix(fields(0, "ENDSEC")) + block + lines
    outfile += fields(0, "ENDBLK", 5, "71", 330, 23, 100, "AcDbEntity", 8, 0, 100, "AcDbBlockEnd")
    outfile += fields(0, "ENDSEC", 0, "SECTION", 2, "ENTITIES") + insert
    outfile += fields(0, "ENDSEC", 0, "SECTION", 2, "OBJECTS")
    outfile += objects.removesuffix(fields(0, "ENDSEC", 0, "EOF"))
    if selected:
        outfile += fields(0, "DICTIONARY", 5, "F002", 330, "F001", 100, "AcDbDictionary", 281, 1,
                          3, "ACAD_FILTER", 360, "F003")
        outfile += fields(0, "DICTIONARY", 5, "F003", 330, "F002", 100, "AcDbDictionary", 281, 1,
                          3, "SPATIAL", 360, "F004")
    else:
        outfile += fields(3, "DISPLAY_CONTROL", 350, "F004")
    if known_object:
        outfile += fields(0, "XRECORD", 5, "F004", 330, "F003", 100, "AcDbXrecord", 280, 1, 340, line_handle)
    else:
        outfile += fields(0, "ACDBDETAILVIEWSTYLE", 5, "F004", 330, "F003" if selected else "90",
                          100, "AcDbModelDocViewStyle", 100, "AcDbDetailViewStyle", 340, line_handle if selected else "50")
    return outfile + fields(0, "ENDSEC", 0, "EOF")


if __name__ == "__main__":
    seed, output, inventor, practical = map(Path, sys.argv[1:])
    output.mkdir(parents=True, exist_ok=True)
    for selected in (False, True):
        suffix = "clip" if selected else "root"
        path = output / f"reader-{suffix}.dxf"
        path.write_text(control(seed, selected), encoding="ascii", newline="\n")
        binary(pairs(path), output / f"reader-{suffix}-binary.dxf")
    known = output / "reader-known-clip.dxf"
    known.write_text(control(seed, True, known_object=True), encoding="ascii", newline="\n")
    binary(pairs(known), output / "reader-known-clip-binary.dxf")
    binary(pairs(next(inventor.glob("A *.dxf"))), output / "inventor-A-binary.dxf")
    binary(pairs(practical / "Zwei Viereckprofile.dxf"), output / "practice-rectangle-binary.dxf")
