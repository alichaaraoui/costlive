"""Fetch FRED series as CSV (no key) into data/bronze/fred/ (spec 10 S12, spec 12 §10).

Usage: python3 tools/data/fetch_fred.py [--series TLNRESCONS WPU0811 ...]
Only the series listed in spec 12 §10 are fetched by default: US government data plus the mortgage rate.
"""

import argparse
from datetime import date

from _bronze import http, write_bronze

URL = "https://fred.stlouisfed.org/graph/fredgraph.csv?id={}"

SERIES = {
    "TLNRESCONS": "Total nonresidential construction spending (Census)",
    "PNRESCONS": "Private nonresidential construction spending (Census)",
    "WPUIP2312301": "PPI inputs to other nonresidential construction, goods (BLS)",
    "WPU0811": "PPI lumber (BLS)",
    "WPU1017": "PPI steel mill products (BLS)",
    "PCU327320327320": "PPI ready-mix concrete manufacturing (BLS)",
    "WPU112": "PPI construction machinery and equipment (BLS)",
    "MORTGAGE30US": "30-year fixed mortgage rate (Freddie Mac); forecasting input only",
}


def count_rows(csv_bytes: bytes, series_id: str) -> int:
    """Data rows in a FRED CSV; raises when the header isn't the expected one (FRED answered with an error page)."""
    lines = csv_bytes.decode("utf-8").strip().splitlines()
    if not lines or lines[0].strip() != f"observation_date,{series_id}":
        raise ValueError(f"unexpected FRED response for {series_id}: {lines[0][:80] if lines else 'empty'}")
    return len(lines) - 1


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--series", nargs="*", default=list(SERIES))
    args = parser.parse_args()

    today = date.today().isoformat()
    for series_id in args.series:
        url = URL.format(series_id)
        payload = http(url)
        rows = count_rows(payload, series_id)
        path = write_bronze("fred", f"{today}_{series_id}.csv", payload, {"url": url}, rows)
        print(f"{path.relative_to(path.parents[3])}: {rows} values")


if __name__ == "__main__":
    main()
