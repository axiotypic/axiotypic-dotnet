"""Writes the published problems that RootFindingProblemTests solves.

SciPy's test utilities list 154 problems of Alefeld, Potra and Shi, and 45 of Chandrupatla. Each has a function, a
starting interval and a root. The functions below repeat SciPy's definitions in mpmath. The script stops if a function
does not change sign at the listed root, or if the two definitions disagree. Run
`uv run --locked root_finding_problems.py` in this directory.
"""

import json
from importlib.metadata import version
from pathlib import Path

import numpy as np
from mpmath import mp, mpf
from scipy.optimize._tstutils import get_tests

mp.dps = 60

# How far the exact root can be from the listed one, as a fraction of it. One unit in the last place of a double is at
# most 2.2e-16.
ROOT_ERROR = 4e-16

# How far from the root rounding can change the sign of a function that is calculated in double. The test adds this
# distance to the tolerance of the search.
ROUNDING_ERROR = 2e-14


def flat(x):
    return x * mp.exp(-1 / x**2)


def reaction(x):
    xi = mpf("0.61489")
    decay = (1 - xi) * mp.exp(-x)
    return -3062 * decay / (xi + decay) - 1013 + 1628 / x


def exponential_step(x, n):
    if x < 0:
        return mpf("-0.859")
    if x > mpf("0.002") / (1 + n):
        return mp.e - mpf("1.859")
    return mp.exp((n + 1) * x * 500) - mpf("1.859")


functions = {
    "aps.01": lambda x: mp.sin(x) - x / 2,
    "aps.02": lambda x: -2 * mp.fsum((2 * i - 5) ** 2 / (x - i**2) ** 3 for i in range(1, 21)),
    "aps.03": lambda x, a, b: a * x * mp.exp(b * x),
    "aps.04": lambda x, n, a: x**n - mpf(str(a)),
    "aps.05": lambda x: mp.sin(x) - mpf("0.5"),
    "aps.06": lambda x, n: 2 * x * mp.exp(-n) - 2 * mp.exp(-n * x) + 1,
    "aps.07": lambda x, n: (1 + (1 - n) ** 2) * x - (1 - n * x) ** 2,
    "aps.08": lambda x, n: x**2 - (1 - x) ** n,
    "aps.09": lambda x, n: (1 + (1 - n) ** 4) * x - (1 - n * x) ** 4,
    "aps.10": lambda x, n: mp.exp(-n * x) * (x - 1) + x**n,
    "aps.11": lambda x, n: (n * x - 1) / ((n - 1) * x),
    "aps.12": lambda x, n: mp.root(x, n) - mp.root(n, n),
    "aps.13": flat,
    "aps.14": lambda x, n: mpf(n) / 20 * (x / mpf("1.5") + mp.sin(x) - 1 if x > 0 else -1),
    "aps.15": exponential_step,
    "fun1": lambda x: x**3 - 2 * x - 5,
    "fun2": lambda x: 1 - 1 / x**2,
    "fun3": lambda x: (x - 3) ** 3,
    "fun4": lambda x: 6 * (x - 2) ** 5,
    "fun5": lambda x: x**9,
    "fun6": lambda x: x**19,
    "fun7": flat,
    "fun8": reaction,
    "fun9": lambda x: mp.exp(x) - 2 - mpf("0.01") / x**2 + mpf("0.000002") / x**3,
}


def signs(function, points):
    return [mp.sign(function(x)) for x in points]


def problem(test):
    name = test["ID"]
    function = name.rpartition(".")[0]
    arguments = test.get("args", ())
    lower, upper, root = (float(test[key]) for key in ("a", "b", "root"))

    def exact(x):
        return functions[function](mpf(x), *arguments)

    def rounded(x):
        return float(test["f"](np.float64(x), *arguments))

    ends = [float(exact(x)) for x in (lower, upper)]
    np.testing.assert_allclose([rounded(x) for x in (lower, upper)], ends, atol=0, rtol=1e-9)
    if ends[0] * ends[1] >= 0:
        raise ValueError(f"{name} has the same sign at both ends of its interval.")

    distance = ROOT_ERROR * abs(mpf(root)) or mpf("1e-30")
    if signs(exact, (root - distance, root + distance)) != signs(mpf, ends):
        raise ValueError(f"The listed root of {name} is not accurate.")

    # Near a root of zero, the calculated function has the right sign or is exactly zero.
    distance = ROUNDING_ERROR * abs(root)
    if root != 0 and signs(rounded, (root - distance, root + distance)) != signs(mpf, ends):
        raise ValueError(f"Rounding moves the root of {name} further than the test allows.")

    return {
        "name": name,
        "function": function,
        "arguments": arguments,
        "lower": lower,
        "upper": upper,
        "root": root,
        "lowerValue": ends[0],
        "upperValue": ends[1],
    }


problems = [problem(test) for test in get_tests("aps") + get_tests("chandrupatla")]
if len(problems) != 154 + 45:
    raise ValueError(f"SciPy lists {len(problems)} problems.")

document = {
    "versions": {package: version(package) for package in ("mpmath", "numpy", "scipy")},
    "problems": problems,
}
Path(__file__).with_name("root_finding_problems.json").write_text(
    json.dumps(document, indent=1, allow_nan=False) + "\n", encoding="utf-8", newline="\n"
)
