"""Regenerate reverse_mode.json with uv run --locked reverse_mode.py."""

import json
from importlib.metadata import version
from pathlib import Path

import numpy as np
from scipy import optimize, special


def case(width, seed):
    rng = np.random.Generator(np.random.Philox(seed))
    x = rng.integers(-8, 9, size=(4, width)) / 4
    w = rng.integers(-4, 5, size=(width, width)) / 8
    # A half-step shift keeps each first-layer value away from the ReLU kink.
    b = rng.integers(-4, 5, size=width) / 8 + 1 / 64
    scale = 0.25
    rows = [2, 1, 2, 0, 1]
    labels = rng.integers(width, size=len(rows))
    selected = (np.arange(len(rows)), labels)

    def forward(inputs, weights, bias, skip):
        h = np.maximum(0, inputs @ weights + bias)
        return h, h[rows] @ weights + bias + skip * inputs[rows]

    h, y = forward(x, w, b, scale)
    loss = -special.log_softmax(y, axis=1)[selected].mean()
    dy = special.softmax(y, axis=1)
    dy[selected] -= 1
    dy /= len(rows)
    dh = np.zeros_like(h)
    np.add.at(dh, rows, dy @ w.T)
    dz = dh * (h > 0)
    dx = dz @ w.T
    np.add.at(dx, rows, scale * dy)
    dw = x.T @ dz + h[rows].T @ dy
    db = dz.sum(axis=0) + dy.sum(axis=0)
    ds = (x[rows] * dy).sum()
    parameters = np.r_[w.ravel(), b, scale]
    gradient = np.r_[dw.ravel(), db, ds]

    def objective(point):
        a, m, c, s = np.split(point, [x.size, x.size + w.size, point.size - 1])
        _, logits = forward(a.reshape(x.shape), m.reshape(w.shape), c, s[0])
        return -special.log_softmax(logits, axis=1)[selected].mean()

    error = optimize.check_grad(objective, lambda _: np.r_[dx.ravel(), gradient], np.r_[x.ravel(), parameters])
    if not error <= 1e-6:
        raise RuntimeError(f"Derivative mismatch: {error}")

    return dict(
        name=f"width-{width}", width=width, rows=rows, labels=labels.tolist(),
        inputs=x.ravel().tolist(), parameters=parameters.tolist(), output=y.ravel().tolist(),
        loss=loss, seed=dy.ravel().tolist(), input_gradient=dx.ravel().tolist(), parameter_gradient=gradient.tolist(),
    )


data = dict(numpy=version("numpy"), scipy=version("scipy"), cases=[case(2, 134), case(5, 117), case(9, 120)])
Path(__file__).with_suffix(".json").write_text(
    json.dumps(data, indent=2, allow_nan=False) + "\n", encoding="utf-8", newline="\n"
)
