"""Generate losses.json with uv run --locked losses.py."""

import json
from importlib.metadata import version
from pathlib import Path

import numpy as np
from scipy import special


def batch(dtype, rows, classes):
    rng = np.random.Generator(np.random.Philox(318 + rows))
    # Round only the input and output buffers to the storage type.
    scores = rng.normal(size=rows).astype(dtype).astype(float)
    targets = rng.normal(size=rows).astype(dtype).astype(float)
    binary = rng.integers(2, size=rows)
    logits = rng.normal(size=(rows, classes)).astype(dtype).astype(float)
    labels = rng.integers(classes, size=rows)
    signed = 2 * binary - 1
    selected = (np.arange(rows), labels)
    softmax = special.softmax(logits, axis=1)
    softmax[selected] -= 1

    def reference(loss, gradient):
        return dict(value=float(loss.sum()), gradient=gradient.ravel().tolist())

    residual = scores - targets
    return dict(
        name=f"{dtype.__name__}-{rows}x{classes}",
        single=dtype == np.float32,
        scores=scores.tolist(),
        targets=targets.tolist(),
        binary=binary.tolist(),
        logits=logits.ravel().tolist(),
        labels=labels.tolist(),
        squared=reference(0.5 * residual**2, residual),
        logistic=reference(-special.log_expit(signed * scores), special.expit(scores) - binary),
        multiclass=reference(-special.log_softmax(logits, axis=1)[selected], softmax),
    )


cases = [batch(dtype, rows, classes) for dtype in (np.float64, np.float32)
         for rows, classes in [(1, 2), (3, 5), (7, 3)]]
data = dict(numpy=version("numpy"), scipy=version("scipy"), cases=cases)
Path(__file__).with_suffix(".json").write_text(
    json.dumps(data, indent=2, allow_nan=False) + "\n", encoding="utf-8", newline="\n"
)
