"""Write the plans in study-designer-plans.json. Only this script needs Python.

Every probability is an integral over the estimate d of a study. The estimate is significant if d / (e u) is above the
critical value c. Here e is the standard error for the planned standard deviation, and u is the standard deviation that
the study finds, as a multiple of the planned one. The estimate has a normal distribution, and v u^2 has a chi-squared
distribution with v degrees of freedom. The two are independent, so the chance of a significant estimate at d is the
chance that u is below d / (e c).

An interval is narrow if e u c, which is half of it, is at most half of the width. That is the same chance, with half of
the width in place of d.
"""

import argparse
import json
from concurrent.futures import ProcessPoolExecutor
from functools import cache
from pathlib import Path

import mpmath
import numpy as np
import scipy
from mpmath import mp, mpf
from scipy import integrate, special, stats

mp.dps = 40

OUTPUT = Path(__file__).with_name("study-designer-plans.json")
SMALLEST_SIZE = 2
LARGEST_SIZE = 1_000_000
GROUPS = {"twoGroups": 2, "paired": 1, "oneGroup": 1}

# Where the integrals are split, in standard deviations. The normal density beyond the last is below 1e-33.
TAIL = 75
STEPS = (-12, -8, -5, -3, -1, 0, 1, 3, 5, 8, 12)

DESCRIPTION = (
    "Plans of studies with a t test, and what Study Designer has to calculate for each. Programs in other languages "
    "can copy this file unchanged. Its README, beside it in axiotypic-dotnet, says how the values were calculated. "
    "Compare every field in expected as comparison says. exact means the same whole number, name or text. absolute and "
    "relative give the largest difference, and a relative one is a multiple of the expected value. null means that "
    "there is no result, and it never equals a number. 0 is a result."
)

FIELDS = {
    "inputs.design": "twoGroups are different people. paired is the same people before and after. oneGroup is compared "
    "with a fixed value.",
    "inputs.claim": "gainOnly is a one-sided test for a gain. gainOrLoss is a two-sided test.",
    "inputs.level": "Significance level of the whole test, as a probability. A two-sided test has half of it on each "
    "side.",
    "inputs.size": "People in each group, or pairs.",
    "inputs.gain": "Expected gain, in points.",
    "inputs.standardDeviation": "Of the scores in a group, or of the changes of pairs, in points.",
    "inputs.gainStandardDeviation": "Of the normal distribution of the plausible gains around the expected one, in "
    "points. null if the gain is fixed.",
    "inputs.gainThatMatters": "Smallest true gain that counts as a success, in points. 0 counts every gain. null if "
    "the gain is fixed.",
    "inputs.narrowWidth": "Largest width of a narrow confidence interval, in points. The level of the interval is 1 "
    "minus the significance level. null for gainOnly, because its interval has only one end.",
    "inputs.targetPercent": "Chance that is wanted, in percent. Divide it by 100.",
    "standardError": "Of the estimated gain for the planned standard deviation, in points.",
    "degreesOfFreedom": "Of the t test.",
    "criticalEstimate": "Smallest estimate that is a significant gain if the study finds the planned standard "
    "deviation, in points.",
    "power": "Probability of a significant result if the gain is the expected one. A two-sided test also counts "
    "losses.",
    "wrongSignRate": "Probability that a significant estimate is a loss. It is 0 for gainOnly.",
    "exaggeration": "Mean size of a significant estimate, whatever its sign, as a multiple of the expected gain.",
    "smallestGain": "Smallest detectable gain: the one for which the power is the target, in points.",
    "powerWithLargerSpread": "Power if the standard deviation is 1.2 times the planned one.",
    "probabilityOfSuccess": "Probability that the gain is at least gainThatMatters and that it is significant, over "
    "the plausible gains. null if the gain is fixed.",
    "shareTooSmall": "Probability that a plausible gain is below gainThatMatters. It is 0 if the gain is fixed.",
    "probabilityOfNarrowInterval": "Probability that the confidence interval is no wider than narrowWidth. The gain "
    "does not matter. null for gainOnly.",
    "sizeForPower": "Smallest size with the target power.",
    "sizeForSuccess": "Smallest size with the target probability of success. null if the gain is fixed.",
    "sizeForNarrowInterval": "Smallest size with a narrow interval in the target share of studies. null for gainOnly.",
    "sizeFor*.status": "found, or the reason why there is no size. largestSizeTooSmall means that only a study above "
    "limits.largestSize reaches the target. outOfReach means that no study does, because the target is at or above the "
    "ceiling.",
    "sizeFor*.size": "People in each group, or pairs. null unless the status is found.",
    "sizeFor*.probability": "The probability at that size or, without one, at limits.largestSize.",
    "sizeFor*.probabilityOneSmaller": "The probability with one person fewer in each group, or one pair fewer. It is "
    "below the target. null if there is no size, or if it is limits.smallestSize.",
    "sizeFor*.ceiling": "What the probability approaches as the size grows.",
}

PROBABILITY = {"absolute": 1e-9}
POINTS = {"relative": 1e-9}
COMPARISON = {
    "standardError": {"relative": 1e-12},
    "degreesOfFreedom": "exact",
    "criticalEstimate": POINTS,
    "power": PROBABILITY,
    "wrongSignRate": PROBABILITY,
    "exaggeration": POINTS,
    "smallestGain": POINTS,
    "powerWithLargerSpread": PROBABILITY,
    "probabilityOfSuccess": PROBABILITY,
    "shareTooSmall": {"absolute": 1e-12},
    "probabilityOfNarrowInterval": PROBABILITY,
    "sizeFor*.status": "exact",
    "sizeFor*.size": "exact",
    "sizeFor*.probability": PROBABILITY,
    "sizeFor*.probabilityOneSmaller": PROBABILITY,
    "sizeFor*.ceiling": {"absolute": 1e-12},
}


def plan(
    name,
    design="twoGroups",
    claim="gainOnly",
    level=0.025,
    size=64,
    gain=5,
    deviation=10,
    gain_deviation=3,
    target=80,
    matters=0,
    width=7,
):
    return {
        "name": name,
        "inputs": {
            "design": design,
            "claim": claim,
            "level": level,
            "size": size,
            "gain": gain,
            "standardDeviation": deviation,
            "gainStandardDeviation": gain_deviation,
            "gainThatMatters": None if gain_deviation is None else matters,
            "narrowWidth": width if claim == "gainOrLoss" else None,
            "targetPercent": target,
        },
    }


PLANS = [
    plan("two groups, uncertain gain"),
    plan("two groups, fixed gain", gain_deviation=None),
    plan("two groups, small fixed gain", gain=0.1, gain_deviation=None),
    plan("two groups, higher level", level=0.05, size=40),
    plan("two groups, gain or loss", claim="gainOrLoss", level=0.05),
    plan(
        "two groups, gain or loss, fixed gain", claim="gainOrLoss", level=0.05, size=40, gain_deviation=None, target=90
    ),
    plan("one group, uncertain gain", design="oneGroup", size=40),
    plan("one group, fixed gain, gain or loss", "oneGroup", "gainOrLoss", 0.01, 25, 0.4, 0.9, None, 90, width=1),
    plan("pairs, uncertain gain", design="paired", size=40),
    plan("pairs, fixed gain", "paired", "gainOnly", 0.05, 12, 1.5, 2.5, None, 75),
    plan("pairs, gain or loss", "paired", "gainOrLoss", 0.05, 30, 3, 8, 1.5, 70),
    plan("small study of a small gain", claim="gainOrLoss", level=0.05, size=20, gain=2, target=70),
    plan("smallest study is enough", level=0.05, size=2, gain=80, gain_deviation=5),
    plan("target of success above its ceiling", target=98),
    plan("target of success needs more than the largest size", target=95.2),
    plan("both targets need more than the largest size", size=100_000, gain=0.01, gain_deviation=0.003),
    plan("only gains of 2 or more matter", matters=2),
    plan("only gains of 2 or more matter, target above the ceiling", target=85, matters=2),
    plan("pairs, gain or loss, only gains of 2 or more matter", "paired", "gainOrLoss", 0.05, 30, 3, 8, 1.5, 70, 2, 6),
    plan("most plausible gains do not matter", level=0.05, size=40, gain=2, gain_deviation=1, target=5.5, matters=3.5),
    plan("narrow interval in a planned study of 71", claim="gainOrLoss", level=0.05, size=71),
    plan("narrow interval needs more than the largest size", claim="gainOrLoss", level=0.05, width=0.05),
    plan("pairs, smallest study, wide interval", "paired", "gainOrLoss", 0.05, 2, 3, 8, 1.5, 70, width=80),
]


class Test:
    """A t test at one size."""

    def __init__(self, groups, size, deviation, level, two_sided):
        self.degrees = groups * (size - 1)
        self.error = mpf(deviation) * mp.sqrt(mpf(groups) / size)
        self.level = mpf(level) / (2 if two_sided else 1)
        self.two_sided = two_sided
        self.critical = critical_value(self.degrees, self.level)

    def significant(self, estimate):
        """The chance that an estimate of this size, in its direction, is significant."""
        # The chance that a chi-squared value is below x. The chance to be outside these two limits is below exp(-TAIL)
        # on each side. See Lemma 1 in https://doi.org/10.1214/aos/1015957395.
        x = self.degrees * (estimate / (self.error * self.critical)) ** 2
        reach = 2 * mp.sqrt(self.degrees * TAIL)
        if x <= self.degrees - reach:
            return mpf(0)
        if x >= self.degrees + reach + 2 * TAIL:
            return mpf(1)

        # Every term of this series is positive, so no digits cancel. mpmath's own function gives up for large studies.
        half = mpf(self.degrees) / 2
        series = mp.hyp1f1(1, half + 1, x / 2, maxterms=10**6)
        return mp.exp(half * mp.log(x / 2) - x / 2 - mp.loggamma(half + 1)) * series

    def integral(self, function, mean, deviation):
        """The integral of a function of the estimate times the chance that the estimate is significant."""
        limit = self.error * self.critical
        width = limit / mp.sqrt(2 * self.degrees)
        points = {mean + step * deviation for step in STEPS} | {limit + step * width for step in STEPS}
        last = max(mean + STEPS[-1] * deviation, deviation)
        inside = sorted({mpf(0), last} | {point for point in points if 0 < point < last})
        value, error = mp.quad(
            lambda d: function(d) * self.significant(d), inside, method="gauss-legendre", error=True, maxdegree=7
        )
        if error > mpf(10) ** -20:
            raise SystemExit(f"An integral has an error of {mp.nstr(error, 3)}.")
        return value

    def sides(self, gain, moment=0):
        """The integrals for significant gains and for significant losses."""
        gains, losses = (
            self.integral(lambda d, mean=mean: d**moment * mp.npdf(d, mean, self.error), mean, self.error)
            for mean in (gain, -gain)
        )
        return gains, losses if self.two_sided else mpf(0)

    def power(self, gain):
        return sum(self.sides(mpf(gain)))

    def narrow(self, width):
        """The chance that the confidence interval is no wider than this."""
        return self.significant(mpf(width) / 2)

    def success(self, gain, gain_deviation, matters):
        """The chance of a significant gain that matters. The true gain given the estimate is normal too."""
        mean, prior, error = mpf(gain), mpf(gain_deviation) ** 2, self.error**2
        spread, deviation = mp.sqrt(prior + error), mp.sqrt(prior * error / (prior + error))
        return self.integral(
            lambda d: (
                mp.npdf(d, mean, spread)
                * mp.ncdf(((mean * error + d * prior) / (prior + error) - mpf(matters)) / deviation)
            ),
            mean,
            spread,
        )


@cache
def critical_value(degrees, level):
    half = mpf(degrees) / 2

    def tail(t):
        return mp.betainc(half, 0.5, 0, degrees / (degrees + t**2), regularized=True) / 2 - level

    return mp.findroot(tail, mpf(float(stats.t.isf(float(level), degrees))))


def nearly_power(groups, size, deviation, level, two_sided, gain):
    """The power from SciPy's noncentral t distribution."""
    degrees = groups * (size - 1)
    critical = stats.t.isf(level / (2 if two_sided else 1), degrees)
    shift = gain / (deviation * np.sqrt(groups / size))
    return stats.nct.sf(critical, degrees, shift) + (stats.nct.sf(critical, degrees, -shift) if two_sided else 0)


def nearly_narrow(groups, size, deviation, level, width):
    """The chance of a narrow interval from SciPy's chi-squared distribution."""
    degrees = groups * (size - 1)
    critical = stats.t.isf(level / 2, degrees)
    return stats.chi2.cdf(degrees * (width / (2 * critical * deviation)) ** 2 * size / groups, degrees)


def nearly_success(groups, size, deviation, level, gain, gain_deviation, matters):
    """The average of that power over the plausible gains."""
    scale = deviation * np.sqrt(groups / size)
    last = gain + 9 * gain_deviation
    points = [p for p in (scale, 2 * scale, 4 * scale, 8 * scale, 16 * scale, gain) if matters < p < last]
    return integrate.quad(
        lambda g: stats.norm.pdf(g, gain, gain_deviation) * nearly_power(groups, size, deviation, level, False, g),
        matters,
        last,
        points=points,
        epsabs=1e-12,
        epsrel=1e-12,
        limit=500,
    )[0]


def nearly_moments(groups, size, deviation, level, two_sided, gain):
    """The wrong sign rate and the exaggeration, from an integral over the standard deviation that the study finds."""
    degrees = groups * (size - 1)
    error = deviation * np.sqrt(groups / size)
    critical = stats.t.isf(level / (2 if two_sided else 1), degrees)

    def average(function):
        middle = [1 + step / np.sqrt(2 * degrees) for step in (-6, -3, 0, 3, 6)]
        scale = 1 / np.sqrt(degrees)
        last = stats.chi.isf(1e-18, degrees, scale=scale)
        return integrate.quad(
            lambda u: stats.chi.pdf(u, degrees, scale=scale) * function(critical * u),
            0,
            last,
            points=[p for p in middle if 0 < p < last],
            epsabs=1e-13,
            epsrel=1e-12,
            limit=500,
        )[0]

    def moment(shift):
        return average(lambda c: shift * special.ndtr(shift - c) + stats.norm.pdf(c - shift))

    shift = gain / error
    gains = average(lambda c: special.ndtr(shift - c))
    losses = average(lambda c: special.ndtr(-shift - c)) if two_sided else 0
    total = moment(shift) + (moment(-shift) if two_sided else 0)
    return losses / (gains + losses), total / (gains + losses) / shift


def agree(what, value, other, tolerance=1e-10):
    if not abs(float(value) - float(other)) <= tolerance * max(1, abs(float(other))):
        raise SystemExit(f"{what}: mpmath gives {float(value)!r} and SciPy gives {float(other)!r}.")


def find_size(what, target, ceiling, probability, nearly):
    """The first size that reaches the target. SciPy finds it, and mpmath confirms it and the size below."""
    found = {"status": "found", "size": None, "probability": None, "probabilityOneSmaller": None, "ceiling": ceiling}
    largest = None if target < ceiling and nearly(LARGEST_SIZE) >= target else LARGEST_SIZE
    if largest:
        found["status"] = "largestSizeTooSmall" if target < ceiling else "outOfReach"
        found["probability"] = probability(largest)
        if found["probability"] >= target:
            raise SystemExit(f"{what}: the largest size reaches the target.")
        agree(what, found["probability"], nearly(largest), 1e-9)
        return found

    low, high = SMALLEST_SIZE - 1, LARGEST_SIZE
    while high - low > 1:
        middle = (low + high) // 2
        low, high = (low, middle) if nearly(middle) >= target else (middle, high)

    found["size"], found["probability"] = high, probability(high)
    agree(what, found["probability"], nearly(high))
    if high > SMALLEST_SIZE:
        found["probabilityOneSmaller"] = probability(low)
        agree(what, found["probabilityOneSmaller"], nearly(low))
    if found["probability"] < target or (found["probabilityOneSmaller"] or 0) >= target:
        raise SystemExit(f"{what}: {high} is not the first size that reaches the target.")
    return found


def calculate(name, inputs):
    groups, two_sided = GROUPS[inputs["design"]], inputs["claim"] == "gainOrLoss"
    level, size, gain = inputs["level"], inputs["size"], inputs["gain"]
    deviation, gain_deviation = inputs["standardDeviation"], inputs["gainStandardDeviation"]
    target, larger_deviation = mpf(inputs["targetPercent"]) / 100, mpf(deviation) * 6 / 5

    def test(size, deviation=deviation):
        return Test(groups, size, deviation, level, two_sided)

    def nearly(size, deviation=deviation, gain=gain):
        return nearly_power(groups, size, deviation, level, two_sided, gain)

    planned = test(size)
    gains, losses = planned.sides(mpf(gain))
    power = gains + losses
    wrong, exaggeration = losses / power, sum(planned.sides(mpf(gain), 1)) / power / gain
    agree(f"{name}, power", power, nearly(size))
    other_wrong, other_exaggeration = nearly_moments(groups, size, deviation, level, two_sided, gain)
    agree(f"{name}, wrong sign", wrong, other_wrong)
    agree(f"{name}, exaggeration", exaggeration, other_exaggeration)

    agree(f"{name}, critical value", planned.critical, stats.t.isf(float(planned.level), planned.degrees))

    # Without a gain, the power is the level. This checks the critical value, which has a formula of its own.
    if abs(planned.power(0) - mpf(level)) > mpf(10) ** -20:
        raise SystemExit(f"{name}: without a gain, the power is not the level.")

    start = planned.error * (planned.critical + mpf(float(special.ndtri(float(target)))))
    smallest = mp.findroot(lambda g: planned.power(g) - target, (start, 1.01 * start), tol=mpf(10) ** -22)
    agree(f"{name}, smallest gain", target, nearly(size, gain=float(smallest)))

    larger = test(size, larger_deviation).power(gain)
    agree(f"{name}, larger spread", larger, nearly(size, deviation=float(larger_deviation)))

    expected = {
        "standardError": planned.error,
        "degreesOfFreedom": planned.degrees,
        "criticalEstimate": planned.critical * planned.error,
        "power": power,
        "wrongSignRate": wrong,
        "exaggeration": exaggeration,
        "smallestGain": smallest,
        "powerWithLargerSpread": larger,
        "probabilityOfSuccess": None,
        "shareTooSmall": mpf(0),
        "probabilityOfNarrowInterval": None,
        "sizeForPower": find_size(f"{name}, size for power", target, mpf(1), lambda n: test(n).power(gain), nearly),
        "sizeForSuccess": None,
        "sizeForNarrowInterval": None,
    }
    if two_sided:
        width = inputs["narrowWidth"]

        def nearly_narrow_at(size):
            return nearly_narrow(groups, size, deviation, level, width)

        expected["probabilityOfNarrowInterval"] = planned.narrow(width)
        agree(f"{name}, narrow interval", expected["probabilityOfNarrowInterval"], nearly_narrow_at(size))
        expected["sizeForNarrowInterval"] = find_size(
            f"{name}, size for a narrow interval", target, mpf(1), lambda n: test(n).narrow(width), nearly_narrow_at
        )
    if gain_deviation is not None:
        matters = inputs["gainThatMatters"]
        half = level / 2 if two_sided else level

        def success(size):
            return test(size).success(gain, gain_deviation, matters)

        def nearly_success_at(size):
            return nearly_success(groups, size, deviation, half, gain, gain_deviation, matters)

        below = mp.ncdf((mpf(matters) - mpf(gain)) / mpf(gain_deviation))
        expected["probabilityOfSuccess"] = success(size)
        agree(f"{name}, success", expected["probabilityOfSuccess"], nearly_success_at(size))
        agree(f"{name}, share too small", below, special.ndtr((matters - gain) / gain_deviation))
        expected["shareTooSmall"] = below
        expected["sizeForSuccess"] = find_size(
            f"{name}, size for success", target, 1 - below, success, nearly_success_at
        )
    return expected


def complete(case):
    return case | {"expected": rounded(calculate(case["name"], case["inputs"]))}


def rounded(value):
    """Round to the nearest double once, after all the calculations."""
    if isinstance(value, dict):
        return {key: rounded(item) for key, item in value.items()}
    return float(value) if isinstance(value, mpf) else value


def generate():
    with ProcessPoolExecutor() as pool:
        cases = list(pool.map(complete, PLANS))
    return {
        "description": DESCRIPTION,
        "source": {
            "method": "Integrals with 40 digits, rounded once to the nearest 64-bit floating-point number. SciPy's "
            "distributions and integrals agree with them.",
            "mpmath": mpmath.__version__,
            "scipy": scipy.__version__,
        },
        "limits": {"smallestSize": SMALLEST_SIZE, "largestSize": LARGEST_SIZE},
        "fields": FIELDS,
        "comparison": COMPARISON,
        "cases": cases,
    }


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--check", action="store_true", help="compare with the committed file and do not replace it")
    check = parser.parse_args().check
    text = json.dumps(generate(), indent=2) + "\n"
    if not check:
        OUTPUT.write_text(text, encoding="utf-8", newline="\n")
    elif OUTPUT.read_text(encoding="utf-8") != text:
        raise SystemExit(f"{OUTPUT.name} differs from what this script writes.")


if __name__ == "__main__":
    main()
