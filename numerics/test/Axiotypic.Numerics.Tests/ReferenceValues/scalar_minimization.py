"""Write scalar_minimization.json with uv run --locked scalar_minimization.py."""

import json
from importlib.metadata import version
from pathlib import Path

import numpy as np
from scipy.optimize import minimize_scalar


def case(name, bounds, function, solution):
    # SciPy's bounded method can stop just inside an endpoint. Compare both ends explicitly
    # for the closed interval, and independently check the optimum from NumPy.
    result = minimize_scalar(function, bounds=bounds, method="bounded", options={"xatol": 1e-14})
    assert result.success
    point = min([result.x, *bounds], key=function)
    np.testing.assert_allclose(point, solution, atol=1e-13, rtol=5e-8)
    return {
        "name": name,
        "bounds": bounds,
        "scipyX": float(point),
        "scipyValue": float(function(point)),
        "numpyX": float(solution),
        "numpyValue": float(function(solution)),
    }


def examples():
    yield case("cubic", [0, 10], lambda x: x**3 + 2*x**2 - 7*x + 4, np.max(np.roots([3, 4, -7])))
    yield case("quartic", [-25, 9], lambda x: (x - 0.2)**4, np.mean([0.1, 0.3]))
    yield case("exponential", [-12, 5], lambda x: np.exp(x) + np.exp(-2*x), np.log(2) / 3)
    yield case("rational", [1e-8, 1000], lambda x: x + 0.125 / x, np.sqrt(0.125))
    yield case("cusp", [-7, 40], lambda x: np.abs(x + np.sqrt(2)), -np.sqrt(2))
    yield case("sine", [np.pi, 2*np.pi], np.sin, 1.5*np.pi)
    yield case("logarithm", [0.25, 70], np.log, np.min([0.25, 70]))
    yield case("decreasing", [-18, 3], lambda x: np.exp(-x), np.max([-18, 3]))
    yield case("small", [-1e-5, 3e-5], lambda x: (x * 1e6 - 8)**2, np.divide(8, 1e6))
    yield case("large", [1e11, 1e14], lambda x: (x * 1e-12 - 3)**2, np.divide(3, 1e-12))
    a = np.array([4, -3, 9, 8, 1])
    b = np.array([11, -6, 10, 9, 4])
    slope = np.linalg.lstsq(a[:, None], b, rcond=None)[0][0]
    yield case("least-squares", [-10, 12], lambda x: np.sum((a*x - b)**2), slope)


document = {
    "versions": {package: version(package) for package in ("numpy", "scipy")},
    "cases": list(examples()),
}
Path(__file__).with_suffix(".json").write_text(
    json.dumps(document, indent=1, allow_nan=False) + "\n", encoding="utf-8", newline="\n"
)
