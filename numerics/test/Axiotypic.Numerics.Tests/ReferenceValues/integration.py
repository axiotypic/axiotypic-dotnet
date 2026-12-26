"""Build the integration fixtures using uv run --locked integration.py."""

import argparse
import itertools
import json
import math
from importlib.metadata import version
from pathlib import Path

import mpmath as mp
import numpy as np
from scipy import integrate, special


def print_rule():
    # Extend the seven Legendre nodes with the zeros of an even monic degree-eight
    # polynomial E. P7 E must be orthogonal to degrees 0..7. Even moments vanish
    # by symmetry. Solve for the four remaining coefficients and then the weights.
    with mp.workdps(70):
        def moment(k):
            return mp.mpf(2) / (k + 1) if k % 2 == 0 else mp.mpf(0)

        def p7_moment(k):
            return sum(c * moment(k + i) for i, c in enumerate(
                [0, -35, 0, 315, 0, -693, 0, 429])) / 16

        mat = mp.matrix(4, 4)
        for i in range(4):
            for j in range(4):
                mat[i, j] = p7_moment(2 * i + 1 + 2 * j)
        e = mp.lu_solve(mat, [-p7_moment(2 * i + 9) for i in range(4)])
        extra = [mp.sqrt(t) for t in mp.polyroots([1, *reversed(list(e))])]
        gx, gw = mp.gauss_quadrature(7, "legendre")
        nodes = sorted([mp.mpf(0), *extra, *list(gx)[4:]])
        mat = mp.matrix(8, 8)
        for i in range(8):
            for j in range(8):
                mat[i, j] = (1 if j == 0 else 2) * nodes[j] ** (2 * i)
        weights = mp.lu_solve(mat, [moment(2 * i) for i in range(8)])
        for i in range(12):
            assert abs(sum((1 if j == 0 else 2) * w * nodes[j] ** (2*i)
                           for j, w in enumerate(weights)) - moment(2*i)) < mp.mpf("1e-60")
        for label, values in [("nodes", nodes), ("Kronrod", weights), ("Gauss", list(gw)[3:])]:
            print(label, ", ".join(mp.nstr(v, 19) for v in values))


def samples():
    rng = np.random.default_rng(1600)
    for n in (1, 2, 3, 4, 5, 6, 17, 32, 65):
        for uniform in (True, False):
            dx = 0.125
            x = np.arange(n) * dx if uniform else np.cumsum(rng.uniform(0.1, 1.5, n))
            y = np.sin(x) + rng.normal(0, 0.2, n)
            args = dict(dx=dx) if uniform else dict(x=x)
            trapezoid = np.trapezoid(y, **args)
            np.testing.assert_allclose(trapezoid, integrate.trapezoid(y, **args))
            yield dict(name=f"{'uniform' if uniform else 'irregular'}-{n}", y=y.tolist(),
                       x=x.tolist(), uniform=uniform, dx=dx, trapezoid=float(trapezoid),
                       simpson=float(integrate.simpson(y, **args)),
                       cumulativeTrapezoid=integrate.cumulative_trapezoid(y, **args, initial=0).tolist(),
                       cumulativeSimpson=integrate.cumulative_simpson(y, **args, initial=0).tolist())


def legendre():
    for n in (1, 2, 3, 4, 5, 7, 8, 10, 15, 16, 31, 32, 64, 100, 128, 256):
        x, w = special.roots_legendre(n)
        if n <= 100:
            nx, nw = np.polynomial.legendre.leggauss(n)
            np.testing.assert_allclose(x, nx, atol=1e-15)
            np.testing.assert_allclose(w, nw, atol=2e-14)
        value, _ = integrate.fixed_quad(lambda t: np.exp(-t*t) * np.cos(3*t), -2, 3, n=n)
        yield dict(order=n, nodes=x.tolist(), weights=w.tolist(), value=float(value))


def hermite():
    # These average over a standard normal, with 40 digits. SciPy loses several digits in the outer weights.
    with mp.workdps(40):
        def scaled(n, x):
            previous, current = mp.mpf(1), x
            for k in range(2, n + 1):
                previous, current = current, (x * current - mp.sqrt(k - 1) * previous) / mp.sqrt(k)
            return current, previous

        for n in (1, 2, 3, 4, 5, 8, 9, 16, 25, 32, 64, 101, 256):
            start, approximate = special.roots_hermitenorm(n)
            nodes, weights = [], []
            for guess in start:
                x = mp.mpf(float(guess))
                for _ in range(4):
                    value, previous = scaled(n, x)
                    x -= value / (mp.sqrt(n) * previous)
                nodes.append(x)
                weights.append(1 / (n * scaled(n, x)[1] ** 2))
            assert all(a < b for a, b in itertools.pairwise(nodes))
            assert abs(sum(weights) - 1) < mp.mpf("1e-35")
            assert n == 1 or abs(sum(w * x**2 for x, w in zip(nodes, weights, strict=True)) - 1) < mp.mpf("1e-35")
            np.testing.assert_allclose(np.array(weights, dtype=float), approximate / math.sqrt(2 * math.pi), rtol=1e-11)
            value = sum(w * mp.exp(-x * x) * mp.cos(3 * x + 1) for x, w in zip(nodes, weights, strict=True))
            yield dict(order=n, nodes=[*map(float, nodes)], weights=[*map(float, weights)], value=float(value))


def integrals():
    cases = [
        ("exponential", np.exp, -2, 4, math.exp(4) - math.exp(-2)),
        ("sine", np.sin, 0, math.pi, 2),
        ("normal", lambda x: math.exp(-x*x), -3, 3, math.sqrt(math.pi) * math.erf(3)),
        ("oscillating", lambda x: math.sin(137*x), 0, 1, (1-math.cos(137))/137),
        ("peak", lambda x: 1/(1+10000*(x-0.37)**2), 0, 1, (math.atan(37)+math.atan(63))/100),
        ("corner", lambda x: abs(x-0.3), 0, 1, 0.29),
        ("root", math.sqrt, 0, 1, 2/3),
        ("inverse-root", lambda x: 1/math.sqrt(x), 0, 1, 2),
        ("log", math.log, 0, 1, -1),
        ("beta", lambda x: x**0.5*(1-x)**1.5, 0, 1, math.pi/16),
        ("decay", lambda x: math.exp(-x), 0, math.inf, 1),
        ("negative", math.exp, -math.inf, 1, math.e),
        ("gaussian", lambda x: math.exp(-x*x), -math.inf, math.inf, math.sqrt(math.pi)),
        ("cauchy", lambda x: 1/(1+x*x), -math.inf, math.inf, math.pi),
        ("asymmetric", lambda x: math.exp(-(x-2)**2), -math.inf, math.inf, math.sqrt(math.pi)),
        ("tail", lambda x: 1/(x*x), 2, math.inf, 0.5),
        ("power-tail", lambda x: x**-1.5, 1, math.inf, 2),
        ("slow-tail", lambda x: x**-1.1, 1, math.inf, 10),
        ("two-tails", lambda x: (1+x*x)**-0.75, -math.inf, math.inf, special.beta(0.5, 0.25)),
        ("singular-tail", lambda x: math.exp(-x)/math.sqrt(x), 0, math.inf, math.sqrt(math.pi)),
    ]
    for name, f, a, b, expected in cases:
        value, error = integrate.quad(f, a, b, epsabs=1e-12, epsrel=1e-12, limit=250)
        np.testing.assert_allclose(value, expected, atol=1e-12, rtol=1e-12)
        yield dict(name=name, lower=a if math.isfinite(a) else None, upper=b if math.isfinite(b) else None,
                   expected=expected, scipy=value, scipyError=error)


def breakpoint_integrals():
    # SciPy accepts break points on a finite range only.
    cases = [
        ("steps", lambda x: 1 if x < 0.3 else 5 if x < 0.7 else -2, 0, 1, [0.3, 0.7], 1.7),
        ("corners", lambda x: abs(x-0.3) + abs(x-0.7), 0, 1, [0.7, 0.3], 0.58),
        ("interior-log", lambda x: math.log(abs(x-0.3)), 0, 1, [0.3],
         0.3*math.log(0.3) + 0.7*math.log(0.7) - 1),
        ("interior-root", lambda x: 1/math.sqrt(abs(x)), -1, 2, [0], 2 + 2*math.sqrt(2)),
        ("far-peak", lambda x: math.exp(-(x-1000)**2), 0, 3000, [1000], math.sqrt(math.pi)),
        ("two-peaks", lambda x: math.exp(-(x-1000)**2) + math.exp(-(x-2200)**2), 0, 3000, [2200, 1000],
         2*math.sqrt(math.pi)),
    ]
    for name, f, a, b, points, expected in cases:
        value, error = integrate.quad(f, a, b, points=points, epsabs=1e-12, epsrel=1e-12, limit=250)
        np.testing.assert_allclose(value, expected, atol=1e-11, rtol=1e-11)
        yield dict(name=name, lower=a, upper=b, points=points, expected=expected, scipy=value, scipyError=error)


def singular_integrals():
    # Each integrand is infinite at a limit other than zero, where doubles are too coarse to subdivide far enough.
    cases = [
        ("shifted-root", lambda x: 1/math.sqrt(x-1), 1, 2, 2),
        ("arcsine", lambda x: 1/math.sqrt(x*(1-x)), 0, 1, math.pi),
        ("shifted-beta", lambda x: (x-5)**-0.4*(6-x)**-0.6, 5, 6, special.beta(0.6, 0.4)),
        ("shifted-gamma", lambda x: math.exp(2-x)*(x-2)**-0.4, 2, math.inf, special.gamma(0.6)),
        ("shifted-tail", lambda x: 1/((x-2)**0.6*(x-1)), 2, math.inf, special.beta(0.4, 0.6)),
    ]
    for name, f, a, b, expected in cases:
        value, error = integrate.quad(f, a, b, epsabs=1e-10, epsrel=1e-10, limit=250)
        np.testing.assert_allclose(value, expected, atol=1e-10, rtol=1e-10)
        yield dict(name=name, lower=a, upper=b if math.isfinite(b) else None,
                   expected=expected, scipy=value, scipyError=error)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--print-rule", action="store_true", help="Derive the embedded 7/15 rule")
    if parser.parse_args().print_rule:
        print_rule()
    else:
        result = dict(versions={name: version(name) for name in ("numpy", "scipy")},
                      samples=list(samples()), legendre=list(legendre()), hermite=list(hermite()),
                      integrals=list(integrals()),
                      breakpointIntegrals=list(breakpoint_integrals()),
                      singularIntegrals=list(singular_integrals()))
        Path(__file__).with_suffix(".json").write_text(
            json.dumps(result, allow_nan=False, indent=2) + "\n", encoding="utf-8", newline="\n")
