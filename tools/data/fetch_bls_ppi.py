"""Fetch BLS Producer Price Index series into data/bronze/bls_ppi/ (spec 10 §3).

Usage: python3 tools/data/fetch_bls_ppi.py [--start 2015] [--end 2026]
Uses the free v2 key in BLS_API_KEY when set (20 years per query), otherwise v1 (10 years).
"""

import argparse
import json
import os
from datetime import date

from _bronze import http, write_bronze

API = "https://api.bls.gov/publicAPI/v2/timeseries/data/"

SERIES = {
    "WPUIP2312301": "Inputs to other nonresidential construction, goods",
    "PCU236211236211": "New industrial building construction",
    "PCU236221236221": "New warehouse building construction",
    "PCU236222236222": "New school building construction",
    "PCU236223236223": "New office building construction",
    "PCU236224236224": "New health care building construction",
    "WPU1017": "Steel mill products",
    "WPU1333": "Ready-mix concrete",
    "WPU081": "Lumber",
    "WPU1371": "Gypsum products",
}


def year_windows(start: int, end: int, span: int):
    """Split [start, end] into windows the API accepts (span years each)."""
    year = start
    while year <= end:
        yield year, min(year + span - 1, end)
        year += span


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--start", type=int, default=2015)
    parser.add_argument("--end", type=int, default=date.today().year)
    args = parser.parse_args()

    key = os.environ.get("BLS_API_KEY")
    span = 20 if key else 10

    for first, last in year_windows(args.start, args.end, span):
        body = {"seriesid": list(SERIES), "startyear": str(first), "endyear": str(last)}
        if key:
            body["registrationkey"] = key
        raw = http(API, json.dumps(body).encode(), {"Content-Type": "application/json"})
        result = json.loads(raw)
        if result.get("status") != "REQUEST_SUCCEEDED":
            raise SystemExit(f"BLS refused {first}-{last}: {result.get('message')}")

        series = result["Results"]["series"]
        rows = sum(len(s["data"]) for s in series)
        missing = [s["seriesID"] for s in series if not s["data"]]
        name = f"{date.today().isoformat()}_{first}-{last}.json"
        request = {k: v for k, v in body.items() if k != "registrationkey"}
        path = write_bronze("bls_ppi", name, raw, request, rows)
        print(f"{path.relative_to(path.parents[3])}: {len(series)} series, {rows} monthly values"
              + (f", empty: {missing}" if missing else ""))


if __name__ == "__main__":
    main()
