"""Write scikit-learn's exact Gaussian process results at fixed parameters.

How scikit-learn's settings map to ours:

- Kernels.Constant(v) is ConstantKernel(v).
- Kernels.Linear(v) is ConstantKernel(v) * DotProduct(sigma_0=0). Our linear kernel has no constant term.
- Kernels.SquaredExponential(v, l) is ConstantKernel(v) * RBF(l). Both use exp(-d² / (2 l²)).
- Kernels.Exponential(v, l) is ConstantKernel(v) * Matern(l, nu=0.5). Both use exp(-d / l).
- Kernels.Matern32(v, l) is ConstantKernel(v) * Matern(l, nu=1.5). Both use (1 + t) exp(-t) with t = sqrt(3) d / l.
- Kernels.Matern52(v, l) is ConstantKernel(v) * Matern(l, nu=2.5). Both use (1 + t + t² / 3) exp(-t) with
  t = sqrt(5) d / l.
- noiseVariance is GaussianProcessRegressor's alpha. Both are variances that are added to the diagonal of the
  training covariance. scikit-learn's default alpha is 1e-10, so every fit here sets it.
- optimizer=None keeps the parameters fixed, and normalize_y=False leaves the responses as they are. Both
  programs then use a prior mean of zero.

With alpha, scikit-learn predicts the latent curve. That is our PredictLatent and PredictJointLatent. It does not
add alpha to a predicted variance. To make scikit-learn predict a new observation, a second fit puts the same
noise in the kernel as WhiteKernel(noise) and sets alpha to 0. That is our PredictObservations.
"""

import json
import warnings
from importlib.metadata import version
from pathlib import Path

import numpy as np
from sklearn.gaussian_process import GaussianProcessRegressor
from sklearn.gaussian_process.kernels import RBF, ConstantKernel, DotProduct, Matern, WhiteKernel

# scikit-learn warns when it sets a negative variance to zero. No case here should need that.
warnings.simplefilter("error")

EPSILON = np.finfo(float).eps

# Variances, except for the length scale.
KERNELS = {
    "constant": {"constant": 2.5},
    "linear": {"linear": 0.7},
    "squared-exponential": {"squaredExponential": 1.8, "lengthScale": 0.9},
    "constant+linear": {"constant": 2.5, "linear": 0.7},
    "constant+squared-exponential": {"constant": 2.5, "squaredExponential": 1.8, "lengthScale": 0.9},
    "linear+squared-exponential": {"linear": 0.7, "squaredExponential": 1.8, "lengthScale": 0.9},
    "constant+linear+squared-exponential": {
        "constant": 2.5, "linear": 0.7, "squaredExponential": 1.8, "lengthScale": 0.9,
    },
    "exponential": {"exponential": 1.8, "lengthScale": 0.9},
    "constant+linear+exponential": {"constant": 2.5, "linear": 0.7, "exponential": 1.8, "lengthScale": 0.9},
    "matern32": {"matern32": 1.8, "lengthScale": 0.9},
    "constant+linear+matern32": {"constant": 2.5, "linear": 0.7, "matern32": 1.8, "lengthScale": 0.9},
    "matern52": {"matern52": 1.8, "lengthScale": 0.9},
    "constant+linear+matern52": {"constant": 2.5, "linear": 0.7, "matern52": 1.8, "lengthScale": 0.9},
}
NOISE_VARIANCES = {"small": 1e-4, "medium": 0.3, "large": 100.0}


def datasets():
    """Yield a name, training inputs, responses and queries. The seed only fixes the example data."""
    rng = np.random.default_rng(83)
    for name, columns, distinct, repeats in (("one-column", 1, 12, 1), ("three-columns", 3, 14, 1),
                                             ("repeated-inputs", 2, 5, 3)):
        x = np.repeat(rng.uniform(-3, 3, (distinct, columns)).round(2), repeats, axis=0)
        # Repeated inputs get different responses, because the noise is drawn for each row.
        y = (1.5 + np.sin(x).sum(axis=1) + rng.normal(0, 0.5, len(x))).round(2)
        # A training input, two points near the data, one repeat of a query and one point outside the data.
        near = rng.uniform(-3, 3, (2, columns)).round(2)
        queries = np.vstack([x[:1], near, near[:1], np.full((1, columns), 4.5)])
        yield name, x, y, queries


def covariance(parameters):
    """Build the scikit-learn kernel. Fixed bounds stop it from passing parameters through log and exp."""
    def scale(value):
        return ConstantKernel(value, constant_value_bounds="fixed")

    terms = []
    if "constant" in parameters:
        terms.append(scale(parameters["constant"]))
    if "linear" in parameters:
        terms.append(scale(parameters["linear"]) * DotProduct(sigma_0=0, sigma_0_bounds="fixed"))
    if "squaredExponential" in parameters:
        shape = RBF(parameters["lengthScale"], length_scale_bounds="fixed")
        terms.append(scale(parameters["squaredExponential"]) * shape)
    for name, smoothness in (("exponential", 0.5), ("matern32", 1.5), ("matern52", 2.5)):
        if name in parameters:
            shape = Matern(parameters["lengthScale"], length_scale_bounds="fixed", nu=smoothness)
            terms.append(scale(parameters[name]) * shape)
    return sum(terms[1:], terms[0])


def tolerances(kernel, noise, x, y, queries):
    """Bound the difference between two correct programs. README.md derives the bounds."""
    n = len(y)
    training = kernel(x) + noise * np.eye(n)
    condition = float(np.linalg.cond(training))
    quadratic = float(y @ np.linalg.solve(training, y))
    log_pivots = np.log(np.diag(np.linalg.cholesky(training)))
    prior = kernel.diag(queries)
    unit = 2 * n * EPSILON
    limits = {
        "mean": unit * condition * np.sqrt(prior * quadratic),
        "latentVariance": unit * condition * prior,
        "observationVariance": unit * condition * (prior + noise),
        "logMarginalLikelihood": unit * (condition * (quadratic + n) / 2
                                         + np.abs(log_pivots).sum() + n * np.log(2 * np.pi) / 2),
    }
    # A comparison that could not tell a latent variance from an observation variance would prove little.
    assert max(limits["latentVariance"].max(), limits["observationVariance"].max()) < noise / 100
    # Three digits are enough for a limit, and keep the file readable.
    return condition, {
        name: np.vectorize(lambda value: float(f"{value:.2e}"))(limit).tolist() for name, limit in limits.items()
    }


def fit(kernel, alpha, x, y):
    model = GaussianProcessRegressor(kernel, alpha=alpha, optimizer=None, normalize_y=False).fit(x, y)
    # Nothing may have changed the parameters.
    assert model.kernel_ == kernel and model.alpha == alpha
    return model


def case(parameters, noise, x, y, queries):
    kernel = covariance(parameters)
    condition, limits = tolerances(kernel, noise, x, y, queries)

    latent = fit(kernel, noise, x, y)
    mean, deviation = latent.predict(queries, return_std=True)
    _, joint = latent.predict(queries, return_cov=True)
    observation = fit(kernel + WhiteKernel(noise, noise_level_bounds="fixed"), 0, x, y)
    _, observation_deviation = observation.predict(queries, return_std=True)

    return {
        "kernel": parameters,
        "noiseVariance": noise,
        "condition": float(f"{condition:.2e}"),
        "tolerance": limits,
        "mean": mean.tolist(),
        "latentVariance": (deviation**2).tolist(),
        "observationVariance": (observation_deviation**2).tolist(),
        "jointCovariance": joint.tolist(),
        "logMarginalLikelihood": float(latent.log_marginal_likelihood_value_),
    }


data = list(datasets())
document = {
    "versions": {package: version(package) for package in ("numpy", "scikit-learn", "scipy")},
    "datasets": [
        {"name": name, "x": x.tolist(), "y": y.tolist(), "queries": queries.tolist()} for name, x, y, queries in data
    ],
    "cases": [
        {"name": f"{kernel}, {size} noise, {name}", "dataset": name, **case(parameters, noise, x, y, queries)}
        for name, x, y, queries in data
        for kernel, parameters in KERNELS.items()
        for size, noise in NOISE_VARIANCES.items()
    ],
}
Path(__file__).with_name("exact_gaussian_process.json").write_text(
    json.dumps(document, indent=1, allow_nan=False) + "\n", encoding="utf-8", newline="\n"
)
