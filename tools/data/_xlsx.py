"""Minimal streaming .xlsx reader, standard library only (spec 12 §11).

Reads the first worksheet of a workbook as rows of strings. Empty cells come back as "". Enough for
government bulk files (BLS OEWS); not a general spreadsheet library.
"""

import re
import xml.etree.ElementTree as ET
import zipfile
from typing import IO, Iterator

NS = "{http://schemas.openxmlformats.org/spreadsheetml/2006/main}"
REL_NS = "{http://schemas.openxmlformats.org/officeDocument/2006/relationships}"
PKG_REL_NS = "{http://schemas.openxmlformats.org/package/2006/relationships}"
_COLUMN = re.compile(r"[A-Z]+")


def column_index(cell_ref: str) -> int:
    """Zero-based column of a cell reference: A1 → 0, Z9 → 25, AA3 → 26."""
    letters = _COLUMN.match(cell_ref)
    if letters is None:
        raise ValueError(f"bad cell reference {cell_ref!r}")
    index = 0
    for ch in letters.group(0):
        index = index * 26 + (ord(ch) - ord("A") + 1)
    return index - 1


def _shared_strings(book: zipfile.ZipFile) -> list[str]:
    if "xl/sharedStrings.xml" not in book.namelist():
        return []
    strings = []
    for _, el in ET.iterparse(book.open("xl/sharedStrings.xml")):
        if el.tag == NS + "si":
            strings.append("".join(t.text or "" for t in el.iter(NS + "t")))
            el.clear()
    return strings


def _first_sheet_path(book: zipfile.ZipFile) -> str:
    workbook = ET.parse(book.open("xl/workbook.xml")).getroot()
    first = workbook.find(f"{NS}sheets/{NS}sheet")
    if first is None:
        raise ValueError("workbook has no sheets")
    rel_id = first.get(REL_NS + "id")
    rels = ET.parse(book.open("xl/_rels/workbook.xml.rels")).getroot()
    for rel in rels.iter(PKG_REL_NS + "Relationship"):
        if rel.get("Id") == rel_id:
            target = rel.get("Target", "")
            return target.lstrip("/") if target.startswith("/") else "xl/" + target
    raise ValueError(f"sheet relationship {rel_id} not found")


def _cell_text(cell: ET.Element, shared: list[str]) -> str:
    kind = cell.get("t")
    if kind == "inlineStr":
        return "".join(t.text or "" for t in cell.iter(NS + "t"))
    value = cell.find(NS + "v")
    if value is None or value.text is None:
        return ""
    return shared[int(value.text)] if kind == "s" else value.text


def read_rows(source: str | IO[bytes]) -> Iterator[list[str]]:
    """Yields each row of the first worksheet as a list of strings, placing cells by their column letter."""
    with zipfile.ZipFile(source) as book:
        shared = _shared_strings(book)
        sheet = _first_sheet_path(book)
        for _, el in ET.iterparse(book.open(sheet)):
            if el.tag != NS + "row":
                continue
            row: list[str] = []
            for cell in el.findall(NS + "c"):
                ref = cell.get("r")
                col = column_index(ref) if ref else len(row)
                while len(row) < col:
                    row.append("")
                row.append(_cell_text(cell, shared))
            yield row
            el.clear()


def read_records(source: str | IO[bytes]) -> Iterator[dict[str, str]]:
    """Yields rows of the first worksheet as dicts keyed by the header row."""
    rows = read_rows(source)
    header = next(rows, None)
    if header is None:
        return
    for row in rows:
        yield {name: (row[i] if i < len(row) else "") for i, name in enumerate(header)}
