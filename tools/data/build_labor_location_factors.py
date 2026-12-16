"""Build labor location factors per metro from BLS OEWS Bronze files (spec 12 §5.2).

Usage: python3 tools/data/build_labor_location_factors.py [--year 2025]
Reads data/bronze/bls_oews/oesm<yy>nat.zip and oesm<yy>ma.zip (run fetch_bls_oews.py first) and writes
data/silver/labor_location_factors/<year>.csv. No network.
"""

import argparse
import csv
import zipfile
from dataclasses import dataclass
from datetime import date
from decimal import ROUND_HALF_UP, Decimal
from pathlib import Path
from typing import Iterable

from _bronze import BRONZE, REPO
from _xlsx import read_records

SILVER = REPO / "data" / "silver" / "labor_location_factors"

# Spec 12 §5.2, 2018 SOC codes.
TRADES = {
    "47-1011": "First-line supervisors of construction trades",
    "47-2021": "Brickmasons and blockmasons",
    "47-2031": "Carpenters",
    "47-2044": "Tile and stone setters",
    "47-2051": "Cement masons and concrete finishers",
    "47-2061": "Construction laborers",
    "47-2073": "Operating engineers and other construction equipment operators",
    "47-2081": "Drywall and ceiling tile installers",
    "47-2111": "Electricians",
    "47-2121": "Glaziers",
    "47-2141": "Painters, construction and maintenance",
    "47-2152": "Plumbers, pipefitters and steamfitters",
    "47-2181": "Roofers",
    "47-2211": "Sheet metal workers",
    "47-2221": "Structural iron and steel workers",
    "49-9021": "Heating, air conditioning and refrigeration mechanics and installers",
}

MIN_COVERAGE = Decimal("0.60")
MISSING = {"", "*", "**", "#", "~"}


def parse_number(text: str) -> Decimal | None:
    """An OEWS cell as a number; None for suppressed, top-coded (#) or empty values."""
    value = (text or "").strip().replace(",", "")
    if value in MISSING:
        return None
    try:
        return Decimal(value)
    except ArithmeticError:
        return None


def round_to(value: Decimal, places: int) -> Decimal:
    return value.quantize(Decimal(1).scaleb(-places), rounding=ROUND_HALF_UP)


@dataclass(frozen=True)
class TradeWage:
    soc: str
    employment: Decimal | None
    median_hourly: Decimal | None


@dataclass(frozen=True)
class Metro:
    cbsa: str
    title: str
    state: str
    trades: dict[str, TradeWage]


@dataclass(frozen=True)
class Factor:
    cbsa: str
    title: str
    state: str
    factor: Decimal
    basis: str
    coverage: Decimal
    trades_used: int
    weight: Decimal  # for the state fallback mean


def trade_rows(records: Iterable[dict[str, str]]) -> Iterable[dict[str, str]]:
    """Cross-industry, detailed rows for the spec's trades."""
    for r in records:
        if r.get("OCC_CODE") not in TRADES:
            continue
        if r.get("O_GROUP", "detailed") != "detailed":
            continue
        if r.get("NAICS", "000000") != "000000":
            continue
        yield r


def national_wages(records: Iterable[dict[str, str]]) -> dict[str, TradeWage]:
    return {
        r["OCC_CODE"]: TradeWage(r["OCC_CODE"], parse_number(r.get("TOT_EMP", "")), parse_number(r.get("H_MEDIAN", "")))
        for r in trade_rows(records)
    }


def metros(records: Iterable[dict[str, str]]) -> dict[str, Metro]:
    found: dict[str, Metro] = {}
    for r in trade_rows(records):
        cbsa = r["AREA"]
        metro = found.get(cbsa)
        if metro is None:
            metro = Metro(cbsa, r.get("AREA_TITLE", ""), r.get("PRIM_STATE", ""), {})
            found[cbsa] = metro
        metro.trades[r["OCC_CODE"]] = TradeWage(r["OCC_CODE"], parse_number(r.get("TOT_EMP", "")), parse_number(r.get("H_MEDIAN", "")))
    return found


def metro_factor(metro: Metro, national: dict[str, TradeWage]) -> tuple[Decimal | None, Decimal, int, Decimal]:
    """Spec 12 §5.2 steps 2-5 for one metro: (factor or None when coverage is too low, coverage, trades used, state weight)."""
    weights = {soc: w.employment for soc, w in national.items() if w.employment and w.median_hourly}
    total_weight = sum(weights.values(), Decimal(0))
    if total_weight == 0:
        raise ValueError("national file has no usable trade wages")

    weighted_ratio = Decimal(0)
    present_weight = Decimal(0)
    state_weight = Decimal(0)
    used = 0
    for soc, weight in weights.items():
        local = metro.trades.get(soc)
        if local is None or local.median_hourly is None:
            continue
        weighted_ratio += weight * (local.median_hourly / national[soc].median_hourly)
        present_weight += weight
        state_weight += local.employment or Decimal(0)
        used += 1

    coverage = round_to(present_weight / total_weight, 3)
    if present_weight == 0 or present_weight / total_weight < MIN_COVERAGE:
        return None, coverage, used, state_weight
    return round_to(weighted_ratio / present_weight, 4), coverage, used, state_weight


def build_factors(metro_records: Iterable[dict[str, str]], national_records: Iterable[dict[str, str]]) -> list[Factor]:
    """All metros with their factor and basis (metro, state fallback, national fallback), sorted by CBSA."""
    national = national_wages(national_records)
    computed: list[tuple[Metro, Decimal | None, Decimal, int, Decimal]] = []
    for metro in metros(metro_records).values():
        factor, coverage, used, weight = metro_factor(metro, national)
        computed.append((metro, factor, coverage, used, weight))

    by_state: dict[str, list[tuple[Decimal, Decimal]]] = {}
    for metro, factor, _, _, weight in computed:
        if factor is not None and weight > 0:
            by_state.setdefault(metro.state, []).append((factor, weight))
    state_factor = {
        state: round_to(sum(f * w for f, w in pairs) / sum(w for _, w in pairs), 4)
        for state, pairs in by_state.items()
    }

    result = []
    for metro, factor, coverage, used, weight in computed:
        if factor is not None:
            basis = "metro"
        elif metro.state in state_factor:
            factor, basis = state_factor[metro.state], "state"
        else:
            factor, basis = Decimal("1.0000"), "national"
        result.append(Factor(metro.cbsa, metro.title, metro.state, factor, basis, coverage, used, weight))
    return sorted(result, key=lambda f: f.cbsa)


def _workbook(archive: Path, must_contain: str):
    """Opens the data workbook inside an OEWS zip (the one whose name contains must_contain)."""
    outer = zipfile.ZipFile(archive)
    names = [n for n in outer.namelist() if n.lower().endswith(".xlsx") and must_contain in n.lower()]
    if not names:
        raise SystemExit(f"{archive.name}: no workbook containing {must_contain!r}")
    return outer.open(names[0])


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--year", type=int, default=date.today().year - 1)
    args = parser.parse_args()
    yy = f"{args.year % 100:02d}"
    folder = BRONZE / "bls_oews"
    nat, msa = folder / f"oesm{yy}nat.zip", folder / f"oesm{yy}ma.zip"
    for path in (nat, msa):
        if not path.exists():
            raise SystemExit(f"missing {path}; run: python3 tools/data/fetch_bls_oews.py --year {args.year}")

    with _workbook(nat, "national") as n, _workbook(msa, "msa_") as m:
        factors = build_factors(read_records(m), read_records(n))

    SILVER.mkdir(parents=True, exist_ok=True)
    out = SILVER / f"{args.year}.csv"
    with out.open("w", newline="") as f:
        w = csv.writer(f)
        w.writerow(["cbsa", "area_title", "state", "factor", "basis", "coverage", "trades_used", "oews_year"])
        for x in factors:
            w.writerow([x.cbsa, x.title, x.state, f"{x.factor}", x.basis, f"{x.coverage}", x.trades_used, args.year])

    counts = {b: sum(1 for x in factors if x.basis == b) for b in ("metro", "state", "national")}
    print(f"{out.relative_to(REPO)}: {len(factors)} metros ({counts})")


if __name__ == "__main__":
    main()
