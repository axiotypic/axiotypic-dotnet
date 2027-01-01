"""Write held-out probabilities for visits with gaps, sites and three outcomes, from 60-digit arithmetic.

Every fold fills the gaps with the mean of its own training rows, standardizes the hours and gives an indicator to each
site that it saw, except the first. A site that only the test rows have gets no indicator, so it counts as the first.
scikit-learn does the same with a pipeline of its own transforms and LogisticRegression.
"""

import json
import warnings
from decimal import Context, Decimal, localcontext
from importlib.metadata import version
from pathlib import Path

import numpy as np
from multinomial import DIGITS, exact_fit, peer, probabilities
from sklearn.compose import make_column_transformer
from sklearn.impute import SimpleImputer
from sklearn.metrics import log_loss
from sklearn.model_selection import PredefinedSplit, cross_val_predict
from sklearn.pipeline import make_pipeline
from sklearn.preprocessing import OneHotEncoder, StandardScaler

PEOPLE, VISITS, FOLDS = 9, 4, 3
PENALTIES = [30.0, 1.0, 0.03]
CLASSES = ["late", "missed", "on time"]


def visits():
    """Return the hours, sites, people, folds and outcomes. The seed only fixes the example data."""
    rng = np.random.default_rng(1490)
    people = np.tile(np.arange(PEOPLE), VISITS)
    folds = people % FOLDS
    hours = rng.integers(0, 17, len(people)) / 2
    sites = np.array(["A", "B", "C"])[(people + rng.integers(0, 2, len(people))) % 3]
    # One person goes to a site of their own, so the fits without them never see it.
    sites[(people == 4) & (np.arange(len(people)) > PEOPLE)] = "D"
    scores = np.column_stack([0.8 * (hours - 4), 2.0 * (sites == "B") + 0.5, 0.8 * (4 - hours)])
    outcomes = (scores + rng.gumbel(size=scores.shape)).argmax(axis=1)
    # Nobody in the last fold missed a visit, so its test rows lack a class.
    outcomes[(folds == 2) & (outcomes == 1)] = 0
    hours[rng.choice(len(people), 6, replace=False)] = np.nan
    return hours, sites, people, folds, outcomes


def encode(hours, sites, train, rows):
    """Prepare some rows with what the training rows show. The hours stay in their own unit."""
    known = [Decimal(value) for value in hours[train].tolist() if value == value]
    fill = sum(known) / len(known)
    seen = sorted(set(sites[train].tolist()))[1:]
    return np.array([[fill if hour != hour else Decimal(hour), *(Decimal(site == level) for level in seen)]
                     for hour, site in zip(hours[rows].tolist(), sites[rows].tolist(), strict=True)], dtype=object)


def held_out(hours, sites, folds, outcomes, penalty):
    result = np.empty((len(outcomes), len(CLASSES)))
    for fold in range(FOLDS):
        train, test = np.flatnonzero(folds != fold), np.flatnonzero(folds == fold)
        x = encode(hours, sites, train, train)
        # Dividing the hours by their standard deviation is the same as multiplying their penalty by the variance.
        mean = sum(x[:, 0]) / len(x)
        variance = sum((value - mean) ** 2 for value in x[:, 0]) / len(x)
        penalties = [Decimal(penalty) * variance, *[Decimal(penalty)] * (x.shape[1] - 1)]
        intercepts, slopes, _ = exact_fit(x, outcomes[train], len(CLASSES), penalties)
        result[test] = probabilities(encode(hours, sites, train, test), intercepts, slopes)
    return result


def check(hours, sites, folds, outcomes, penalty, expected):
    transform = make_column_transformer((make_pipeline(SimpleImputer(), StandardScaler()), [0]),
                                        (OneHotEncoder(drop="first", handle_unknown="ignore"), [1]))
    x = np.array([[hour, site] for hour, site in zip(hours.tolist(), sites.tolist(), strict=True)], dtype=object)
    with warnings.catch_warnings():
        # It warns that an unknown site has the same values as the first one.
        warnings.simplefilter("ignore", UserWarning)
        found = cross_val_predict(make_pipeline(transform, peer(penalty)), x, outcomes, cv=PredefinedSplit(folds),
                                  method="predict_proba")
    np.testing.assert_allclose(found, expected, atol=1e-7)


def main():
    hours, sites, people, folds, outcomes = visits()
    assert set(outcomes[folds == 2].tolist()) == {0, 2}
    assert set(sites[folds == 1].tolist()) - set(sites[folds != 1].tolist()) == {"D"}
    assert all(set(outcomes[folds != fold].tolist()) == {0, 1, 2} for fold in range(FOLDS))
    plans = []
    with localcontext(Context(DIGITS)):
        for penalty in PENALTIES:
            rows = held_out(hours, sites, folds, outcomes, penalty)
            check(hours, sites, folds, outcomes, penalty, rows)
            plans.append({"penalty": penalty, "log_loss": float(log_loss(outcomes, rows)),
                          "probabilities": rows.ravel().tolist()})
    result = {
        "versions": {package: version(package) for package in ("numpy", "scikit-learn", "scipy")},
        "hours": [None if value != value else value for value in hours.tolist()],
        "sites": sites.tolist(), "people": people.tolist(), "folds": folds.tolist(),
        "outcomes": [CLASSES[label] for label in outcomes.tolist()], "classes": CLASSES,
        "best": int(np.argmin([plan["log_loss"] for plan in plans])),
    }
    lines = [f"  {json.dumps(name)}: {json.dumps(value, allow_nan=False)}" for name, value in result.items()]
    lines.append('  "plans": [\n    ' + ",\n    ".join(json.dumps(plan, allow_nan=False) for plan in plans) + "\n  ]")
    Path(__file__).with_suffix(".json").write_text("{\n" + ",\n".join(lines) + "\n}\n", encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()
