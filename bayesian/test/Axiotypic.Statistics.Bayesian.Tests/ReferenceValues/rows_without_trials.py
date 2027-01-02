"""Writes the exact scores and standard errors that the tests of rows without trials compare with.

Run `uv run --locked rows_without_trials.py` in this directory. All rows share one chance of success, which has a beta
prior. The chance of some rows given the others is then a ratio of beta functions, so each score needs no random numbers
and no grid. The script leaves out the rows without trials before it does anything else. It also gives the standard
error that counts each of them as a unit with a score of 0, as the R package loo and ArviZ do.
"""

import json
from importlib.metadata import version
from pathlib import Path

import mpmath as mp

SUCCESSES = [2, 3, 4, 3, 5, 7, 4, 6, 8]
TRIALS = [10] * 9
# Groups 1 to 3 gain a row without trials. Groups 4 to 6 have only such rows.
GROUPS = [1, 1, 1, 2, 2, 2, 3, 3, 3]
EMPTY_ROW_GROUPS = [1, 2, 3, 4, 4, 5, 5, 6, 6]
PRIORS = {"reference": (1, 1), "candidate": (8, 2)}


def scores(prior, units):
    """The log probability of the rows of each unit, given the rows of all the other units."""

    def log_evidence(rows):
        wins = sum(SUCCESSES[row] for row in rows)
        losses = sum(TRIALS[row] for row in rows) - wins
        ways = mp.fsum(mp.log(mp.binomial(TRIALS[row], SUCCESSES[row])) for row in rows)
        return ways + mp.log(mp.beta(prior[0] + wins, prior[1] + losses) / mp.beta(*prior))

    rows = range(len(SUCCESSES))
    return [log_evidence(rows) - log_evidence([row for row in rows if row not in unit]) for unit in units]


def standard_error(values):
    mean = mp.fsum(values) / len(values)
    return mp.sqrt(len(values) * mp.fsum((value - mean) ** 2 for value in values) / (len(values) - 1))


def case(name, units, empty):
    result = {"name": name, "emptyUnits": empty}
    found = {model: scores(prior, units) for model, prior in PRIORS.items()}
    found["difference"] = [b - a for a, b in zip(found["reference"], found["candidate"], strict=True)]
    for key, values in found.items():
        result[key] = {
            "scores": [float(value) for value in values],
            "total": float(mp.fsum(values)),
            "standardError": float(standard_error(values)),
            "standardErrorWithEmptyUnits": float(standard_error(values + [mp.mpf(0)] * empty)),
        }
    return result


def main():
    mp.mp.dps = 40
    groups = [[row for row, group in enumerate(GROUPS) if group == key] for key in sorted(set(GROUPS))]
    empty_groups = len(set(EMPTY_ROW_GROUPS) - set(GROUPS))
    result = {
        "versions": {"mpmath": version("mpmath")},
        "successes": SUCCESSES,
        "trials": TRIALS,
        "groups": GROUPS,
        "emptyRowGroups": EMPTY_ROW_GROUPS,
        "priors": PRIORS,
        "cases": [
            case("rows", [[row] for row in range(len(SUCCESSES))], len(EMPTY_ROW_GROUPS)),
            case("groups", groups, empty_groups),
        ],
    }
    path = Path(__file__).with_suffix(".json")
    path.write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()
