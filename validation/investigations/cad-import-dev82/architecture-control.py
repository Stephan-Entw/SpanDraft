"""Write independent ASCII DXF geometry using group codes and the standard library."""
from pathlib import Path
import sys


def write(path, case):
    pairs = []

    def add(*values):
        pairs.extend(zip(values[::2], values[1::2], strict=True))

    def point(code, x, y, z=0):
        add(code, x, code + 10, y, code + 20, z)

    def entity(kind, subclass, layer):
        add(0, kind, 5, f"{0x100 + len(pairs):X}", 330, "20",
            100, "AcDbEntity", 8, layer, 100, subclass)

    def ring(layer, corners):
        for start, end in zip(corners, corners[1:] + corners[:1]):
            entity("LINE", "AcDbLine", layer)
            point(10, *start)
            point(11, *end)

    add(0, "SECTION", 2, "HEADER", 9, "$ACADVER", 1, "AC1015",
        9, "$INSUNITS", 70, 4, 0, "ENDSEC", 0, "SECTION", 2, "TABLES")
    add(0, "TABLE", 2, "BLOCK_RECORD", 5, "1", 100, "AcDbSymbolTable", 70, 2)
    for handle, name in (("20", "*Model_Space"), ("21", "*Paper_Space")):
        add(0, "BLOCK_RECORD", 5, handle, 330, "1", 100, "AcDbSymbolTableRecord",
            100, "AcDbBlockTableRecord", 2, name)
    layers = ("0", "OUTER", "HOLE", "REMOTE", "ELEVATED", "PATTERN", "FAR", "LABEL", "TANGENT")
    add(0, "ENDTAB", 0, "TABLE", 2, "LAYER", 5, "2", 100, "AcDbSymbolTable", 70, len(layers))
    for i, layer in enumerate(layers):
        add(0, "LAYER", 5, f"{0x30 + i:X}", 330, "2", 100, "AcDbSymbolTableRecord",
            100, "AcDbLayerTableRecord", 2, layer, 70, 0, 62, 7, 6, "Continuous")
    add(0, "ENDTAB", 0, "TABLE", 2, "LTYPE", 5, "3", 100, "AcDbSymbolTable", 70, 1)
    add(0, "LTYPE", 5, "40", 330, "3", 100, "AcDbSymbolTableRecord",
        100, "AcDbLinetypeTableRecord", 2, "Continuous", 70, 0, 3, "", 72, 65, 73, 0, 40, 0)
    add(0, "ENDTAB", 0, "TABLE", 2, "STYLE", 5, "4", 100, "AcDbSymbolTable", 70, 1)
    add(0, "STYLE", 5, "50", 330, "4", 100, "AcDbSymbolTableRecord",
        100, "AcDbTextStyleTableRecord", 2, "Standard", 70, 0, 40, 0, 41, 1, 50, 0, 71, 0, 42, 2.5, 3, "txt", 4, "")
    add(0, "ENDTAB")
    for i, table in enumerate(("UCS", "VIEW", "DIMSTYLE", "VPORT", "APPID")):
        add(0, "TABLE", 2, table, 5, f"{0x80 + i:X}", 100, "AcDbSymbolTable", 70, 0, 0, "ENDTAB")
    add(0, "ENDSEC", 0, "SECTION", 2, "BLOCKS")
    for index, name in enumerate(("*Model_Space", "*Paper_Space")):
        add(0, "BLOCK", 5, f"{0x60 + 2 * index:X}", 330, str(20 + index), 100, "AcDbEntity",
            8, "0", 100, "AcDbBlockBegin", 2, name, 70, 0)
        point(10, 0, 0)
        add(3, name, 1, "", 0, "ENDBLK", 5, f"{0x61 + 2 * index:X}", 330, str(20 + index),
            100, "AcDbEntity", 8, "0", 100, "AcDbBlockEnd")
    add(0, "ENDSEC", 0, "SECTION", 2, "ENTITIES")
    if case in ("all", "rectangle", "gap"):
        corners = [(0, 0), (60, 0), (60, 40), (0, 40)]
        if case == "gap":
            for start, end in zip(corners, corners[1:] + [(0, 0.0005)]):
                entity("LINE", "AcDbLine", "OUTER")
                point(10, *start)
                point(11, *end)
        else:
            ring("OUTER", corners)
    if case == "all":
        ring("HOLE", [(10, 10), (20, 10), (20, 20), (10, 20)])
        ring("REMOTE", [(100, 0), (120, 20), (100, 20), (120, 0)])
        ring("ELEVATED", [(100, 0, 5), (120, 0, 5), (120, 20, 5), (100, 20, 5)])
        for layer, offset in (("PATTERN", 0), ("FAR", 100)):
            entity("SOLID", "AcDbTrace", layer)
            for code, (x, y) in enumerate([(12, 12), (18, 12), (15, 18), (15, 18)], 10):
                point(code, x + offset, y)
        entity("TEXT", "AcDbText", "LABEL")
        point(10, 14, 14)
        add(40, 2.5, 1, "example", 7, "Standard", 100, "AcDbText", 73, 0)
    if case in ("all", "tangent"):
        ring("TANGENT", [(-18, 13), (30, -5), (24, -21), (-24, -3)])
        entity("ELLIPSE", "AcDbEllipse", "TANGENT")
        point(10, 0, 0)
        point(11, 10, 0)
        add(40, 0.5, 41, 0, 42, "6.283185307179586")
    add(0, "ENDSEC", 0, "SECTION", 2, "OBJECTS")
    add(0, "DICTIONARY", 5, "90", 330, 0, 100, "AcDbDictionary", 281, 1)
    add(0, "ENDSEC", 0, "EOF")
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text("".join(f"{code}\n{value}\n" for code, value in pairs), encoding="ascii")


if __name__ == "__main__":
    output = Path(sys.argv[1])
    write(output / "architecture-control.dxf", "all")
    for case in ("rectangle", "gap", "tangent"):
        write(output / f"architecture-{case}.dxf", case)
