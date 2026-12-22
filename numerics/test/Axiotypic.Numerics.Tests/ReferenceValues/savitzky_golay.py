"""Check SciPy's Savitzky-Golay routines against independent NumPy polynomial fits."""

from importlib.metadata import version

import numpy as np
from least_squares import write
from scipy import signal


def numpy_filter(x, window, degree, derivative, delta, mode, constant):
    """Fit each window independently on a scaled grid and differentiate in physical units."""
    if window == 1:
        return x if derivative == 0 else np.zeros_like(x)
    half = window // 2
    center = (window - 1) / 2
    grid = np.arange(window) * delta
    if mode == "interp":
        starts = np.clip(np.arange(len(x)) - (window - 1) // 2, 0, len(x) - window)
        positions = np.full(len(x), center)
        positions[:half] = np.arange(half)
        positions[-half:] = np.arange(window - half, window)
    else:
        padding = dict(mirror="reflect", nearest="edge", wrap="wrap", constant="constant")
        kwargs = dict(constant_values=constant) if mode == "constant" else {}
        x = np.pad(x, ((window - 1) // 2, half), mode=padding[mode], **kwargs)
        starts = np.arange(len(x) - window + 1)
        positions = np.full(len(starts), center)

    result = []
    for start, position in zip(starts, positions, strict=True):
        fit = np.polynomial.Polynomial.fit(grid, x[start:start + window], degree)
        result.append(fit.deriv(derivative)(position * delta))
    return np.array(result)


def cases():
    rng = np.random.Generator(np.random.PCG64DXSM(12001))
    # Include a full-degree fit, derivatives beyond the fitted degree,
    # even windows, a single complete window and repeated short-signal padding.
    settings = [
        (1, 0, 0, 1, 9), (2, 1, 0, 1, 8), (2, 1, 1, 0.25, 9),
        (3, 0, 0, 1, 8), (3, 2, 1, 1.5, 3), (4, 2, 0, 1, 4),
        (4, 2, 1, 0.5, 13), (4, 3, 2, 1, 12), (5, 2, 0, 1, 23),
        (5, 2, 3, 1, 11), (6, 3, 2, 2, 18), (7, 3, 0, 1, 7),
        (7, 3, 1, 0.125, 25), (7, 3, 3, 0.5, 15), (8, 4, 1, 2, 18),
        (9, 4, 0, 1, 37), (9, 4, 4, 1, 22), (11, 5, 2, 1, 34),
        (15, 3, 0, 1, 61), (31, 4, 1, 0.75, 75), (9, 3, 0, 1, 2),
        (8, 3, 1, 1, 1), (6, 2, 0, 1, 3),
    ]
    for window, degree, derivative, delta, size in settings:
        x = rng.normal(size=size) + np.sin(np.arange(size) * 0.37)
        constant = -2.375
        name = f"w{window}-p{degree}-d{derivative}-n{size}"
        center = (window - 1) / 2
        positions = sorted({0, center, 0.25 * (window - 1), window - 1})
        weights = [signal.savgol_coeffs(window, degree, deriv=derivative, delta=delta,
                                        pos=p, use="dot") for p in positions]
        for pos, row in zip(positions, weights, strict=True):
            grid = np.arange(window) - pos
            design = np.vander(grid, degree + 1, increasing=True)
            target = np.zeros(degree + 1)
            if derivative <= degree:
                target[derivative] = float(np.prod(np.arange(1, derivative + 1))) / delta**derivative
            independent = np.linalg.lstsq(design.T, target, rcond=None)[0]
            np.testing.assert_allclose(row, independent, rtol=1e-10, atol=1e-10)

        outputs = {}
        for mode in ("interp", "nearest", "wrap", "mirror", "constant"):
            if mode == "interp" and size < window:
                continue
            filtered = signal.savgol_filter(x, window, degree, deriv=derivative,
                                            delta=delta, mode=mode, cval=constant)
            independent = numpy_filter(x, window, degree, derivative, delta, mode, constant)
            np.testing.assert_allclose(filtered, independent, rtol=2e-11, atol=2e-11)
            outputs[mode] = filtered
        yield dict(name=name, values=x, window=window, degree=degree, derivative=derivative,
                   delta=delta, constantValue=constant, positions=positions,
                   weights=np.array(weights), **outputs)


if __name__ == "__main__":
    write("savitzky_golay.json", cases(), numpy=version("numpy"), scipy=version("scipy"))
