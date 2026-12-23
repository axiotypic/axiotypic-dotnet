"""Write hilbert_basis.json with uv run --locked hilbert_basis.py.

mpmath calculates every value with 50 digits, and takes each argument as the exact value of its double. The script first
checks the closed forms against their definitions: the spectral density against the Fourier integral of the
kernel, the functions against the eigenvalue problem, and the derivatives against numerical ones. It stops if they
disagree.
"""

import json
from importlib.metadata import version
from math import nextafter
from pathlib import Path

from mpmath import cos, diff, erfc, exp, mp, mpf, pi, quad, sin, sqrt

mp.dps = 50


def kernel(distance, scale, variance):
    return variance * exp(-((distance / scale) ** 2) / 2)


def density(frequency, scale, variance):
    return variance * sqrt(2 * pi) * scale * exp(-((scale * frequency) ** 2) / 2)


def frequency(j, half_width):
    return j * pi / (2 * half_width)


def weight(j, half_width, scale, variance):
    return sqrt(density(frequency(j, half_width), scale, variance))


def function(j, x, center, half_width):
    return sin(frequency(j, half_width) * (x - center + half_width)) / sqrt(half_width)


def close(actual, expected, tolerance=1e-25):
    assert abs(actual - expected) <= tolerance * max(1, abs(expected)), (actual, expected)


def check_definitions():
    scale, variance, center, half_width = map(mpf, ("0.7", "1.3", "0.4", "1.9"))
    for omega in map(mpf, (0, 1, 4)):
        # The kernel is even, and it is below 1e-90 beyond 21 length scales.
        ends = [k * scale for k in range(22)]
        half = quad(lambda d, w=omega: kernel(d, scale, variance) * cos(w * d), ends)
        close(2 * half, density(omega, scale, variance))
    for j in range(1, 6):
        lower, upper = center - half_width, center + half_width
        close(function(j, lower, center, half_width), 0)
        close(function(j, upper, center, half_width), 0)
        x = center + mpf("0.3")
        second = diff(lambda t, j=j: function(j, t, center, half_width), x, 2)
        close(-second, frequency(j, half_width) ** 2 * function(j, x, center, half_width), 1e-12)
        for k in range(1, 6):
            product = quad(
                lambda t, j=j, k=k: function(j, t, center, half_width) * function(k, t, center, half_width),
                [lower, center, upper],
            )
            close(product, int(j == k))
        by_scale, by_variance = derivatives(j, half_width, scale, variance)
        close(diff(lambda s, j=j: weight(j, half_width, s, variance), scale), by_scale, 1e-20)
        close(diff(lambda v, j=j: weight(j, half_width, scale, v), variance), by_variance, 1e-20)


def derivatives(j, half_width, scale, variance):
    w = weight(j, half_width, scale, variance)
    t = scale * frequency(j, half_width)
    return w * (1 - t**2) / (2 * scale), w / (2 * variance)


def densities():
    points = [
        (0, 1, 1),
        (1, 1, 1),
        (-3.5, 0.7, 2.5),
        (0.02, 40, 1e-3),
        (12, 3, 4),
        # The product of the variance and length scale is out of range, but the density is not.
        (4e-299, 1e300, 1e300),
        (1e-300, 1e-160, 1e-160),
        (3e200, 1e-200, 1e200),
        (1e300, 1e300, 1),
        # The square of a rounded weight overflows here, but the density does not.
        (0, 0.5, 1.4343515973679446e308),
        (2e-300, 5e300, 7.43669065681134e28),
    ]
    for point in points:
        yield dict(zip(("frequency", "lengthScale", "variance"), map(float, point), strict=True)) | {
            "density": float(density(*map(mpf, point)))
        }


def weights():
    cases = [
        ("ordinary", 1.5, 0.5, 2, 20, range(1, 21)),
        ("long length scale", 1.2, 10, 0.3, 6, range(1, 7)),
        ("short length scale", 5, 0.01, 7, 2000, [1, 2, 500, 1999, 2000]),
        ("large units", 3e5, 7e4, 9e8, 30, range(1, 31)),
        ("tiny units", 2e-200, 1e-200, 1e-250, 12, range(1, 13)),
        ("huge units", 1e300, 3e299, 1e280, 12, range(1, 13)),
        ("into the subnormal range", 1, 2, 1, 20, range(1, 21)),
        ("large variance and fast decay", 1, 2, 1e300, 25, range(1, 26)),
        ("largest weight", 1.79e308, 1.14e308, 1.79e308, 3, range(1, 4)),
        ("smallest variance", 1, 1, 5e-324, 8, range(1, 9)),
        ("subnormal half-width and length scale", 1e-309, 1e-309, 1, 1, [1]),
        ("length scale far above the half-width", 1e-200, 1e200, 1, 3, range(1, 4)),
        ("length scale far below the half-width", 1e200, 1e-200, 1, 3, range(1, 4)),
    ]
    for name, *parameters, count, functions in cases:
        half_width, scale, variance = map(mpf, parameters)
        slopes = [derivatives(j, half_width, scale, variance) for j in functions]
        yield {
            "name": name,
            "halfWidth": float(half_width),
            "lengthScale": float(scale),
            "variance": float(variance),
            "count": count,
            "functions": list(functions),
            "weights": [float(weight(j, half_width, scale, variance)) for j in functions],
            "lengthScaleDerivatives": [float(by_scale) for by_scale, _ in slopes],
            "varianceDerivatives": [float(by_variance) for _, by_variance in slopes],
        }


def functions(cases):
    for name, center, half_width, count, columns, inputs in cases:
        yield {
            "name": name,
            "center": float(center),
            "halfWidth": float(half_width),
            "count": count,
            "functions": list(columns),
            "inputs": list(map(float, inputs)),
            "values": [float(function(j, mpf(x), mpf(center), mpf(half_width))) for x in inputs for j in columns],
        }


def function_cases():
    return [
        ("unit", 0, 1, 8, range(1, 9), [-1, -0.99, -0.3, 0, 1e-9, 0.5, 0.75, 1]),
        ("shifted", 10.3, 2.7, 6, range(1, 7), [7.7, 9, 10.3, 11.123, 12.9]),
        ("far from zero", -1e6, 0.5, 5, range(1, 6), [-1000000.4375, -1e6, -999999.6]),
        ("many functions", 3, 40, 3000, [1, 2, 3, 1024, 2999, 3000], [-36.9, 0.1, 3, 17, 42.5]),
        ("tiny units", 0, 1e-200, 4, range(1, 5), [-9e-201, 3e-201, 1e-200]),
        ("huge units", 1e307, 1.5e308, 4, range(1, 5), [-1.3e308, 0, 1.2e308]),
    ]


def end_cases():
    """The first inputs inside the ends, where a function is far smaller than its amplitude."""
    for center, half_width in ((0.0, 1.0), (0.1, 0.3), (1e6, 0.3), (10.3, 2.7), (-5.0, 0.1)):
        inputs = [nextafter(center - half_width, center), nextafter(center + half_width, center)]
        yield (f"center {center}, half-width {half_width}", center, half_width, 8, range(1, 9), inputs)


def error_bound(reach, half_width, count, scale):
    """The bound in the documentation of HilbertSpaceBasis, for a variance of one."""
    images = sum(exp(-2 * ((half_width - reach + 2 * n * half_width) / scale) ** 2) for n in range(50))
    return 2 * (erfc(scale * frequency(count, half_width) / sqrt(2)) + images)


def covariance(name, center, reach, half_width, count, scale, variance, limit=None):
    """The largest difference between the implied and exact covariance over all pairs of 9 evenly spaced inputs."""
    inputs = [center + reach * k / 4 for k in range(-4, 5)]
    c, half, s, v = map(mpf, (center, half_width, scale, variance))
    squares = [weight(j, half, s, v) ** 2 for j in range(1, count + 1)]
    rows = [[function(j, mpf(x), c, half) for j in range(1, count + 1)] for x in inputs]
    error = max(
        abs(sum(w * a * b for w, a, b in zip(squares, x_row, y_row, strict=True)) - kernel(mpf(x) - mpf(y), s, v))
        for x, x_row in zip(inputs, rows, strict=True)
        for y, y_row in zip(inputs, rows, strict=True)
    )
    bound = v * error_bound(mpf(reach), half, count, s)
    assert error <= bound, (name, error, bound)
    assert limit is None or bound <= limit * v, (name, bound)
    return {
        "name": name,
        "center": float(center),
        "halfWidth": float(half_width),
        "count": count,
        "lengthScale": float(scale),
        "variance": float(variance),
        "inputs": list(map(float, inputs)),
        "relativeLimit": limit,
        "bound": float(bound),
        "error": float(error),
    }


def covariances():
    for gap, density_of_functions, limit in ((2, 2, 0.005), (3, 4, 1e-7)):
        for scale in (0.05, 0.2, 1.0, 5.0):
            for widening in (1, 3):
                half_width = widening * (1 + gap * scale)
                count = int(mp.ceil(density_of_functions * mpf(half_width) / mpf(scale)))
                name = f"length scale {scale}, half-width {half_width}, count {count}"
                yield covariance(name, 0, 1, half_width, count, scale, 1, limit)
    yield covariance("other units and center", 50, 8, 17, 24, 3, 6.25, 1e-7)
    for count in (4, 9, 18, 27, 36):
        yield covariance(f"growing count {count}", 0, 1, 1.8, count, 0.2, 1)


if __name__ == "__main__":
    check_definitions()
    document = {
        "versions": {"mpmath": version("mpmath")},
        "densities": list(densities()),
        "weights": list(weights()),
        "functions": list(functions(function_cases())),
        "ends": list(functions(end_cases())),
        "covariances": list(covariances()),
    }
    Path(__file__).with_suffix(".json").write_text(
        json.dumps(document, indent=1, allow_nan=False) + "\n", encoding="utf-8", newline="\n"
    )
