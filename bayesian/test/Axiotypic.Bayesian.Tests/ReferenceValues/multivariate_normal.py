"""Generate joint densities and derivatives with uv run --locked multivariate_normal.py."""

import json
from importlib.metadata import version
from pathlib import Path

from mpmath import mp
from scipy.stats import multivariate_normal

ROWS = [
    [0.5, -1.2, 0.25],
    [1.1, 0.3, -0.4],
    [-0.4, None, 1.2],
    [None, -0.2, None],
    [None, 0.9, -0.1],
    [1.4, None, 0.7],
    [None, None, None],
]


def model(x, factors):
    # For LKJ(2), (1 + partial correlation) / 2 has a symmetric beta law.
    # Include the change of variables from each logit.
    shapes = [2] if factors else [2.5, 2.5, 2]
    p = [1 / (1 + mp.exp(-t)) for t in x[-len(shapes) :]]
    prior = sum(a * mp.log(u * (1 - u)) - mp.log(mp.beta(a, a)) for u, a in zip(p, shapes, strict=True))
    r = [2 * u - 1 for u in p]
    d = mp.diag(x[3:6])
    if factors:
        a, b, c, e = x[6:10]
        loadings = mp.matrix([[a, 0], [b, c], [0, e]])
        phi = mp.matrix([[1, r[0]], [r[0], 1]])
        return prior, loadings * phi * loadings.T + d

    a, b, partial = r
    c = a * b + partial * mp.sqrt((1 - a**2) * (1 - b**2))
    return prior, d * mp.matrix([[1, a, b], [a, 1, c], [b, c, 1]]) * d


def density(x, factors, rows, check=False):
    total, covariance = model(x, factors)
    for row in rows:
        present = [i for i, value in enumerate(row) if value is not None]
        if not present:
            continue
        residual = mp.matrix([mp.mpf(row[i]) - x[i] for i in present])
        sub = mp.matrix([[covariance[i, j] for j in present] for i in present])
        quadratic = (residual.T * mp.lu_solve(sub, residual))[0]
        term = -(len(present) * mp.log(2 * mp.pi) + mp.log(mp.det(sub)) + quadratic) / 2
        if check:
            other = multivariate_normal.logpdf(list(map(float, residual)), cov=sub.tolist())
            if abs(other - float(term)) > 1e-12:
                raise ValueError(f"SciPy disagrees for {row}")
        total += term
    return total


def case(factors, rows):
    values = [0.3, -0.5, 0.8, 0.6, 1.7, 0.9]
    values += [1.1, -0.7, 0.5, 0.9, -0.8] if factors else [0.7, -1.1, 0.3]
    x = list(map(mp.mpf, values))
    gradient = [
        mp.diff(lambda t, i=i: density([*x[:i], t, *x[i + 1 :]], factors, rows), value)
        for i, value in enumerate(x)
    ]
    return {
        "name": ("loadings" if factors else "scales") + (" complete" if len(rows) == 2 else " missing"),
        "position": values,
        "rows": rows,
        "density": float(density(x, factors, rows, check=True)),
        "gradient": list(map(float, gradient)),
    }


mp.dps = 60
data = {
    "mpmath": version("mpmath"),
    "scipy": version("scipy"),
    "cases": [case(factors, rows) for factors in [False, True] for rows in [ROWS[:2], ROWS]],
}
Path(__file__).with_suffix(".json").write_text(json.dumps(data, indent=2) + "\n", encoding="utf-8")
