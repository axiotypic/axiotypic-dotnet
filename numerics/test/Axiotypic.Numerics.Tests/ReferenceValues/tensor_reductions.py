"""Regenerate tensor_reductions.json with uv run --locked tensor_reductions.py."""

import json
from importlib.metadata import version
from pathlib import Path

import numpy as np
from scipy import stats


def reductions(x, axis):
    """Use NumPy's row-major result order after dropping the selected axis."""
    length = x.shape[axis]
    values = {
        "SumChecked": np.sum(x, axis),
        "Mean": np.mean(x, axis),
        "PopulationVariance": np.var(x, axis),
        "PopulationStandardDeviation": np.std(x, axis),
    }
    if length >= 2:
        values["Variance"] = np.var(x, axis, ddof=1)
        values["StandardDeviation"] = np.std(x, axis, ddof=1)
        values["PopulationSkewness"] = stats.skew(x, axis=axis, bias=True)
        values["PopulationKurtosis"] = stats.kurtosis(x, axis=axis, bias=True, fisher=True)
    if length >= 3:
        values["Skewness"] = stats.skew(x, axis=axis, bias=False)
    if length >= 4:
        values["Kurtosis"] = stats.kurtosis(x, axis=axis, bias=False, fisher=True)

    return {name: np.ravel(result).tolist() for name, result in values.items()}


def case(name, storage, view):
    # Retain the physical layout, including the unused prefix and padding.
    width = storage.itemsize
    offset = (view.ctypes.data - storage.ctypes.data) // width
    strides = [stride // width for stride in view.strides]
    return dict(name=name, data=storage.ravel().tolist(), shape=view.shape,
                offset=offset, strides=strides,
                axes=[reductions(view, axis) for axis in range(view.ndim)])


def cases():
    rng = np.random.Generator(np.random.PCG64DXSM(239))
    for name, shape in [
        ("vector", (33,)),
        ("matrix", (7, 4)),
        ("cube", (4, 5, 6)),
        ("singleton", (1, 3, 1, 2, 4)),
    ]:
        x = rng.standard_normal(shape)
        # Give singleton axes a zero stride to avoid duplicate nonzero strides.
        yield case(name, x, np.broadcast_to(x, shape))

    data = rng.uniform(-10, 10, (5, 6, 7))
    yield case("transpose", data, data.transpose(2, 0, 1))
    yield case("padded", data, data[1:, 1:5, 1::2])
    data = rng.standard_normal((2, 3, 4, 6))
    yield case("permuted-slice", data, data[:, :, 1:, ::2].transpose(1, 3, 2, 0))


def main():
    reference = dict(numpy=version("numpy"), scipy=version("scipy"), cases=list(cases()))
    # Keep numeric vectors on one line for readable diffs.
    def encode(value, depth=0):
        if isinstance(value, dict):
            items = [f'"{key}": {encode(v, depth + 1)}' for key, v in value.items()]
            start, end = "{", "}"
        elif isinstance(value, list) and value and isinstance(value[0], dict):
            items = [encode(v, depth + 1) for v in value]
            start, end = "[", "]"
        else:
            return json.dumps(value, allow_nan=False)
        pad = "\n" + "  " * depth
        return start + pad + "  " + ("," + pad + "  ").join(items) + pad + end

    Path(__file__).with_suffix(".json").write_text(
        encode(reference) + "\n", encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()
