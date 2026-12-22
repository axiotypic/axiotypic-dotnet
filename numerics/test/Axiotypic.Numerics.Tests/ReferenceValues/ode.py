"""Regenerate the ODE fixtures with uv run --locked ode.py."""

import json
import math
from importlib.metadata import version
from pathlib import Path

import numpy as np
from scipy.integrate import solve_ivp


def systems():
    # Time grids deliberately include points inside steps, in both directions.
    yield "growth", lambda t, y: 0.75 * y, 0, 4, [0.25], lambda t: 0.25 * np.exp(0.75 * t)
    yield "decay", lambda t, y: -2 * y, 0, 6, [3], lambda t: 3 * np.exp(-2 * t)
    yield "logistic", lambda t, y: y * (1 - y / 5), 0, 9, [0.5], lambda t: 5 / (1 + 9 * np.exp(-t))
    yield "backward", lambda t, y: t * y, 2, -1, [np.exp(2)], lambda t: np.exp(t**2 / 2)
    yield "forced", lambda t, y: np.cos(t) + np.sin(t) - y, -2, 5, [np.sin(-2)], np.sin
    yield "oscillator", lambda t, y: [y[1], -y[0]], 0, 12, [1, 0], lambda t: [np.cos(t), -np.sin(t)]
    yield "reverse-oscillator", lambda t, y: [y[1], -y[0]], 0, -8, [1, 0], lambda t: [np.cos(t), -np.sin(t)]
    yield "damped", lambda t, y: [y[1], -2 * y[1] - 5 * y[0]], 0, 6, [1, -1], (
        lambda t: [np.exp(-t) * np.cos(2 * t), -np.exp(-t) * (np.cos(2 * t) + 2 * np.sin(2 * t))])
    yield "projectile", lambda t, y: [y[1], -9.81], 0, 5, [2, 18], (
        lambda t: [2 + 18 * t - 4.905 * t**2, 18 - 9.81 * t])
    yield "lotka-volterra", lambda t, y: [y[0] * (1.5 - y[1]), y[1] * (y[0] - 3)], 0, 6, [4, 2], None
    yield "sir", lambda t, y: [-0.4 * y[0] * y[1], (0.4 * y[0] - 0.1) * y[1],
                               0.1 * y[1]], 0, 50, [0.99, 0.01, 0], None
    yield "lorenz", lambda t, y: [10 * (y[1] - y[0]), y[0] * (28 - y[2]) - y[1],
                                  y[0] * y[1] - 8 * y[2] / 3], 0, 1.5, [1, 1, 1], None


def trajectories():
    for name, fun, start, end, initial, exact in systems():
        times = np.linspace(start, end, 33)
        ref = solve_ivp(fun, (start, end), initial, t_eval=times, method="DOP853", rtol=5e-14, atol=1e-15)
        assert ref.success
        if exact is not None:
            analytic = np.asarray(exact(times)).reshape(ref.y.shape)
            np.testing.assert_allclose(ref.y, analytic, rtol=3e-12, atol=3e-12)
        yield dict(name=name, initial=initial, times=times.tolist(), states=ref.y.T.ravel().tolist())


def dense_steps():
    # Independent continuous extensions for a single accepted step, including the interior.
    for name, fun, start, end, initial, _ in systems():
        for method in ("RK23", "RK45"):
            h = math.copysign(0.03125, end - start)
            ref = solve_ivp(fun, (start, start + h), initial, method=method, first_step=abs(h),
                            rtol=0.1, atol=0.1, dense_output=True)
            assert ref.success and len(ref.t) == 2
            times = start + h * np.array([0.125, 0.3, 0.5, 0.875, 1.0])
            yield dict(name=f"{method}-{name}", system=name, method=method, start=start, initial=initial,
                       times=times.tolist(), states=ref.sol(times).T.ravel().tolist(), evaluations=ref.nfev)


def fixed():
    # For a linear autonomous system the order-p explicit method with p stages
    # has the degree-p Taylor polynomial as its stability function.
    rng = np.random.default_rng(1800)
    for dimension in (1, 2, 7, 32):
        matrix = rng.normal(size=(dimension, dimension)) / np.sqrt(dimension)
        initial = rng.normal(size=dimension)
        for method, order in (("Euler", 1), ("Midpoint", 2), ("RK4", 4)):
            for h in (0.0625, -0.0625):
                transition = sum(np.linalg.matrix_power(h * matrix, k) / math.factorial(k) for k in range(order + 1))
                final = np.linalg.matrix_power(transition, 16) @ initial
                yield dict(name=f"{dimension}-{method}-{h}", method=method, h=h, initial=initial.tolist(),
                           matrix=matrix.ravel().tolist(), final=final.tolist())


def events():
    for drag in (0.0, 0.05, 0.2, 0.8):
        def ground(t, y):
            return y[0]

        def apex(t, y):
            return y[1]

        ground.terminal = True
        ground.direction = -1
        apex.direction = -1
        ref = solve_ivp(lambda t, y, d=drag: [y[1], -9.81 - d * y[1]], (0, 12), [2, 18], method="DOP853",
                        events=[apex, ground], rtol=5e-14, atol=1e-15)
        assert ref.status == 1 and all(len(hits) == 1 for hits in ref.t_events)
        yield dict(name=f"drag-{drag}", drag=drag, times=np.concatenate(ref.t_events).tolist(),
                   states=np.concatenate(ref.y_events).ravel().tolist())


if __name__ == "__main__":
    groups = [f'  "versions": {json.dumps({key: version(key) for key in ("numpy", "scipy")})}']
    for group in (trajectories, dense_steps, fixed, events):
        rows = [json.dumps(row, allow_nan=False) for row in group()]
        groups.append(f'  "{group.__name__}": [\n    ' + ",\n    ".join(rows) + "\n  ]")
    Path(__file__).with_suffix(".json").write_text(
        "{\n" + ",\n".join(groups) + "\n}\n", encoding="utf-8", newline="\n")
