"""Writes inverse_response.json, which InverseReferenceTests compares with. README.md says how to run this.

The ends of each confidence set come from the test itself. The script scans transformed doses from minus to plus
infinity for those where the test changes its decision, and bisects each to 50 digits. It does not solve the quadratic
equation that the library uses. The dose data are synthetic.
"""

import json
from importlib.metadata import version
from pathlib import Path

from extended_models import LINKS, read, solve
from mpmath import mp, mpf

# Twelve doses with ten subjects each.
DOSES = [0.05, 0.08, 0.11, 0.15, 0.2, 0.26, 0.33, 0.41, 0.5, 0.65, 0.8, 1.1]
RESPONDED = [0, 1, 0, 2, 3, 4, 3, 6, 7, 8, 8, 10]
WEAK = [3, 4, 3, 5, 3, 4, 5, 4, 3, 5, 5, 4]

# The number of points of the scan.
POINTS = 4000


def fit(link, response):
    case = {
        "model": "binomial",
        "link": link,
        "predictors": [[mp.log(mpf(repr(dose))) for dose in DOSES]],
        "response": response,
        "trials": [10] * len(DOSES),
    }
    beta, (_, information, _) = solve(case, read(case))
    unit = information**-1
    return [beta[0], beta[1], unit[0, 0], unit[0, 1], unit[1, 1]]


def accepts(line, target, critical, w):
    """Whether the test accepts a transformed dose."""
    a, b, first, joint, second = line
    return abs(a + b * w - target) <= critical * mp.sqrt(first + 2 * w * joint + w * w * second)


def find_ends(line, target, critical):
    """Return the ranges of accepted transformed doses. None stands for an infinite limit."""

    # The angle turns every number into one between two finite limits.
    def test(angle):
        return accepts(line, target, critical, mp.tan(angle))

    angles = [mp.pi * (mpf(2 * i + 1) / (2 * POINTS) - mpf(1) / 2) for i in range(POINTS)]
    decisions = [test(angle) for angle in angles]
    ranges, start = [], None
    for i in range(1, POINTS):
        if decisions[i] == decisions[i - 1]:
            continue
        low, high = angles[i - 1], angles[i]
        for _ in range(180):
            middle = (low + high) / 2
            low, high = (middle, high) if test(middle) == decisions[i - 1] else (low, middle)
        if decisions[i]:
            start = mp.tan(low)
        else:
            ranges.append([start, mp.tan(low)])
            start = None
    if decisions[-1]:
        ranges.append([start, None])
    return ranges


def describe(name, link, response, probability, level):
    line = fit(link, response)
    target = LINKS[link][0](mpf(probability))
    critical = mp.sqrt(2) * mp.erfinv(mpf(level))
    a, b, first, joint, second = line
    w = (target - a) / b
    # The derivatives of the solution by the intercept and by the slope.
    gradient = (-1 / b, -w / b)
    error = mp.sqrt(gradient[0] ** 2 * first + 2 * gradient[0] * gradient[1] * joint + gradient[1] ** 2 * second)
    dose = mp.exp(w)
    return {
        "name": name,
        "link": link,
        "response": response,
        "probability": probability,
        "level": level,
        "line": [float(v) for v in line],
        "target": float(target),
        "critical": float(critical),
        "estimate": [float(v) for v in (w, error, dose, dose * error)],
        "transformed": [float(mp.exp(w - critical * error)), float(mp.exp(w + critical * error))],
        "original": [float(max(0, dose - critical * dose * error)), float(dose + critical * dose * error)],
        "fieller": [[None if v is None else float(v) for v in ends] for ends in find_ends(line, target, critical)],
    }


def main():
    cases = [
        describe("half of the subjects with a logit link", "logit", RESPONDED, "0.5", "0.99"),
        describe("half of the subjects with a probit link", "probit", RESPONDED, "0.5", "0.99"),
        describe("half of the subjects with a cloglog link", "cloglog", RESPONDED, "0.5", "0.99"),
        describe("one in ten with a logit link", "logit", RESPONDED, "0.1", "0.95"),
        describe("one in ten with a probit link", "probit", RESPONDED, "0.1", "0.95"),
        describe("beyond the doses with a logit link", "logit", RESPONDED, "0.999", "0.9"),
        describe("beyond the doses with a probit link", "probit", RESPONDED, "0.999", "0.9"),
        describe("a weak slope with two ranges", "logit", WEAK, "0.8", "0.9"),
        describe("a weak slope that excludes no dose", "logit", WEAK, "0.5", "0.99"),
        describe("a weak slope with an interval", "logit", WEAK, "0.5", "0.3"),
    ]
    document = {"versions": {"mpmath": version("mpmath")}, "doses": DOSES, "cases": cases}
    text = json.dumps(document, indent=1, allow_nan=False) + "\n"
    Path(__file__).with_name("inverse_response.json").write_text(text, encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()
