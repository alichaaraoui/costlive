"""Fetch NC State Construction Office contract awards into data/bronze/nc_sco_awards/ (spec 10 §4).

Usage: python3 tools/data/fetch_nc_sco_awards.py [--from 2018] [--to 2026] [--type C]
--type C = construction contracts, D = design contracts.
The report is an ASP.NET form: load it, post back its hidden fields with the year, read gvGrid_data.
"""

import argparse
import html
import http.cookiejar
import json
import re
import urllib.parse
import urllib.request
from datetime import date

from _bronze import http as fetch, write_bronze

REPORT = "https://www.interscope.nc.gov/Interscope/Reports/MonthlyContractsAwarded.aspx"
FIELDS = ["agency", "project_title", "sco_file", "sco_oversight", "contract_type",
          "contractor", "contract_amount", "award_date"]


def hidden_fields(page: str) -> dict:
    """All hidden inputs of the form, which ASP.NET needs back on the post."""
    fields = {}
    for match in re.finditer(r'<input type="hidden" name="([^"]+)"([^>]*)>', page):
        value = re.search(r'value="([^"]*)"', match.group(2))
        fields[match.group(1)] = html.unescape(value.group(1)) if value else ""
    return fields


def parse_grid(page: str) -> list[dict]:
    """Turn the gvGrid_data JavaScript array into records."""
    match = re.search(r'name="gvGrid_data" value="([^"]*)"', page)
    if not match:
        return []
    text = html.unescape(match.group(1))
    records = []
    for row in re.findall(r"\[,,,(.*?)\](?=,\[|\]$)", text):
        cells = re.findall(r"'((?:[^'\\]|\\.)*)'|([-\d.]+)", row)
        values = [quoted if quoted or not number else number for quoted, number in cells]
        if len(values) != len(FIELDS):
            continue
        record = dict(zip(FIELDS, (v.strip() for v in values)))
        record["contract_amount"] = float(record["contract_amount"])
        records.append(record)
    return records


def fetch_year(opener, report_type: str, year: int) -> list[dict]:
    """Post the form for one report type and calendar year and return its rows."""
    page = fetch(REPORT, opener=opener).decode("utf-8", "ignore")
    form = hidden_fields(page)
    form.update(ddlReportType=report_type, ddlFiscalYear=str(year), btnSearch="Search")
    result = fetch(REPORT, urllib.parse.urlencode(form).encode(), opener=opener).decode("utf-8", "ignore")
    return parse_grid(result)


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--from", dest="first", type=int, default=2018)
    parser.add_argument("--to", dest="last", type=int, default=date.today().year)
    parser.add_argument("--type", choices=["C", "D"], default="C")
    args = parser.parse_args()

    opener = urllib.request.build_opener(urllib.request.HTTPCookieProcessor(http.cookiejar.CookieJar()))
    for year in range(args.first, args.last + 1):
        records = fetch_year(opener, args.type, year)
        payload = json.dumps(records, indent=1).encode()
        request = {"url": REPORT, "ddlReportType": args.type, "ddlFiscalYear": year}
        path = write_bronze("nc_sco_awards", f"{args.type}_{year}.json", payload, request, len(records))
        total = sum(r["contract_amount"] for r in records)
        print(f"{path.name}: {len(records)} contracts, ${total:,.0f}")


if __name__ == "__main__":
    main()
