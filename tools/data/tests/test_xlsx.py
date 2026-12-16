import io
import sys
import unittest
import zipfile
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from _xlsx import column_index, read_records, read_rows  # noqa: E402

MAIN = "http://schemas.openxmlformats.org/spreadsheetml/2006/main"
REL = "http://schemas.openxmlformats.org/officeDocument/2006/relationships"


def make_xlsx(sheet_rows_xml: str, shared: list[str]) -> io.BytesIO:
    """A minimal workbook: one sheet (stored as sheet7.xml to prove the reader follows the relationship)."""
    buf = io.BytesIO()
    with zipfile.ZipFile(buf, "w") as z:
        z.writestr("xl/workbook.xml",
                   f'<workbook xmlns="{MAIN}" xmlns:r="{REL}"><sheets><sheet name="Data" sheetId="1" r:id="rId9"/></sheets></workbook>')
        z.writestr("xl/_rels/workbook.xml.rels",
                   '<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">'
                   '<Relationship Id="rId9" Type="worksheet" Target="worksheets/sheet7.xml"/></Relationships>')
        sis = "".join(f"<si><t>{s}</t></si>" for s in shared)
        z.writestr("xl/sharedStrings.xml", f'<sst xmlns="{MAIN}">{sis}</sst>')
        z.writestr("xl/worksheets/sheet7.xml", f'<worksheet xmlns="{MAIN}"><sheetData>{sheet_rows_xml}</sheetData></worksheet>')
    buf.seek(0)
    return buf


class XlsxTests(unittest.TestCase):
    def test_column_index(self):
        self.assertEqual([column_index(r) for r in ("A1", "Z9", "AA3", "AF10")], [0, 25, 26, 31])

    def test_sparse_rows_shared_inline_and_numbers(self):
        rows = (
            '<row r="1"><c r="A1" t="s"><v>0</v></c><c r="B1" t="s"><v>1</v></c><c r="C1" t="s"><v>2</v></c></row>'
            '<row r="2"><c r="A2" t="s"><v>3</v></c><c r="C2"><v>25.74</v></c></row>'  # B2 omitted: empty cell
            '<row r="3"><c r="A3" t="inlineStr"><is><t>inline</t></is></c><c r="B3" t="s"><v>4</v></c></row>'
        )
        book = make_xlsx(rows, ["AREA", "OCC_CODE", "H_MEDIAN", "10180", "**"])
        self.assertEqual(list(read_rows(book)), [["AREA", "OCC_CODE", "H_MEDIAN"], ["10180", "", "25.74"], ["inline", "**"]])
        book.seek(0)
        self.assertEqual(list(read_records(book))[1], {"AREA": "inline", "OCC_CODE": "**", "H_MEDIAN": ""})


if __name__ == "__main__":
    unittest.main()
