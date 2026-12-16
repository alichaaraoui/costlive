import sys
import unittest
from decimal import Decimal
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from build_labor_location_factors import build_factors, parse_number  # noqa: E402


def row(area, occ, emp, wage, state="NC", title=None, naics="000000", group="detailed"):
    return {"AREA": area, "AREA_TITLE": title or f"Metro {area}", "PRIM_STATE": state, "NAICS": naics,
            "OCC_CODE": occ, "O_GROUP": group, "TOT_EMP": emp, "H_MEDIAN": wage}


# National: carpenters 300k at $25, electricians 100k at $30, laborers 600k at $20 → weights 3:1:6.
NATIONAL = [row("99", "47-2031", "300,000", "25.00"), row("99", "47-2111", "100000", "30.00"), row("99", "47-2061", "600000", "20.00")]


class ParseTests(unittest.TestCase):
    def test_missing_markers(self):
        for text in ("", "*", "**", "#", "~", "n/a"):
            self.assertIsNone(parse_number(text), text)
        self.assertEqual(parse_number("1,234.5"), Decimal("1234.5"))


class FactorTests(unittest.TestCase):
    def test_weighted_by_national_employment(self):
        metro = [row("1", "47-2031", "1000", "27.50"), row("1", "47-2111", "500", "36.00"), row("1", "47-2061", "2000", "22.00")]
        [f] = build_factors(metro, NATIONAL)
        # (3×1.10 + 1×1.20 + 6×1.10) / 10 = 1.11
        self.assertEqual((f.factor, f.basis, f.coverage, f.trades_used), (Decimal("1.1100"), "metro", Decimal("1.000"), 3))

    def test_missing_trade_drops_out_of_weights(self):
        metro = [row("1", "47-2031", "1000", "27.50"), row("1", "47-2111", "500", "#"), row("1", "47-2061", "2000", "22.00")]
        [f] = build_factors(metro, NATIONAL)
        self.assertEqual((f.factor, f.coverage, f.trades_used), (Decimal("1.1000"), Decimal("0.900"), 2))

    def test_low_coverage_falls_back_to_state_then_national(self):
        good = [row("1", "47-2031", "1000", "27.50"), row("1", "47-2111", "500", "33.00"), row("1", "47-2061", "2000", "22.00")]
        thin_nc = [row("2", "47-2111", "50", "40.00")]  # coverage 0.1 → NC state factor
        thin_sc = [row("3", "47-2111", "50", "40.00", state="SC")]  # no SC metro published → national
        factors = {f.cbsa: f for f in build_factors(good + thin_nc + thin_sc, NATIONAL)}
        self.assertEqual(factors["1"].basis, "metro")
        self.assertEqual((factors["2"].basis, factors["2"].factor, factors["2"].coverage), ("state", factors["1"].factor, Decimal("0.100")))
        self.assertEqual((factors["3"].basis, factors["3"].factor), ("national", Decimal("1.0000")))

    def test_ignores_other_occupations_industries_and_groups(self):
        metro = [row("1", "47-2031", "1000", "25.00"), row("1", "47-2111", "500", "30.00"), row("1", "47-2061", "2000", "20.00"),
                 row("1", "11-0000", "9", "99.00"), row("1", "47-2031", "9", "99.00", naics="236000"),
                 row("1", "47-2111", "9", "99.00", group="broad")]
        [f] = build_factors(metro, NATIONAL)
        self.assertEqual(f.factor, Decimal("1.0000"))

    def test_output_sorted_by_cbsa(self):
        metro = [row(a, "47-2031", "10", "25.00") for a in ("300", "100", "200")]
        metro += [row(a, "47-2061", "10", "20.00") for a in ("300", "100", "200")]
        self.assertEqual([f.cbsa for f in build_factors(metro, NATIONAL)], ["100", "200", "300"])


if __name__ == "__main__":
    unittest.main()
