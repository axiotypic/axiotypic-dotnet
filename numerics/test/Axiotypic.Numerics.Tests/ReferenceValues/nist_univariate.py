"""Write nist_univariate.json from NIST's univariate .dat files with uv run --locked nist_univariate.py."""

import argparse
import math
import re
from decimal import Decimal
from pathlib import Path

import numpy as np
from least_squares import read_nist, write
from mpmath import mp, mpf

NIST = "https://www.itl.nist.gov/div898/strd/univ/data/"
DATASETS = ("PiDigits", "Lottery", "Lew", "Mavro", "Michelso", "NumAcc1", "NumAcc2", "NumAcc3", "NumAcc4")

# The day the files were downloaded. Change it when you download them again.
RETRIEVED = "2026-12-23"

# Each result as the data file labels it.
LABELS = {
    "mean": r"^Sample Mean +ybar:",
    "standardDeviation": r"^Sample Standard Deviation \(denom\. = n-1\) +s:",
    "autocorrelation": r"^Sample Autocorrelation Coefficient \(lag 1\) r\(1\):",
}

# NIST prints 15 significant digits, and a double can hold any 15.
MOST_DIGITS = 15

# The largest relative error of rounding to double.
HALF_UNIT = 2.0**-53


def statistics(values):
    """Return each statistic by NIST's definition, and how rounding the mean and the deviations changes it."""
    n = len(values)
    mean = mp.fsum(values) / n
    d = [v - mean for v in values]
    squares = mp.fsum(v * v for v in d)
    s = mp.sqrt(squares / (n - 1))
    r = mp.fsum(a * b for a, b in zip(d, d[1:], strict=False)) / squares
    neighbors = [a + b for a, b in zip([0, *d[:-1]], [*d[1:], 0], strict=True)]
    # The value, its derivative with respect to the mean that the deviations use, and the sum of the absolute changes
    # when each deviation changes by a factor of 1 + e, divided by e.
    return {
        "mean": (mean, 0, 0),
        "standardDeviation": (s, 0, s),
        "autocorrelation": (r, (d[0] + d[-1]) / squares,
                            mp.fsum(abs((a - 2 * r * v) * v) for a, v in zip(neighbors, d, strict=True)) / squares),
    }


def certified_value(printed, exact, decimal, rounded, mean, count):
    """Set the digits to require from two relative errors that do not depend on our library."""
    # Check NIST's value against its data before the data is rounded.
    half_unit = mpf(10) ** Decimal(printed).as_tuple().exponent / 2
    assert abs(decimal - mpf(printed)) <= (mpf("1e-40") if exact else half_unit), printed

    certified = float(printed)
    value, mean_slope, deviation_slope = rounded
    # What remains when the data is rounded to double and the arithmetic is exact. It includes the digits that NIST
    # does not print.
    data = abs(value - certified) / abs(certified)
    # A program must also round. Allow for rounding the mean once and every deviation in the worst direction, and for
    # adding the terms, where errors in both directions grow like the square root of the count. This is an estimate and
    # not a bound, because it ignores terms that cancel.
    slopes = abs(mean_slope * (mean - float(mean))) + deviation_slope * HALF_UNIT
    arithmetic = slopes / abs(certified) + mp.sqrt(count) * HALF_UNIT
    digits = min(MOST_DIGITS, math.floor(-mp.log10(data + arithmetic)))
    return dict(certified=certified, dataError=float(mp.nstr(data, 3)),
                arithmeticError=float(mp.nstr(arithmetic, 3)), digits=digits)


def nist_case(name, directory):
    source = NIST + name + ".dat"
    header, data = read_nist(source, directory)
    assert re.search(r"Dataset Name: +(\S+)", header)[1] == name
    printed = data.split()[2:]
    assert len(printed) == int(re.search(r"Number of Observations: +(\d+)", header)[1]), name
    observations = [float(v) for v in printed]
    decimal = statistics([mpf(v) for v in printed])
    rounded = statistics([mpf(v) for v in observations])
    case = dict(name=name, source=source, y=np.array(observations))
    for key, label in LABELS.items():
        value, exact = re.search(label + r" +(\S+)(?: +(\(exact\)))? *$", header, re.M).groups()
        case[key] = certified_value(value, exact, decimal[key][0], rounded[key],
                                    rounded["mean"][0], len(observations))
    return case


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--nist-directory", type=Path, help="Use local copies of the original .dat files")
    args = parser.parse_args()
    mp.dps = 60
    write("nist_univariate.json", (nist_case(n, args.nist_directory) for n in DATASETS), retrieved=RETRIEVED)
