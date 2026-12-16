"""Fetch BLS Employment Cost Index series for construction into data/bronze/bls_eci/ (spec 10 S11, spec 12 §4.1).

Usage: python3 tools/data/fetch_bls_eci.py [--start 2015] [--end 2026]
Uses the free v2 key in BLS_API_KEY when set (20 years per query), otherwise v1 (10 years).
"""

import argparse
import json
import os
from datetime import date

from _bronze import http, write_bronze
from fetch_bls_ppi import API, year_windows

SERIES = {
    "CIU2012300000000I": "ECI total compensation, private industry, construction (index, quarterly)",
    "CIU2022300000000I": "ECI wages and salaries, private industry, construction (index, quarterly)",
}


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
        path = write_bronze("bls_eci", name, raw, request, rows)
        print(f"{path.relative_to(path.parents[3])}: {len(series)} series, {rows} quarterly values"
              + (f", empty: {missing}" if missing else ""))


if __name__ == "__main__":
    main()
