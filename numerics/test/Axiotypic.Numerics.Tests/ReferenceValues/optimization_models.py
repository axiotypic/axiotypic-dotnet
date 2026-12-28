"""Generate optimization_models.json with uv run --locked optimization_models.py."""

import json
from importlib.metadata import version
from pathlib import Path

import numpy as np
from scipy import optimize, special, stats

x = np.array([-2.1, -1.6, -1.0, -0.8, -0.5, 0, 0.2, 0.4, 0.8, 1.6, 1.9, 2.4])
design = np.column_stack((np.ones_like(x), x))


def gaussian():
    # Optimize in log standard deviation. The Gaussian MLE divides RSS by n.
    y = np.array([1.4, 1.0, 1.7, 2.1, 0.8, 2.7, 2.4, 1.8, 2.9, 3.3, 3.0, 4.2])
    beta = np.linalg.lstsq(design, y, rcond=None)[0]
    residual = y - design @ beta
    sigma = np.sqrt(np.mean(residual**2))
    objective = -stats.norm.logpdf(y, loc=design @ beta, scale=sigma).sum()
    return dict(name="gaussian", y=y.tolist(), point=[*beta, np.log(sigma)], value=objective)


def logistic(name, y, penalty):
    # Solve the score equations independently of the optimizer under test.
    def score(beta):
        return design.T @ (special.expit(design @ beta) - y) + [0, penalty * beta[1]]

    fit = optimize.root(score, np.zeros(2), tol=1e-12)
    np.testing.assert_allclose(score(fit.x), 0, atol=1e-12)
    eta = design @ fit.x
    loss = np.logaddexp(0, eta).sum() - y @ eta + penalty * fit.x[1]**2 / 2
    return dict(name=name, y=y.tolist(), penalty=penalty, point=fit.x.tolist(), value=loss)


def poisson():
    # Counts that roughly double at each step, with a log link. The loss omits the log-factorial constant.
    x = np.arange(6)
    y = np.array([1, 2, 4, 7, 16, 30])
    design = np.column_stack((np.ones_like(x), x))

    def score(beta):
        return design.T @ (np.exp(design @ beta) - y)

    fit = optimize.root(score, np.linalg.lstsq(design, np.log(y), rcond=None)[0], tol=1e-12)
    np.testing.assert_allclose(score(fit.x), 0, atol=1e-11)
    eta = design @ fit.x
    return dict(x=x.tolist(), y=y.tolist(), point=fit.x.tolist(), value=np.exp(eta).sum() - y @ eta)


binary = np.array([0, 0, 1, 0, 1, 0, 0, 1, 0, 1, 1, 1])
document = {
    "versions": {package: version(package) for package in ("numpy", "scipy")},
    "x": x.tolist(),
    "models": [
        gaussian(),
        logistic("logistic", binary, 0.0),
        logistic("ridge-logistic", binary, 2.5),
        logistic("separated", (x > 0).astype(int), 0.1),
    ],
    "poisson": poisson(),
}
Path(__file__).with_name("optimization_models.json").write_text(
    json.dumps(document, indent=1, allow_nan=False) + "\n", encoding="utf-8", newline="\n"
)
