"""Write nist_anova.json from NIST's analysis of variance .dat files with uv run --locked nist_anova.py."""

import argparse
import re
from pathlib import Path

from least_squares import read_nist, write
from mpmath import mp, mpf
from nist_univariate import certified_value

NIST = "https://www.itl.nist.gov/div898/strd/anova/"
DATASETS = ("SiRstv", "SmLs01", "SmLs02", "SmLs03", "AtmWtAg", "SmLs04", "SmLs05", "SmLs06", "SmLs07", "SmLs08",
            "SmLs09")

# The day the files were downloaded. Change it when you download them again.
RETRIEVED = "2026-12-23"


def statistics(treatments):
    """Return each result of the one-way analysis, and how much rounding every deviation can change it."""
    count = sum(map(len, treatments))
    mean = mp.fsum(map(mp.fsum, treatments)) / count
    # The deviations from the mean, those of each treatment's mean, and what is left.
    d = [[v - mean for v in values] for values in treatments]
    effects = [mp.fsum(values) / len(values) for values in d]
    between = mp.fsum(len(values) * b * b for values, b in zip(d, effects, strict=True))
    within = mp.fsum((v - b) ** 2 for values, b in zip(d, effects, strict=True) for v in values)
    total = between + within
    between_df, within_df = len(treatments) - 1, count - len(treatments)

    # The relative change in each sum of squares when one deviation changes by a factor of 1 + e, divided by e.
    slopes = [(2 * b * v / between, 2 * (v - b) * v / within)
              for values, b in zip(d, effects, strict=True) for v in values]
    of_between = mp.fsum(abs(b) for b, _ in slopes)
    of_within = mp.fsum(abs(w) for _, w in slopes)
    of_ratio = mp.fsum(abs(b - w) for b, w in slopes)
    results = {
        "betweenSS": (between, of_between),
        "betweenMS": (between / between_df, of_between),
        "withinSS": (within, of_within),
        "withinMS": (within / within_df, of_within),
        "f": (between / between_df / (within / within_df), of_ratio),
        "r2": (between / total, within / total * of_ratio),
        "sigma": (mp.sqrt(within / within_df), of_within / 2),
    }
    # certified_value also takes a derivative with respect to the mean. It is zero here, because a shift changes nothing.
    return {key: (value, 0, value * slope) for key, (value, slope) in results.items()}


def shorten(values):
    """Leave out the end of a treatment that only repeats its second and third values."""
    short = values[:3]
    expanded = short + [short[1 + i % 2] for i in range(len(values) - 3)]
    return short if expanded == values else values


def nist_case(name, directory):
    source = NIST + name + ".dat"
    header, data = read_nist(source, directory)
    assert re.search(r"Dataset Name: +(\S+)", header)[1] == name
    treatments = {}
    for line in data.splitlines()[1:]:
        if line.strip():
            treatment, value = line.split()
            treatments.setdefault(int(treatment), []).append(value)
    assert list(treatments) == list(range(1, len(treatments) + 1)), name
    printed = list(treatments.values())
    count = sum(map(len, printed))
    replicates = len(printed[0])
    assert all(len(values) == replicates for values in printed), name

    between = re.search(r"^Between \w+ +(\d+) +(\S+) +(\S+) +(\S+) *$", header, re.M)
    within = re.search(r"^Within \w+ +(\d+) +(\S+) +(\S+) *$", header, re.M)
    assert int(between[1]) == len(printed) - 1, name
    assert int(within[1]) == count - len(printed), name
    certified = {
        "betweenSS": between[2],
        "betweenMS": between[3],
        "withinSS": within[2],
        "withinMS": within[3],
        "f": between[4],
        "r2": re.search(r"Certified R-Squared +(\S+)", header)[1],
        "sigma": re.search(r"Standard Deviation +(\S+)", header)[1],
    }

    decimal = statistics([[mpf(v) for v in values] for values in printed])
    rounded = statistics([[mpf(float(v)) for v in values] for values in printed])
    case = dict(name=name, source=source, replicates=replicates,
                treatments=[shorten([float(v) for v in values]) for values in printed])
    for key, value in certified.items():
        case[key] = certified_value(value, False, decimal[key][0], rounded[key], 0, count)
    return case


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--nist-directory", type=Path, help="Use local copies of the original .dat files")
    args = parser.parse_args()
    mp.dps = 60
    write("nist_anova.json", (nist_case(n, args.nist_directory) for n in DATASETS), retrieved=RETRIEVED)
