"""The models of Models.cs, declared in PyMC with the same names, order and priors."""

import numpy as np
import pymc as pm
import pytensor.tensor as pt


def build(name, data):
    """Return the PyMC model called name."""
    with pm.Model() as model:
        MODELS[name]({key: np.asarray(value) for key, value in data.items()})
    return model


def schools(data):
    mu = pm.Normal("mu", 0, 5)
    tau = pm.HalfCauchy("tau", 5)
    z = pm.Normal("z", 0, 1, shape=8)
    pm.Normal("y", mu + tau * z, data["sigma"], observed=data["y"])


def radon(data):
    counties = int(data["county"].max()) + 1
    intercept = pm.Normal("intercept", 0, 2)
    slope = pm.Normal("slope", 0, 2)
    intercept_sd = pm.HalfNormal("intercept_sd", 1)
    slope_sd = pm.HalfNormal("slope_sd", 1)
    u = pm.Normal("u", 0, 1, shape=counties)
    v = pm.Normal("v", 0, 1, shape=counties)
    noise = pm.HalfNormal("noise", 1)
    level = intercept + intercept_sd * u
    effect = slope + slope_sd * v
    mean = level[data["county"]] + effect[data["county"]] * data["floor"]
    pm.Normal("y", mean, noise, observed=data["y"])


def logistic(data):
    beta = pm.Normal("beta", 0, 1, shape=data["x"].shape[1])
    pm.Bernoulli("y", logit_p=data["x"] @ beta, observed=data["y"])


def items(data):
    mean = pm.Normal("mean", 0, 1)
    ability_sd = pm.HalfNormal("ability_sd", 1)
    difficulty_sd = pm.HalfNormal("difficulty_sd", 1)
    ability = pm.Normal("ability", 0, 1, shape=int(data["pupils"]))
    difficulty = pm.Normal("difficulty", 0, 1, shape=int(data["items"]))
    eta = mean + (ability_sd * ability)[data["pupil"]] - (difficulty_sd * difficulty)[data["item"]]
    pm.Bernoulli("y", logit_p=eta, observed=data["y"])


def visits(data):
    intercept = pm.Normal("intercept", 0, 2)
    beta = pm.Normal("beta", 0, 1, shape=data["x"].shape[1])
    clinic_sd = pm.HalfNormal("clinic_sd", 1)
    u = pm.Normal("u", 0, 1, shape=int(data["clinics"]))
    precision = pm.LogNormal("precision", 1, 1)
    log = (intercept + clinic_sd * u)[data["clinic"]] + data["x"] @ beta
    pm.NegativeBinomial("y", mu=pt.exp(log), alpha=precision, observed=data["y"])


def growth(data):
    age = data["age"]
    early = pm.Beta("early", 2, 10)
    late = pm.Beta("late", 5, 2)
    position = pm.Beta("position", 3, 3)
    amplitude = pm.HalfNormal("amplitude", 0.5)
    process = pm.gp.HSGP(m=[28], L=[128], cov_func=amplitude**2 * pm.gp.cov.ExpQuad(1, ls=8 + 32 * position))
    # The ages run from 24 to 96, so PyMC centers the waves at 60 as Models.cs does.
    waves, root = process.prior_linearized(age[:, None])
    z = pm.Normal("departure.z", 0, 1, shape=28)
    concentration = pm.LogNormal("concentration", np.log(10), 1)
    start = pm.math.logit(early)
    slope = (pm.math.logit(late) - start) / 72
    eta = start + slope * (age - 24) + waves @ (root * z)
    pm.BetaBinomial(
        "score",
        alpha=pm.math.sigmoid(eta) * concentration,
        beta=pm.math.sigmoid(-eta) * concentration,
        n=int(data["words"]),
        observed=data["score"],
    )


def curve(data):
    length = pm.Gamma("length", 3, 2)
    amplitude = pm.HalfNormal("amplitude", 2)
    noise = pm.HalfNormal("noise", 1)
    process = pm.gp.Marginal(cov_func=amplitude**2 * pm.gp.cov.ExpQuad(1, ls=length))
    # PyMC adds a jitter of 1e-6 by default. Without it the two densities are the same function.
    process.marginal_likelihood("y", X=data["x"][:, None], y=data["y"], sigma=noise, jitter=0.0)


def volatility(data):
    start = pm.Normal("start", 0, 1)
    step = pm.Exponential("step", 10)
    freedom = pm.Exponential("freedom", 0.1)
    z = pm.Normal("z", 0, 1, shape=len(data["y"]))
    pm.StudentT("y", nu=freedom, mu=0, sigma=pt.exp(start + step * pt.cumsum(z)), observed=data["y"])


MODELS = {
    "schools": schools,
    "radon": radon,
    "logistic": logistic,
    "items": items,
    "visits": visits,
    "growth": growth,
    "curve": curve,
    "volatility": volatility,
}
