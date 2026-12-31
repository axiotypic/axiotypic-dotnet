"""The models of Models.cs in their standard form, and growth also in its whole-curve form, with the same priors."""

import numpy as np
import pymc as pm
import pytensor.tensor as pt


def build(name, data, form="standard"):
    """Return the PyMC model called name for one file that Study.cs wrote."""
    if form != "standard" and (name, form) != ("growth", "whole curve"):
        raise ValueError(f"There is no {name} in the form {form}.")
    group = np.asarray(data["Group"])
    groups = data["Groups"]
    x = np.asarray(data["X"])
    with pm.Model() as model:
        if name == "items":
            mean = pm.Normal("mean", 0, 1)
            s0 = pm.HalfNormal("s0", 1)
            s1 = pm.HalfNormal("s1", 1)
            v0 = pm.Normal("v0", 0, 1, shape=groups)
            v1 = pm.Normal("v1", 0, 1, shape=data["Items"])
            eta = mean + (s0 * v0)[group] - (s1 * v1)[np.asarray(data["Item"])]
            pm.Bernoulli("y", logit_p=eta, observed=np.asarray(data["Count"]))
        elif name == "linear":
            a = pm.Normal("a", 0, 2)
            b = pm.Normal("b", 0, 2)
            eta = varying(a, b, group, groups, x)
            pm.Normal("y", eta, pm.HalfNormal("noise", 1), observed=np.asarray(data["Y"]))
        elif name == "growth":
            if form == "standard":
                a = pm.Normal("a", -1, 1)
                b = pm.Normal("b", 1, 0.5)
            ell = pm.LogNormal("ell", np.log(0.8), 0.3)
            amp = pm.HalfNormal("amp", 0.5)
            w = np.arange(1, 25) * np.pi / 8
            phi = np.sin(w * (x[:, None] + 4)) / 2
            z = pm.Normal("curve.z", 0, 1, shape=24)
            weights = amp * pt.sqrt(np.sqrt(2 * np.pi) * ell) * pt.exp(-0.25 * (w * ell) ** 2)
            curve = pt.dot(phi, z * weights)
            if form == "whole curve":
                # The level and the slope of the whole curve take the place of a and b. Their priors shift to match,
                # so the model stays the same.
                center = x - x.mean()
                tilt = pt.dot(center / np.sum(center**2), curve)
                height = pt.mean(curve) - x.mean() * tilt
                a = pm.Normal("a", -1 + height, 1) - height
                b = pm.Normal("b", 1 + tilt, 0.5) - tilt
            eta = varying(a, b, group, groups, x) + curve
            p = pm.math.sigmoid(eta)
            kappa = pm.LogNormal("kappa", np.log(10), 1)
            pm.BetaBinomial("y", n=800, alpha=p * kappa, beta=(1 - p) * kappa, observed=np.asarray(data["Count"]))
        else:
            raise ValueError(name)
    return model


def varying(a, b, group, groups, x):
    """Return a + b x with a level and a slope for each group, from standard normal values."""
    s0 = pm.HalfNormal("s0", 1)
    s1 = pm.HalfNormal("s1", 1)
    rho = 2 * pm.Beta("r", 2, 2) - 1
    v0 = pm.Normal("v0", 0, 1, shape=groups)
    v1 = pm.Normal("v1", 0, 1, shape=groups)
    slope = s1 * (rho * v0 + pt.sqrt(1 - rho**2) * v1)
    return a + b * x + (s0 * v0)[group] + slope[group] * x
