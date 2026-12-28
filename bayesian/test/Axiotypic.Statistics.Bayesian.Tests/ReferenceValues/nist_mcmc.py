"""Write nist_mcmc.json from NIST's MCMC .dat files with uv run --locked nist_mcmc.py."""

import argparse
import json
import math
import re
from decimal import Decimal
from importlib.metadata import version
from pathlib import Path
from statistics import NormalDist
from urllib.request import Request, urlopen

from mpmath import betainc, findroot, gamma, gammainc, mp, mpf, pi, sqrt
from scipy import stats

NIST = "https://www.itl.nist.gov/div898/strd/mcmc/"
DATASETS = ("mcmc01", "mcmc02", "mcmc03", "mcmc04", "mcmc05", "mcmc06")

# The day the files were downloaded. Change it when you download them again.
RETRIEVED = "2026-12-24"

# Each result as the data file labels it.
LABELS = {
    "mean": "Posterior mean",
    "standardDeviation": "Posterior standard deviation",
    "lower": "2.5% posterior quantile",
    "median": "50.0% posterior quantile",
    "upper": "97.5% posterior quantile",
}
LEVELS = {"lower": "0.025", "median": "0.5", "upper": "0.975"}

# The test must have at least this many effective draws for every statistic, so the thresholds need no result of ours.
EFFECTIVE_DRAWS = 10_000

# The nominal chance that a correct sampler fails any comparison. Each comparison gets an equal share, in two tails.
FALSE_ALARM_RATE = 0.001
COMPARISONS = len(DATASETS) * 2 * len(LABELS)
STANDARD_ERRORS = -NormalDist().inv_cdf(FALSE_ALARM_RATE / COMPARISONS / 2)


def require(condition, message):
    # Python can skip an assert statement, but not this.
    if not condition:
        raise ValueError(message)


def read_nist(source, directory):
    """Read a NIST file from its URL or a local copy, and split its description from its observations."""
    if directory is None:
        request = Request(source, headers={"User-Agent": "Axiotypic.Statistics.Bayesian reference generator"})
        with urlopen(request, timeout=30) as response:
            raw = response.read()
    else:
        raw = (directory / source.rsplit("/", 1)[1]).read_bytes()

    header, separator, data = raw.decode("ascii").replace("\r", "").rpartition("\nData: y\n")
    require(separator, f"{source}: no observations")
    return header, data


def find(pattern, text, name):
    match = re.search(pattern, text, re.M)
    require(match, f"{name}: no match for {pattern}")
    return match[1]


def quantile(cdf, guess, level):
    """Improve SciPy's quantile to the working precision, and check that the two agree."""
    root = findroot(lambda x: cdf(x) - level, (guess * (1 - 1e-6), guess * (1 + 1e-6)))
    require(abs(root / guess - 1) < 1e-9, f"quantile {level}: SciPy gives {guess}, mpmath {root}")
    return root


def posterior(values, extra=0):
    """Return each statistic of the exact posterior, with the standard error of its estimate from one draw.

    NIST's page mcmc01_cmd.html gives the formulas for the statistics. The mean mu is a shifted and scaled t variable
    with n - 1 degrees of freedom. The squared deviations divided by sigma squared are chi-squared with as many.
    extra adds to the sum of squared deviations.
    """
    n = len(values)
    nu = mpf(n - 1)
    center = mp.fsum(values) / n
    squares = mp.fsum((v - center) ** 2 for v in values) + extra
    scale = sqrt(squares / nu / n)

    def t_pdf(t):
        return gamma((nu + 1) / 2) / gamma(nu / 2) / sqrt(nu * pi) * (1 + t * t / nu) ** (-(nu + 1) / 2)

    def t_cdf(t):
        tail = betainc(nu / 2, mpf(1) / 2, 0, nu / (nu + t * t), regularized=True) / 2
        return 1 - tail if t > 0 else tail

    def chi2_pdf(w):
        return w ** (nu / 2 - 1) * mp.exp(-w / 2) / (2 ** (nu / 2) * gamma(nu / 2))

    def chi2_cdf(w):
        return gammainc(nu / 2, 0, w / 2, regularized=True)

    def moment(k):
        """The mean of sigma to the power k."""
        return (squares / 2) ** (mpf(k) / 2) * gamma((nu - k) / 2) / gamma(nu / 2)

    def summary(mean, variance, fourth, quantiles):
        sd = sqrt(variance)
        # The usual large-sample errors of a mean, a standard deviation and a quantile.
        result = {"mean": (mean, sd), "standardDeviation": (sd, sqrt((fourth - variance**2) / (4 * variance)))}
        for key, (value, density) in quantiles.items():
            level = mpf(LEVELS[key])
            result[key] = (value, sqrt(level * (1 - level)) / density)
        return result

    mu_quantiles, sigma_quantiles = {}, {}
    for key, printed in LEVELS.items():
        level = mpf(printed)
        t = mpf(0) if key == "median" else quantile(t_cdf, stats.t.ppf(float(level), float(nu)), level)
        mu_quantiles[key] = (center + scale * t, t_pdf(t) / scale)
        w = quantile(chi2_cdf, stats.chi2.isf(float(level), float(nu)), 1 - level)
        sigma = sqrt(squares / w)
        sigma_quantiles[key] = (sigma, chi2_pdf(w) * 2 * squares / sigma**3)

    m1, m2, m3, m4 = (moment(k) for k in range(1, 5))
    return {
        "mu": summary(center, scale**2 * nu / (nu - 2), 3 * (scale * nu) ** 2 * scale**2 / ((nu - 2) * (nu - 4)),
                      mu_quantiles),
        "sigma": summary(m1, m2 - m1**2, m4 - 4 * m1 * m3 + 6 * m1**2 * m2 - 3 * m1**4, sigma_quantiles),
    }


def nist_case(name, directory):
    source = NIST + name + ".dat"
    header, data = read_nist(source, directory)
    require(find(r"^Dataset Name: +(\S+)", header, name) == name, f"{name}: wrong file")
    require(re.search(r"^ +\(mu, sigma\) ~ 1/sigma *$", header, re.M), f"{name}: another prior")
    printed = data.split()[1:]
    require(len(printed) == int(find(r"^Data: +(\d+) Observations", header, name)), f"{name}: wrong length")

    observations = [float(v) for v in printed]
    decimal = posterior([mpf(v) for v in printed])
    rounded = posterior([mpf(v) for v in observations])
    # A draw of mu is a double. Rounding it moves it by at most half a unit in the last place, and adds the variance of
    # a uniform error to mu and to each deviation from it.
    unit = mpf(math.ulp(observations[0]))
    spread = posterior([mpf(v) for v in observations], extra=len(printed) * unit**2 / 12)

    case = {"name": name, "source": source, "y": observations}
    for parameter in ("mu", "sigma"):
        entry = case[parameter] = {}
        for key, label in LABELS.items():
            text = find(rf"^ *{re.escape(label)} of {parameter} +(\S+) *$", header, name)
            exact = decimal[parameter][key][0]
            require(abs(exact - mpf(text)) <= mpf(10) ** Decimal(text).as_tuple().exponent * mpf("0.500001"),
                    f"{name} {parameter} {key}: NIST gives {text}, the formula {mp.nstr(exact, 30)}")

            certified = float(text)
            value, error = rounded[parameter][key]
            # What remains with exact draws of the posterior for the data in double. It includes the rounding of the
            # certified value itself.
            data_error = abs(value - mpf(certified))
            if parameter == "sigma":
                arithmetic = abs(spread[parameter][key][0] - value)
            elif key == "standardDeviation":
                arithmetic = sqrt(value**2 + unit**2 / 12) - value
            else:
                arithmetic = unit / 2
            monte_carlo = STANDARD_ERRORS * error / sqrt(EFFECTIVE_DRAWS)
            total = data_error + arithmetic + monte_carlo
            entry[key] = {
                "certified": certified,
                "dataError": float(mp.nstr(data_error, 3)),
                "arithmeticError": float(mp.nstr(arithmetic, 3)),
                "monteCarloError": float(mp.nstr(monte_carlo, 3)),
                # Whole digits would allow up to ten times the error.
                "digits": math.floor(-100 * mp.log10(total / abs(mpf(certified)))) / 100,
            }
    return case


def write(filename, cases, **metadata):
    # Keep each vector and each result on one line to make changes visible for each field.
    def encode(value):
        if isinstance(value, dict):
            rows = [f'        "{k}": {json.dumps(v, allow_nan=False)}' for k, v in value.items()]
            return "{\n" + ",\n".join(rows) + "\n      }"
        return json.dumps(value, allow_nan=False)

    lines = ["{", *(f'  "{key}": {json.dumps(value)},' for key, value in metadata.items())]
    blocks = [",\n".join(f'      "{key}": {encode(value)}' for key, value in case.items()) for case in cases]
    lines.append('  "cases": [\n    {\n' + "\n    },\n    {\n".join(blocks) + "\n    }\n  ]\n}")
    Path(__file__).with_name(filename).write_text("\n".join(lines) + "\n", encoding="utf-8", newline="\n")


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--nist-directory", type=Path, help="Use local copies of the original .dat files")
    args = parser.parse_args()
    mp.dps = 60
    write("nist_mcmc.json", [nist_case(n, args.nist_directory) for n in DATASETS], retrieved=RETRIEVED,
          versions={name: version(name) for name in ("mpmath", "scipy")}, effectiveDraws=EFFECTIVE_DRAWS,
          falseAlarmRate=FALSE_ALARM_RATE, comparisons=COMPARISONS,
          standardErrors=round(STANDARD_ERRORS, 4))
