"""Writes study-designer-simulation.json, the cases that any version of Study Designer can check itself against.

Run `uv run --locked study_designer_simulation.py` in this directory. NumPy gives the random words, and mpmath does the
rest with 50 digits. Nothing here comes from the .NET libraries. README.md explains the file.
"""

import json
from importlib.metadata import version
from math import inf, nextafter
from pathlib import Path

import numpy as np
from mpmath import diff, erfinv, exp, fabs, log, mp, mpf, pi, sqrt

# The permanent number of simulated studies in RandomStreamOperation.cs.
STUDY_SIMULATION = 516
LARGEST_SEED = 2**64 - 1
SHOWN_SCORES = 3

# A double cannot hold 2^53 + 1, so a reader that stores a seed as a double gets another study.
SEED_CASES = [
    {"design": "twoGroups", "seed": 1702, "size": 70, "replicate": 0, "gain": 5.0, "gainStandardDeviation": None},
    {"design": "twoGroups", "seed": 1702, "size": 70, "replicate": 1, "gain": 5.0, "gainStandardDeviation": 3.0},
    {"design": "twoGroups", "seed": 1702, "size": 50, "replicate": 1, "gain": 5.0, "gainStandardDeviation": 3.0},
    {"design": "twoGroups", "seed": 2**53 + 1, "size": 4, "replicate": 199, "gain": 0.0, "gainStandardDeviation": None},
    {"design": "oneGroup", "seed": 0, "size": 4, "replicate": 0, "gain": 5.0, "gainStandardDeviation": None},
    {
        "design": "oneGroup",
        "seed": LARGEST_SEED,
        "size": 70,
        "replicate": 9999,
        "gain": 2.0,
        "gainStandardDeviation": 1.5,
    },
]

# No scale or prior has the default value of the app, so a model that ignores one of them fails.
TWO_GROUPS = {
    "design": "twoGroups",
    "standardDeviation": 8.0,
    "priorMean": -0.5,
    "priorStandardDeviation": 6.0,
    "usual": [-12.5, 3.25, 7.0, -4.75, 0.5],
    "changed": [1.5, 14.25, -6.0, 9.75, 4.0],
}
ONE_GROUP = {
    "design": "oneGroup",
    "standardDeviation": 4.0,
    "priorMean": 1.5,
    "priorStandardDeviation": 3.0,
    "usual": None,
    "changed": [2.5, -1.25, 6.0, 3.75],
}

# The coordinates of the sampler: the gain, the logarithm of the noise and, for two groups, the center.
MODEL_CASES = [
    (TWO_GROUPS, [5.0, 2.25, 0.5]),
    (TWO_GROUPS, [-3.5, 0.75, -6.0]),
    (TWO_GROUPS, [0.0, 4.0, 12.0]),
    (ONE_GROUP, [2.0, 1.25]),
    (ONE_GROUP, [-7.5, -0.5]),
    (ONE_GROUP, [0.0, 3.0]),
]

UNSOUND, BROKEN = "unsoundFit", "programError"
SURE, WIDE = nextafter(0.975, inf), nextafter(7.0, inf)
MIXED = [
    *[(5.0, 0.99, 6.0)] * 4,
    (-1.0, 0.98, 6.0),
    *[(2.0, 0.6, 6.5)] * 2,
    (1.0, 0.6, 8.0),
]

# Each outcome is the true gain with the probability of a gain and the width of the interval, or with the reason why
# there are none. The counts are the lowest and the highest number of studies that reach each goal.
OUTCOME_CASES = [
    {
        "name": "The probability must be above its limit, and the width may equal its limit",
        "limits": (0.975, 7.0),
        "outcomes": [(5.0, 0.975, 6.0), (5.0, SURE, 7.0), (5.0, 0.99, WIDE), (5.0, 0.5, 8.0), (5.0, 1.0, 5.0)],
        "counts": {"claims": (3, 3), "narrow": (3, 3), "narrowClaims": (2, 2), "success": (3, 3)},
    },
    {
        "name": "A claim is a success only if the true gain is above zero",
        "limits": (0.9, 5.0),
        "outcomes": [(0.0, 0.95, 4.0), (-2.0, 0.93, 4.5), (3.0, 0.96, 5.0), (1e-9, 0.92, 6.0)],
        "counts": {"claims": (4, 4), "narrow": (3, 3), "narrowClaims": (3, 3), "success": (2, 2)},
    },
    {
        "name": "Missing fits without a true gain cannot be successes",
        "limits": (0.975, 7.0),
        "outcomes": [*MIXED, (-3.0, UNSOUND), (0.0, UNSOUND)],
        "counts": {"claims": (5, 7), "narrow": (7, 9), "narrowClaims": (5, 7), "success": (4, 4)},
    },
    {
        "name": "A missing fit with a true gain could be a success",
        "limits": (0.975, 7.0),
        "outcomes": [*MIXED, (3.0, UNSOUND), (0.0, UNSOUND)],
        "counts": {"claims": (5, 7), "narrow": (7, 9), "narrowClaims": (5, 7), "success": (4, 5)},
    },
    {
        "name": "No fit has an answer",
        "limits": (0.975, 7.0),
        "outcomes": [(5.0, UNSOUND), (0.0, UNSOUND), (-1.0, UNSOUND)],
        "counts": {"claims": (0, 3), "narrow": (0, 3), "narrowClaims": (0, 3), "success": (0, 1)},
    },
    {
        "name": "A fault in the program gives no counts, even after a missing fit",
        "limits": (0.975, 7.0),
        "outcomes": [(-1.0, UNSOUND), (5.0, 0.99, 6.0), (-1.0, BROKEN)],
        "counts": None,
    },
]


def normal_quantile(probability):
    return sqrt(2) * erfinv(2 * probability - 1)


def seed_case(case):
    seed, size, gain, spread = (case[name] for name in ("seed", "size", "gain", "gainStandardDeviation"))
    entropy = (STUDY_SIMULATION << 96) | (size << 64) | seed
    source = np.random.Philox(np.random.SeedSequence(entropy, spawn_key=(case["replicate"],)))
    analysis_seed = int(source.random_raw())
    scale = mpf(10)

    def normal(mean, sd):
        word = 0
        while word == 0:
            word = int(source.random_raw()) >> 11
        return mean + sd * normal_quantile(mpf(word) / 2**53)

    truth = mpf(gain) if spread is None else normal(mpf(gain), mpf(spread))
    usual = None
    if case["design"] == "twoGroups":
        usual = [normal(-truth / 2, scale) for _ in range(size)]
        changed = [normal(truth / 2, scale) for _ in range(size)]
    else:
        changed = [normal(truth, scale) for _ in range(size)]
    return {
        **case,
        "seed": str(seed),
        "standardDeviation": float(scale),
        "analysisSeed": str(analysis_seed),
        "trueGain": float(truth),
        "firstUsual": usual and [float(score) for score in usual[:SHOWN_SCORES]],
        "firstChanged": [float(score) for score in changed[:SHOWN_SCORES]],
    }


def log_normal(x, mean, sd):
    return -log(sd) - log(2 * pi) / 2 - ((x - mean) / sd) ** 2 / 2


def log_density(data, position):
    gain, log_noise = position[:2]
    noise = exp(log_noise)
    scale = mpf(data["standardDeviation"])
    total = log_normal(gain, mpf(data["priorMean"]), mpf(data["priorStandardDeviation"]))
    # A half-normal prior has twice the density of the normal one. The last term changes the scale from the noise to its
    # logarithm.
    total += log(2) + log_normal(noise, 0, 2 * scale) + log_noise
    if data["usual"] is None:
        return total + sum(log_normal(mpf(score), gain, noise) for score in data["changed"])
    center = position[2]
    total += log_normal(center, 0, 2 * scale)
    total += sum(log_normal(mpf(score), center - gain / 2, noise) for score in data["usual"])
    return total + sum(log_normal(mpf(score), center + gain / 2, noise) for score in data["changed"])


def gradient(data, position):
    """The derivatives by hand. The caller compares them with finite differences."""
    gain, log_noise = position[:2]
    variance = exp(2 * log_noise)
    scale = mpf(data["standardDeviation"])
    center = position[2] if len(position) == 3 else mpf(0)
    share = mpf(1) / 2 if data["usual"] else mpf(1)
    changed = [mpf(score) - center - share * gain for score in data["changed"]]
    usual = [mpf(score) - center + share * gain for score in data["usual"] or []]
    by_gain = (mpf(data["priorMean"]) - gain) / mpf(data["priorStandardDeviation"]) ** 2
    by_gain += share * (sum(changed) - sum(usual)) / variance
    squares = sum(error**2 for error in changed + usual)
    by_log_noise = 1 - variance / (2 * scale) ** 2 - len(changed + usual) + squares / variance
    if not data["usual"]:
        return [by_gain, by_log_noise]
    return [by_gain, by_log_noise, -center / (2 * scale) ** 2 + sum(changed + usual) / variance]


def model_case(data, coordinates):
    position = [mpf(value) for value in coordinates]
    slopes = gradient(data, position)
    for i, slope in enumerate(slopes):
        difference = diff(lambda value, i=i: log_density(data, [*position[:i], value, *position[i + 1 :]]), position[i])
        if fabs(slope - difference) > mpf("1e-20") * (1 + fabs(slope)):
            raise SystemExit(f"A finite difference disagrees at {coordinates}.")
    names = ["gain", "noise", "center"][: len(coordinates)]
    values = [position[0], exp(position[1]), *position[2:]]
    return {
        **data,
        "parameters": {name: float(value) for name, value in zip(names, values, strict=True)},
        "coordinates": coordinates,
        "logDensity": float(log_density(data, position)),
        "gradient": [float(slope) for slope in slopes],
    }


def wilson(met, studies):
    """The ends of the 95% interval solve (p - met / studies)^2 = z^2 p (1 - p) / studies."""
    z = normal_quantile(mpf(39) / 40)
    a, b, c = studies + z**2, -(2 * met + z**2), mpf(met) ** 2 / studies
    root = sqrt(b**2 - 4 * a * c)
    return (-b - root) / (2 * a), (-b + root) / (2 * a)


def count(outcomes, claim_above, narrow_width):
    """Counts from the definitions of the goals, as a check of the counts that were written down."""
    goals = {
        "claims": (lambda probability, _: probability > claim_above, lambda _: True),
        "narrow": (lambda _, width: width <= narrow_width, lambda _: True),
        "narrowClaims": (
            lambda probability, width: probability > claim_above and width <= narrow_width,
            lambda _: True,
        ),
        "success": (lambda probability, _: probability > claim_above, lambda gain: gain > 0),
    }
    counts = {}
    for name, (met, possible) in goals.items():
        lowest = sum(1 for gain, *answer in outcomes if len(answer) == 2 and possible(gain) and met(*answer))
        unknown = sum(1 for gain, *answer in outcomes if len(answer) == 1 and possible(gain))
        counts[name] = (lowest, lowest + unknown)
    return counts


def goal(lowest, highest, studies):
    return {
        "lowestCount": lowest,
        "highestCount": highest,
        "lowestRate": lowest / studies,
        "highestRate": highest / studies,
        "wilsonLower": float(wilson(lowest, studies)[0]),
        "wilsonUpper": float(wilson(highest, studies)[1]),
    }


def outcome_case(name, limits, outcomes, counts):
    if counts is not None and count(outcomes, *limits) != counts:
        raise SystemExit(f"The counts disagree: {name}.")
    rows = []
    for gain, *answer in outcomes:
        status = "answered" if len(answer) == 2 else answer[0]
        probability, width = answer if len(answer) == 2 else (None, None)
        rows.append({"trueGain": gain, "status": status, "probabilityOfGain": probability, "intervalWidth": width})
    studies = len(outcomes)
    expected = counts and {
        "withoutAnswer": sum(row["status"] == UNSOUND for row in rows),
        "goals": {key: goal(*value, studies) for key, value in counts.items()},
    }
    return {"name": name, "claimAbove": limits[0], "narrowWidth": limits[1], "outcomes": rows, "expected": expected}


# What the file says about each section.
ABOUT = {
    "seeds": (
        "How a seed, a size and the index of a study give its data and the seed of its analysis. The random words of a"
        " study give, in this order, the seed of the analysis, the true gain if gainStandardDeviation is not null, "
        "every score of the usual group and every score of the changed group. Only the first scores of each group are "
        "here. Seeds are text, because many JSON readers round large numbers."
    ),
    "models": (
        "The log density that the sampler uses, with every constant and with the term for the change from the noise to"
        " its logarithm. The gain has the normal prior that is given. The noise has a half-normal prior and the center"
        " a normal prior with mean 0. Both have a scale of twice standardDeviation. The usual scores have the mean "
        "center - gain / 2 and the changed scores center + gain / 2, or the gain if there is one group. The "
        "coordinates are the gain, the logarithm of the noise and, for two groups, the center. The gradient is for "
        "these coordinates. The tolerance is for a value divided by its size, or by 1 if it is smaller than 1."
    ),
    "outcomes": (
        "Counts of finished studies. The lowest and highest rates show what the missing fits leave open. The Wilson "
        "limits add the error of the simulation, at the 95% level: the lower one for the lowest count and the upper "
        "one for the highest count. Nothing is expected if the program failed, because a fault is not a missing fit."
    ),
    "referenceRates": (
        "Rates of a full simulation in bayesian/samples/StudyPlanning with referenceSeed. Simulate comparisonStudies "
        "studies for each truth with comparisonSeed. The seeds differ, so the two runs are independent. With r a rate "
        "here, the middle of the lowest and highest rate must be within standardErrors * "
        "sqrt(r * (1 - r) * (1 / referenceStudies + 1 / comparisonStudies)) of r."
    ),
}


def main():
    mp.dps = 50
    result = {
        "versions": {name: version(name) for name in ("mpmath", "numpy")},
        "seeds": {
            "about": ABOUT["seeds"],
            "absoluteTolerance": 1e-12,
            "cases": [seed_case(case) for case in SEED_CASES],
        },
        "models": {
            "about": ABOUT["models"],
            "tolerance": 1e-12,
            "cases": [model_case(*case) for case in MODEL_CASES],
        },
        "outcomes": {
            "about": ABOUT["outcomes"],
            "absoluteTolerance": 1e-12,
            "cases": [outcome_case(**case) for case in OUTCOME_CASES],
        },
        "referenceRates": {
            "about": ABOUT["referenceRates"],
            "referenceStudies": 2000,
            "referenceSeed": "1702",
            "comparisonStudies": 200,
            "comparisonSeed": "1703",
            "standardErrors": 4,
            "inputs": {
                "design": "twoGroups",
                "size": 70,
                "gain": 5.0,
                "gainStandardDeviation": 3.0,
                "standardDeviation": 10.0,
                "priorMean": 0.0,
                "priorStandardDeviation": 5.0,
                "claimAbove": 0.975,
                "narrowWidth": 7.0,
            },
            "rates": {
                "falseClaims": 0.016,
                "claims": 0.801,
                "narrowClaims": 0.785,
                "narrow": 0.974,
                "success": 0.670,
                "uncertainNarrowClaims": 0.653,
            },
        },
    }
    path = Path(__file__).with_name("study-designer-simulation.json")
    path.write_text(json.dumps(result, indent=2, allow_nan=False) + "\n", encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()
