"""Writes the NumPy, SciPy and pandas results that the reference tests compare with.

statistics.json serves StatisticsReferenceTests, resampling.json serves ResamplingReferenceTests,
hypothesis_tests.json serves HypothesisTestReferenceTests, categories.json serves CategoryReferenceTests and
regression_normality.json serves RegressionAndNormalityReferenceTests. Run
`uv run --locked generate.py` in this directory. uv installs the versions in uv.lock, so running it again without
changing anything leaves the files as they were.
"""

import json
import math
from importlib.metadata import version
from pathlib import Path

import numpy as np
import pandas as pd
from scipy import stats

DIRECTORY = Path(__file__).parent

METHODS = [
    "linear",
    "inverted_cdf",
    "averaged_inverted_cdf",
    "closest_observation",
    "interpolated_inverted_cdf",
    "hazen",
    "weibull",
    "median_unbiased",
    "normal_unbiased",
]
PROBABILITIES = [0.0, 0.01, 0.05, 0.1, 0.25, 0.3, 1 / 3, 0.5, 0.625, 0.75, 0.9, 0.95, 0.99, 1.0]


# The pandas rule for each ResamplingFrequency. Weeks run from Sunday up to the next Sunday.
FREQUENCIES = {
    "Daily": {"rule": "D"},
    "Weekly": {"rule": "W-SUN", "closed": "left", "label": "left"},
    "Monthly": {"rule": "MS"},
    "Yearly": {"rule": "YS"},
    "Quarterly": {"rule": "QS"},
}
MONTHS = ["JAN", "FEB", "MAR", "APR", "MAY", "JUN", "JUL", "AUG", "SEP", "OCT", "NOV", "DEC"]
METHODS_OF_RESAMPLING = ["Mean", "Sum", "First", "Last", "Min", "Max"]


def round_trip(values):
    return [float(v) for v in values]


def unscaled(values):
    """Moves values near 1 without rounding, so that SciPy's own arithmetic stays accurate.

    Skewness, kurtosis and correlation do not depend on the offset or the scale.
    """
    x = np.asarray(values, dtype=float)
    if np.min(x) > 1e8 and np.max(x) < 2e9:
        return x - 1e9
    return np.ldexp(x, -int(np.frexp(np.max(np.abs(x)))[1]))


def samples():
    rng = np.random.default_rng(20261217)
    yield "one_to_four", [1.0, 2.0, 3.0, 4.0]
    yield "one_to_ten", list(range(1, 11))
    yield "ties", [3, 1, 4, 1, 5, 9, 2, 6, 5, 3, 5, 8]
    yield "negative_and_zero", [-2.5, 0.0, 1.5, -7.25, 3.0, 0.0, 2.0]
    yield "normal_101", rng.normal(100, 15, 101)
    yield "log_normal_64", rng.lognormal(0, 1, 64)
    yield "large_offset_50", 1e9 + rng.normal(0, 1, 50)
    yield "tiny_40", 1e-120 * rng.gamma(2, 1, 40)
    yield "huge_40", 1e120 * rng.gamma(2, 1, 40)


def pairs():
    rng = np.random.default_rng(1217)
    x = rng.normal(0, 1, 60)
    yield "strong", x, 2 * x + rng.normal(0, 0.3, 60)
    yield "weak", x, rng.normal(0, 1, 60)
    yield "negative", x, -x + rng.normal(0, 0.5, 60)
    yield "monotonic", x, np.exp(3 * x)
    yield "ties", rng.integers(0, 5, 40), rng.integers(0, 4, 40)
    yield "large_offset", 1e9 + x, 1e9 + x + rng.normal(0, 1, 60)
    yield "different_scales", 1e-120 * x, 1e120 * (x + rng.normal(0, 1, 60))


def single_mode(x):
    """The most frequent value, or None for a tie, which libraries break differently."""
    values, counts = np.unique(x, return_counts=True)
    modes = values[counts == counts.max()]
    return float(modes[0]) if len(modes) == 1 else None


def sample_entry(name, values):
    x = np.asarray(values, dtype=float)
    positive = bool(np.min(x) > 0)
    return {
        "name": name,
        "values": round_trip(x),
        # The standard library's sum is exact before its one rounding.
        "sum": math.fsum(x),
        "mean": float(np.mean(x)),
        "geometricMean": float(stats.gmean(x)) if positive else None,
        "harmonicMean": float(stats.hmean(x)) if positive else None,
        "median": float(np.median(x)),
        "mode": single_mode(x),
        "variance": float(np.var(x, ddof=1)),
        "populationVariance": float(np.var(x)),
        "standardDeviation": float(np.std(x, ddof=1)),
        "populationStandardDeviation": float(np.std(x)),
        # SciPy calls the population forms biased.
        "skewness": float(stats.skew(unscaled(x), bias=False)),
        "populationSkewness": float(stats.skew(unscaled(x))),
        "kurtosis": float(stats.kurtosis(unscaled(x), bias=False)),
        "populationKurtosis": float(stats.kurtosis(unscaled(x))),
        "quantiles": {m: round_trip(np.quantile(x, PROBABILITIES, method=m)) for m in METHODS},
    }


def pair_entry(name, x, y):
    return {
        "name": name,
        "x": round_trip(x),
        "y": round_trip(y),
        "pearson": float(stats.pearsonr(unscaled(x), unscaled(y)).statistic),
        "spearman": float(stats.spearmanr(x, y).statistic),
    }


def observation_times(rng, start, count):
    """Irregular times in milliseconds, with gaps of several days and times on and just before midnight."""
    day = 86_400_000
    times = np.datetime64(start, "ms").astype(np.int64) + np.cumsum(rng.exponential(1.5 * day, count).astype(np.int64))
    midnight = times // day * day
    times = np.where(np.arange(count) % 7 == 0, midnight, times)
    times = np.where(np.arange(count) % 11 == 0, midnight + day - 1, times)
    return np.sort(times)


def observations():
    rng = np.random.default_rng(20201217)
    # Two year ends and a leap day.
    yield "leap_year", observation_times(rng, "2019-12-20", 260), rng.normal(100, 15, 260)
    # Times before and after zero in Unix time.
    yield "around_1970", observation_times(rng, "1969-10-30", 80), rng.normal(0, 1, 80)
    yield "whole_numbers", observation_times(rng, "2023-11-01", 80), rng.integers(-50, 50, 80)


def resampled(series, frequency, method):
    groups = series.resample(**FREQUENCIES[frequency])
    # pandas keeps the periods without observations, and the resampler leaves them out.
    return groups.agg(method.lower())[groups.count() > 0]


def complete_calendars(series):
    """Every period from the first observation to the last, for each frequency and several starts of the year."""
    rules = [(f, 1, rule) for f, rule in FREQUENCIES.items() if f not in ("Yearly", "Quarterly")]
    for frequency, prefix in ("Yearly", "YS"), ("Quarterly", "QS"):
        rules += [(frequency, m, {"rule": f"{prefix}-{MONTHS[m - 1]}"}) for m in (1, 2, 4, 9, 12)]
    for frequency, month, rule in rules:
        groups = series.resample(**rule)
        counts = groups.count()
        yield {
            "frequency": frequency,
            "firstMonthOfYear": month,
            "period": [t.strftime("%Y-%m-%d") for t in counts.index],
            "count": [int(c) for c in counts],
            # The largest value is exact. A period without observations has none.
            "max": [None if np.isnan(v) else float(v) for v in groups.max()],
        }


def observation_entry(name, times, values):
    series = pd.Series(np.asarray(values, dtype=float), index=pd.DatetimeIndex(times.astype("datetime64[ms]")))
    results = {}
    for frequency in FREQUENCIES:
        columns = {m: resampled(series, frequency, m) for m in METHODS_OF_RESAMPLING}
        results[frequency] = {
            "Period": [t.strftime("%Y-%m-%d") for t in columns["Mean"].index],
            **{m: round_trip(c) for m, c in columns.items()},
            # The sum of the magnitudes, which the rounding of a sum or a mean is measured against.
            "Magnitude": round_trip(resampled(series.abs(), frequency, "Sum")),
        }
    return {
        "name": name,
        "unixMilliseconds": [int(t) for t in times],
        "values": round_trip(values),
        "results": results,
        "completeCalendars": list(complete_calendars(series)),
    }


ALTERNATIVES = {"TwoSided": "two-sided", "Greater": "greater", "Less": "less"}
LEVELS = [0.5, 0.95, 0.999]


def samples_to_compare():
    """Pairs of samples, each with a difference to test. Those of equal length also serve the paired test."""
    rng = np.random.default_rng(20261218)
    before = rng.normal(100, 15, 24)
    yield "before_and_after", before, before + rng.normal(4, 6, 24), -2.5
    yield "unequal_sizes", rng.normal(10, 1, 8), rng.normal(11, 5, 40), 0.0
    yield "far_apart", rng.normal(0, 1, 30), rng.normal(20, 2, 30), 0.0
    yield "close_together", rng.normal(5, 1, 50), rng.normal(5, 1, 50), 0.25
    yield "whole_numbers", rng.integers(0, 10, 15), rng.integers(2, 12, 18), 1.0
    yield "two_each", [1.0, 2.5], [4.0, 4.5], 0.0
    yield "one_constant", [3.0, 3.0, 3.0, 3.0], [1.0, 2.0, 4.0, 4.5], 0.0
    yield "large", rng.normal(0, 1, 2000), rng.normal(0.1, 1.5, 1000), 0.0


def t_test_entry(run):
    results = {}
    for name, alternative in ALTERNATIVES.items():
        result = run(alternative)
        # JSON has no infinity, so a one-sided interval has one null end.
        ends = [result.confidence_interval(level) for level in LEVELS]
        results[name] = {
            "pValue": float(result.pvalue),
            "intervals": [[float(e) if np.isfinite(e) else None for e in (i.low, i.high)] for i in ends],
        }
    return {"statistic": float(result.statistic), "degreesOfFreedom": float(result.df), "alternatives": results}


def comparison_entry(name, x, y, difference):
    x, y = np.asarray(x, dtype=float), np.asarray(y, dtype=float)
    tests = {
        "oneSample": lambda a: stats.ttest_1samp(x, 2.25, alternative=a),
        # SciPy tests for no difference, so move the first sample by the one to test.
        "welch": lambda a: stats.ttest_ind(x - difference, y, equal_var=False, alternative=a),
        "equalVariances": lambda a: stats.ttest_ind(x - difference, y, equal_var=True, alternative=a),
        "paired": lambda a: stats.ttest_rel(x - difference, y, alternative=a),
    }
    if name == "one_constant":
        del tests["oneSample"]
    if len(x) != len(y):
        del tests["paired"]
    return {
        "name": name,
        "x": round_trip(x),
        "y": round_trip(y),
        "difference": difference,
        **{test: t_test_entry(run) for test, run in tests.items()},
    }


def goodness_of_fit_entries():
    cases = [
        ("fair_die", [16, 18, 16, 14, 12, 12], None, 0),
        ("unfair_die", [160, 18, 16, 14, 12, 12], None, 0),
        ("mendel", [315, 108, 101, 32], [312.75, 104.25, 104.25, 34.75], 0),
        ("estimated", [35, 39, 18, 6, 2], [36.5, 36.5, 18.25, 6.25, 2.5], 1),
        ("fractions", [10, 20, 30], [60 / 7, 120 / 7, 240 / 7], 0),
        ("exact_fit", [5, 10, 15], [5, 10, 15], 0),
        ("many", list(range(50, 250)), None, 0),
    ]
    for name, observed, expected, estimated in cases:
        result = stats.chisquare(observed, expected, ddof=estimated)
        yield {
            "name": name,
            "observed": observed,
            "expected": None if expected is None else round_trip(expected),
            "estimatedParameters": estimated,
            "statistic": float(result.statistic),
            "pValue": float(result.pvalue),
        }


def independence_entries():
    rng = np.random.default_rng(1218)
    cases = [
        ("two_by_two", [[12, 5], [7, 15]]),
        ("nearly_independent", [[10, 11], [20, 21]]),
        ("independent", [[10, 20], [30, 60]]),
        ("with_a_zero", [[0, 12], [9, 4]]),
        ("strong", [[900, 100], [100, 900]]),
        ("two_by_three", [[10, 10, 20], [20, 20, 20]]),
        ("five_by_four", rng.integers(1, 60, (5, 4)).tolist()),
        ("large_counts", rng.integers(10**8, 10**8 + 10**5, (3, 3)).tolist()),
    ]
    for name, observed in cases:
        results = {}
        for key, correction in (("corrected", True), ("uncorrected", False)):
            result = stats.chi2_contingency(observed, correction=correction)
            results[key] = {"statistic": float(result.statistic), "pValue": float(result.pvalue)}
        yield {
            "name": name,
            "observed": observed,
            "degreesOfFreedom": int(result.dof),
            "smallestExpected": float(result.expected_freq.min()),
            **results,
        }


def regression_samples():
    yield "three", [1, 3, 8], [5, 6, 2]
    yield "repeated_predictor", [0, 1, 1, 3, 3, 4], [1, 3, 5, 3, 4, 7]
    yield "zero_slope", [-2, -1, 0, 1, 2], [4, 1, 0, 1, 4]
    yield "high_leverage", [1, 2, 3, 4, 5, 80], [-5, 1, 0, 1, -2, 24]
    rng = np.random.default_rng(314159)
    for n, slope in [(6, -2), (11, 0.125), (25, 0), (64, 5), (200, -3)]:
        x = rng.normal(3, 2, n)
        yield f"random_{n}", x, 0.3 + slope * x + rng.normal(size=n)


def regression_entry(name, x, y):
    fit = stats.linregress(x, y)
    df = len(x) - 2
    intervals = []
    for level in LEVELS:
        critical = stats.t.isf((1 - level) / 2, df)
        one_sided = stats.t.ppf(level, df)
        intervals.append({
            "level": level,
            "slope": [fit.slope - critical * fit.stderr, fit.slope + critical * fit.stderr],
            "intercept": [fit.intercept - critical * fit.intercept_stderr,
                          fit.intercept + critical * fit.intercept_stderr],
            "greater": fit.slope - one_sided * fit.stderr,
            "less": fit.slope + one_sided * fit.stderr,
        })
    return {
        "name": name,
        "x": round_trip(x),
        "y": round_trip(y),
        "slope": fit.slope,
        "intercept": fit.intercept,
        "correlation": fit.rvalue,
        "slopeStandardError": fit.stderr,
        "interceptStandardError": fit.intercept_stderr,
        "statistic": fit.slope / fit.stderr,
        "pValues": {key: stats.linregress(x, y, alternative=a).pvalue for key, a in ALTERNATIVES.items()},
        "intervals": intervals,
    }


def normality_samples():
    yield "three", [0, 5, 7]
    yield "symmetric", [-5, -1, 0, 1, 5]
    yield "ties", [0, 1, 1, 2, 0, 1, 2, 3, 1]
    yield "outlier", [1, 1, 1, 2, 1, 2, 90]
    yield "ZARR13", json.loads((DIRECTORY / "nist.json").read_text())["shapiroWilk"]["values"]
    rng = np.random.default_rng(271828)
    for n in [*range(4, 14), 20, 51, 100, 256]:
        yield f"normal_{n}", rng.normal(size=n)
        yield f"skew_{n}", rng.exponential(size=n)
    yield "uniform_5000", range(5000)


def normality_entry(name, sample):
    result = stats.shapiro(sample)
    values = {"rangeLength": len(sample)} if isinstance(sample, range) else {"values": round_trip(sample)}
    return {"name": name, **values, "statistic": result.statistic, "pValue": result.pvalue}


def ordinal_samples():
    rng = np.random.default_rng(20261218)
    stages = ["not_yet", "emerging", "achieved"]
    yield "stages", stages, ["emerging", "achieved", "not_yet", "emerging", "achieved", "emerging", "emerging"]
    yield "even_split", ["low", "high"], ["low", "high", "high", "low"]
    yield "one_category_used", ["a", "b", "c"], ["b", "b", "b"]
    yield "one_value", ["a", "b", "c"], ["c"]
    yield "lowest_unused", ["a", "b", "c", "d"], ["c", "b", "d", "b", "c", "c"]
    # An order that is not alphabetical, so that sorting the labels gives different answers.
    frequency = ["often", "never", "always", "rarely", "sometimes"]
    yield "not_alphabetical", frequency, ["never", "always", "often", "often", "rarely", "sometimes", "often", "never"]
    yield "with_missing", stages, ["emerging", None, "achieved", None, "not_yet"]
    yield "all_missing", stages, [None, None]
    for size, count in [(2, 10), (3, 11), (5, 30), (7, 200), (12, 1000)]:
        categories = [f"c{i}" for i in rng.permutation(size)]
        # Uneven shares, so that the quantiles do not all fall in the middle category.
        shares = rng.dirichlet(np.full(size, 0.7))
        yield f"random_{size}_{count}", categories, [str(v) for v in rng.choice(categories, count, p=shares)]
        some = [None if rng.random() < 0.2 else str(v) for v in rng.choice(categories, count, p=shares)]
        yield f"random_{size}_{count}_with_missing", categories, some


def ordinal_entry(name, categories, values):
    """An ordered pandas categorical. pandas has no quantile for one, so NumPy takes it of the codes."""
    data = pd.Categorical(values, categories=categories, ordered=True)
    entry = {
        "name": name,
        "categories": categories,
        "values": values,
        "codes": [None if code < 0 else int(code) for code in data.codes],
        "counts": [int(count) for count in data.value_counts(dropna=True).reindex(categories)],
    }
    # A missing value makes each statistic missing here, where pandas would leave it out.
    if None not in values:
        positions = np.quantile(data.codes, PROBABILITIES, method="inverted_cdf")
        entry["minimum"] = data.min()
        entry["maximum"] = data.max()
        entry["median"] = categories[int(np.quantile(data.codes, 0.5, method="inverted_cdf"))]
        entry["quantiles"] = [categories[int(position)] for position in positions]
    return entry


def write(name, document):
    text = json.dumps(document, indent=1, allow_nan=False) + "\n"
    (DIRECTORY / name).write_text(text, encoding="utf-8", newline="\n")


versions = {package: version(package) for package in ("numpy", "pandas", "scipy")}
write(
    "regression_normality.json",
    {
        "versions": versions,
        "regression": [regression_entry(*pair) for pair in regression_samples()],
        "shapiroWilk": [normality_entry(*sample) for sample in normality_samples()],
    },
)
write(
    "statistics.json",
    {
        "versions": versions,
        "probabilities": PROBABILITIES,
        "samples": [sample_entry(*s) for s in samples()],
        "pairs": [pair_entry(*p) for p in pairs()],
    },
)
write(
    "categories.json",
    {
        "versions": versions,
        "probabilities": PROBABILITIES,
        "samples": [ordinal_entry(*s) for s in ordinal_samples()],
    },
)
write("resampling.json", {"versions": versions, "observations": [observation_entry(*o) for o in observations()]})
write(
    "hypothesis_tests.json",
    {
        "versions": versions,
        "populationMean": 2.25,
        "levels": LEVELS,
        "comparisons": [comparison_entry(*c) for c in samples_to_compare()],
        "goodnessOfFit": list(goodness_of_fit_entries()),
        "independence": list(independence_entries()),
    },
)
