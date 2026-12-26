"""Regenerate interpolation.json with uv run --locked interpolation.py."""

import json
from importlib.metadata import version
from pathlib import Path

import numpy as np
from scipy import interpolate, signal


def curves(name, x, y, rng):
    x = np.asarray(x, dtype=np.float64)
    y = np.asarray(y, dtype=np.float64)
    # Test the knots, several positions per interval, extrapolation on both sides
    # and repeated queries. A shuffle prevents accidental reliance on sorted input.
    widths = np.diff(x)
    grid = np.concatenate([x[:-1] + f * widths for f in (0.01, 0.25, 0.5, 0.87)])
    points = np.r_[x, grid, grid[0], x[0] - 0.5 * widths[0], x[-1] + widths[-1]]
    rng.shuffle(points)
    linear = interpolate.make_interp_spline(x, y, k=1)
    spline = interpolate.CubicSpline(x, y)
    natural = interpolate.CubicSpline(x, y, bc_type="natural")
    pchip = interpolate.PchipInterpolator(x, y)
    akima = interpolate.Akima1DInterpolator(x, y, extrapolate=True)
    # Slopes that no fit would choose.
    slopes = np.sin(np.arange(len(x)) + 1.0) / widths.mean()
    ends = interpolate.CubicSpline(x, y, bc_type=((1, slopes[0]), (1, slopes[-1])))
    hermite = interpolate.CubicHermiteSpline(x, y, slopes)
    # A constant has no single points to find.
    levels = [y.min() + f * np.ptp(y) for f in (0.07, 0.37, 0.71, 0.96) if np.ptp(y) > 0]

    def tangent(curve):
        # SciPy has no straight continuation. Build it from the value and slope at the nearest end.
        end = np.clip(points, x[0], x[-1])
        return curve(end) + curve(end, 1) * (points - end)

    # Pairs of shuffled points give limits in either order, within one interval, across several and beyond the ends.
    limits = np.r_[[(x[0], x[-1]), (x[0] - widths[0], x[-1] + 0.5 * widths[-1])], np.c_[points[:-1], points[1:]][:20]]

    def integral(curve):
        return [curve.integrate(a, b) for a, b in limits]

    return dict(name=name, x=x, y=y, points=points, linear=linear(points),
                clamped=np.interp(points, x, y),
                spline=spline(points), natural=natural(points), pchip=pchip(points),
                slopes=slopes, akima=akima(points), ends=ends(points), hermite=hermite(points),
                levels=levels,
                solutions=dict(spline=solve(spline, levels), pchip=solve(pchip, levels), akima=solve(akima, levels),
                               hermite=solve(hermite, levels)),
                tangents=dict(spline=tangent(spline), natural=tangent(natural), pchip=tangent(pchip)),
                derivatives=dict(linear=[linear(points, 1)], spline=[spline(points, n) for n in (1, 2, 3)],
                                 natural=[natural(points, 1)], pchip=[pchip(points, n) for n in (1, 2, 3)]),
                limits=limits, integrals=dict(linear=integral(linear), spline=integral(spline),
                                              natural=integral(natural), pchip=integral(pchip)))


def solve(curve, levels):
    return [np.sort(curve.solve(level, extrapolate=False)) for level in levels]


def periodic(name, x, y, rng):
    x = np.asarray(x, dtype=np.float64)
    y = np.asarray(y, dtype=np.float64)
    period = x[-1] - x[0]
    points = np.r_[x[1:-1], x[0] + period * rng.uniform(-3, 4, 40)]
    limits = rng.choice(points, (12, 2))
    curve = interpolate.CubicSpline(x, y, bc_type="periodic")
    return dict(name=name, x=x, y=y, points=points, values=curve(points),
                derivatives=[curve(points, n) for n in (1, 2, 3)],
                limits=limits, integrals=[curve.integrate(a, b) for a, b in limits])


def averages(name, values):
    x = np.asarray(values, dtype=np.float64)
    windows = sorted({1, min(2, len(x)), 1 + len(x) // 4, len(x)})
    simple = [dict(window=w, expected=np.convolve(x, np.ones(w) / w, mode="valid"))
              for w in windows]

    def exponential(alpha):
        # Seed the recursive filter with the first observation.
        result, _ = signal.lfilter([alpha], [1, alpha - 1], x, zi=[(1 - alpha) * x[0]])
        return dict(alpha=alpha, expected=result)

    return dict(name=name, values=x, simple=simple,
                exponential=[exponential(a) for a in (0.01, 0.25, 0.7, 1.0)])


def main():
    rng = np.random.Generator(np.random.PCG64DXSM(946))
    samples = [
        ("two", [-2, 3], [-3, 7]),
        ("three", [1, 1.3, 8], [0, -1, 4]),
        ("four", [-5, -3, 1, 7], [2, 7, -2, 1]),
        ("constant", np.arange(6), np.full(6, 9)),
        ("monotone", [0, 0.5, 2, 3, 4, 6, 10], [0, 0.1, 8, 8, 8, 9, 9.5]),
        ("turns", [0, 2, 3, 4, 6], [1, 0, 12, -3, -2]),
        ("descending", np.arange(12), -np.cumsum(rng.random(12))),
        ("irregular", np.cumsum(rng.uniform(0.1, 4, 31)), rng.standard_normal(31)),
        ("log-grid", np.geomspace(0.01, 100, 21), np.sin(np.linspace(0, 7, 21))),
        ("offset-grid", 1.e12 + np.arange(13) * 0.25, rng.normal(size=13)),
        ("ramp", np.arange(6), [-5, -3, -1, 1, 3, 5]),
        ("alternating", np.arange(16), (-1.) ** np.arange(16)),
        ("plateau-at-ends", [-4, -1, 0, 6, 7, 12], [1, 1, 3, 2, -4, -4]),
    ]
    hours = np.array([0, 5, 7.5, 9, 13, 18, 22, 24])
    periodic_rng = np.random.Generator(np.random.PCG64DXSM(947))
    phases = np.r_[0, np.sort(periodic_rng.uniform(0.1, 6.2, 15)), 2 * np.pi]
    repeating = [
        ("three", [0, 1, 2], [0, 1, 0]),
        ("four", [-1, 0, 3, 3.5], [2, -1, 4, 2]),
        ("hours", hours, [11, 8, 9, 13, 19, 17, 12, 11]),
        ("phases", phases, np.r_[np.sin(phases[:-1]) + np.cos(3 * phases[:-1]), 1]),
    ]
    data = dict(numpy=version("numpy"), scipy=version("scipy"),
                curves=[curves(*sample, rng) for sample in samples],
                periodic=[periodic(*sample, periodic_rng) for sample in repeating],
                averages=[averages("singleton", [3]), averages("even", np.arange(8)),
                          averages("signal", rng.standard_normal(101)),
                          averages("impulse", np.r_[1., np.zeros(31)]),
                          averages("constant", np.full(29, -3.25)),
                          averages("alternating", (-1.) ** np.arange(47))])
    Path(__file__).with_suffix(".json").write_text(
        json.dumps(data, default=lambda a: a.tolist(), allow_nan=False, indent=2) + "\n",
        encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()
