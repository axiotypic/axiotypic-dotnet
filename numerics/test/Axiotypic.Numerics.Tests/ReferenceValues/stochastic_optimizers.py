"""Regenerate stochastic_optimizers.json with uv run --locked stochastic_optimizers.py."""

import json
from importlib.metadata import version
from pathlib import Path

import numpy as np
from scipy import linalg, optimize, special


def gradient(x, y, point, logistic):
    def loss(p):
        scores = x @ p
        if logistic:
            return np.mean(np.logaddexp(0, scores) - y * scores)
        return np.mean((scores - y) ** 2) / 2

    def derivative(p):
        scores = x @ p
        residual = (special.expit(scores) if logistic else scores) - y
        return (x.T @ residual) / len(y)

    if not optimize.check_grad(loss, derivative, point) <= 1e-6:
        raise RuntimeError("Gradient disagrees with finite differences.")
    return derivative(point)


def trajectory(dtype, logistic, method, x, y, start, batches):
    # Direct uncorrected moments and explicit powers, independent of the
    # normalized recurrence and root mean squares in the implementation.
    p = start.astype(dtype)
    first = np.zeros(len(p))
    second = np.zeros(len(p))
    steps = []
    for t, rows in enumerate(batches, 1):
        g = gradient(x[rows], y[rows], p.astype(np.float64), logistic).astype(dtype).astype(np.float64)
        g[2] = 0.0  # Freeze one coefficient. The raw gradient at that coordinate can be nonzero.
        norm = linalg.norm(g)
        limit = 0.25
        rate = 0.05 if t <= 3 else 0.0125
        if norm > limit:
            g *= limit / norm
        if method == "adam":
            first = 0.9 * first + 0.1 * g
            second = 0.999 * second + 0.001 * g**2
            update = (first / (1 - 0.9**t)) / (np.sqrt(second / (1 - 0.999**t)) + 1e-8)
        else:
            first = (0.8 if method == "momentum" else 0.0) * first + g
            update = first
        p = (p - rate * update).astype(dtype)
        steps.append(dict(norm=norm, point=p.tolist()))
    model = "logistic" if logistic else "gaussian"
    return dict(name=f"{model}-{method}-{dtype.__name__}", logistic=logistic, method=method,
                single=dtype == np.float32, steps=steps)


def main():
    rng = np.random.Generator(np.random.PCG64DXSM(175))
    x = rng.integers(-8, 9, size=(11, 4)) / 4.0
    x[:, 0] = 1
    response = rng.integers(-8, 9, size=len(x)) / 4.0
    labels = (response >= 0).astype(np.float64)
    start = np.array([0.5, -0.25, 0.125, 0.0])
    batches = []
    for _ in range(3):
        order = rng.permutation(len(x))
        batches.extend(order[i:i + 4] for i in range(0, len(x), 4))
    cases = [trajectory(dtype, logistic, method, x, labels if logistic else response, start, batches)
             for dtype in (np.float64, np.float32) for logistic in (False, True)
             for method in ("sgd", "momentum", "adam")]
    data = dict(numpy=version("numpy"), scipy=version("scipy"), features=x.tolist(), start=start.tolist(),
                response=response.tolist(), labels=labels.tolist(), batches=[b.tolist() for b in batches], cases=cases)
    Path(__file__).with_suffix(".json").write_text(
        json.dumps(data, indent=2, allow_nan=False) + "\n", encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()
