"""Fetch BLS OEWS wage files (national + metro) into data/bronze/bls_oews/ (spec 10 S10, spec 12 §5.2).

Usage: python3 tools/data/fetch_bls_oews.py [--year 2025]
Downloads oesm<yy>nat.zip and oesm<yy>ma.zip as-is (Bronze is never edited). Rows are counted by
build_labor_location_factors.py, so the manifest records rows = 0 for these archives.
"""

import argparse
from datetime import date

from _bronze import http, write_bronze

BASE = "https://www.bls.gov/oes/special-requests/"


def archive_names(year: int) -> list[str]:
    """The two OEWS archives for a May reference year: national and metropolitan areas."""
    yy = f"{year % 100:02d}"
    return [f"oesm{yy}nat.zip", f"oesm{yy}ma.zip"]


def main() -> None:
    parser = argparse.ArgumentParser()
    # OEWS May data is published the following spring.
    parser.add_argument("--year", type=int, default=date.today().year - 1)
    args = parser.parse_args()

    for name in archive_names(args.year):
        url = BASE + name
        payload = http(url)
        if not payload.startswith(b"PK"):
            raise SystemExit(f"{url} did not return a zip archive (BLS may not have published {args.year} yet)")
        path = write_bronze("bls_oews", name, payload, {"url": url, "year": args.year}, rows=0)
        print(f"{path.relative_to(path.parents[3])}: {len(payload) / 1e6:.1f} MB")


if __name__ == "__main__":
    main()
