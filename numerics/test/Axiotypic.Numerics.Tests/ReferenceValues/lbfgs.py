"""Regenerate lbfgs.json with uv run --locked lbfgs.py."""

import json
from importlib.metadata import version
from pathlib import Path

import numpy as np
from scipy import optimize


def solve(name, start, objective, gradient):
    # With no bounds, L-BFGS-B solves the same unconstrained problem. The two
    # implementations need not accept the same steps or use the same line search.
    fit = optimize.minimize(objective, start, jac=gradient, method="L-BFGS-B",
                            options=dict(ftol=0.0, gtol=1e-10, maxiter=4000, maxls=80))
    if not (fit.success and np.linalg.norm(fit.jac, np.inf) <= 1e-6):
        raise RuntimeError(f"{name}: {fit.message}, gradient {fit.jac}")
    return dict(name=name, start=start, point=fit.x, value=fit.fun)


def rosenbrock(name, start):
    return solve(name, start, optimize.rosen, optimize.rosen_der)


def least_squares(name, a, b):
    def loss(x):
        residual = a @ x - b
        return 0.5 * (residual @ residual)

    def gradient(x):
        return a.T @ (a @ x - b)

    reference = solve(name, np.zeros(a.shape[1]), loss, gradient)
    # Starting at zero leaves no component in the design's null space.
    solution = np.linalg.lstsq(a, b, rcond=None)[0]
    np.testing.assert_allclose(reference["point"], solution, rtol=2e-6, atol=2e-6)
    return dict(**reference, matrix=a, response=b, numpyPoint=solution)


def main():
    rng = np.random.default_rng(71154)
    design = rng.normal(size=(9, 4))
    rotation = np.linalg.qr(rng.normal(size=(6, 6)))[0]
    scaled = np.geomspace(1, 100, 6)[:, None] * rotation
    data = dict(
        numpy=version("numpy"), scipy=version("scipy"),
        rosenbrock=[rosenbrock("classic", np.array([-1.2, 1.])),
                    rosenbrock("far", np.array([2.5, -3.])),
                    *[rosenbrock(f"chain-{n}", np.zeros(n)) for n in (2, 3, 8, 32, 128)]],
        leastSquares=[
            least_squares("tall", design, rng.normal(size=9)),
            least_squares("wide", design.T, rng.normal(size=4)),
            least_squares("dependent", np.column_stack([design, design[:, 2]]), rng.normal(size=9)),
            least_squares("rotated-scaled", scaled, rng.normal(size=6)),
        ])
    Path(__file__).with_suffix(".json").write_text(
        json.dumps(data, default=lambda a: a.tolist(), allow_nan=False, indent=2) + "\n",
        encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()
