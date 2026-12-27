"""Writes the values that LkjCorrelationDistributionTests and CorrelationCholeskyTests compare with.

Run `uv run --locked lkj.py` in this directory. The density of a correlation matrix comes from its definition, with the
constant that Lewandowski, Kurowicka and Joe (2009) print, https://doi.org/10.1016/j.jmva.2009.04.008. The densities
in the other coordinates multiply it by a determinant of numerical derivatives. The library uses closed forms instead,
so the script stops if those disagree. It also stops if a density does not integrate to one, or if SciPy disagrees
about the log beta function.
"""

import json
import math
from importlib.metadata import version
from pathlib import Path

from mpmath import beta, det, exp, fabs, log, loggamma, matrix, mp, mpf, pi, quad, sech, sqrt, tanh, workdps
from scipy import special

mp.dps = 50

SHAPES = [5e-324, 1e-300, 1e-20, 0.001, 0.05, 0.3, 0.499, 0.5, 0.75, 1, 1.5, 2, 2.5, 3.7, 6, 11.5, 11.9, 12, 40, 1234.5,
          1e6, 1e10, 1e16, 1e100, 1.7e308]  # fmt: skip


def log_beta_half(alpha):
    """The logarithm of B(1/2, alpha)."""
    # The two log gamma values of a large shape agree in as many digits as the shape has.
    with workdps(700):
        a = mpf(alpha)
        return loggamma(mpf(1) / 2) + loggamma(a) - loggamma(a + mpf(1) / 2)


def transform(t, order):
    """The factor, by rows, from the logits of (1 + partial correlation) / 2."""
    lower = matrix(order, order)
    k = 0
    for i in range(order):
        rest = mpf(1)
        for j in range(i):
            lower[i, j] = rest * tanh(t[k] / 2)
            rest *= sech(t[k] / 2)
            k += 1
        lower[i, i] = rest
    return lower


def strict(m, order):
    return [m[i, j] for i in range(order) for j in range(i)]


def complete(entries, order):
    """The factor from the entries below its diagonal, which are its free coordinates."""
    lower = matrix(order, order)
    k = 0
    for i in range(order):
        rest = mpf(1)
        for j in range(i):
            lower[i, j] = entries[k]
            rest -= entries[k] ** 2
            k += 1
        lower[i, i] = sqrt(rest)
    return lower


def log_jacobian(function, x, step):
    """The log determinant of central differences, whose error is about the square of the step."""
    n = len(x)
    derivatives = matrix(n, n)
    for column in range(n):
        above, below = list(x), list(x)
        above[column] += step
        below[column] -= step
        high, low = function(above), function(below)
        for row in range(n):
            derivatives[row, column] = (high[row] - low[row]) / (2 * step)
    return log(fabs(det(derivatives)))


def log_constant(order, eta):
    """The logarithm of the constant that divides det(R) ** (eta - 1)."""
    total = mpf(0)
    for k in range(1, order):
        a = eta + mpf(order - k - 1) / 2
        with workdps(mp.dps + 40):
            log_beta = 2 * loggamma(a) - loggamma(2 * a)
        total += (2 * eta - 2 + order - k) * (order - k) * log(2) + (order - k) * log_beta
    return total


def close(first, second, scale, what):
    if not (mp.isfinite(scale) and fabs(first - second) <= mpf(10) ** -25 * (1 + scale)):
        raise ValueError(f"{what}: {first} and {second}")


def case(name, order, eta, coordinates):
    # A residual can be close to zero, and its square and the step for its derivative are smaller still.
    digits = 80 + int(4 * sum(abs(v) for v in coordinates) / math.log(10)) + 4 * abs(math.frexp(eta)[1]) // 3
    with workdps(digits):
        exact_eta = mpf(eta)
        t = [mpf(v) for v in coordinates]
        lower = transform(t, order)
        correlations = strict(lower * lower.T, order)
        diagonal = [lower[i, i] for i in range(order)]
        log_determinant = 2 * sum(log(v) for v in diagonal)
        density = (exact_eta - 1) * log_determinant - log_constant(order, exact_eta)

        def from_coordinates(x):
            candidate = transform(x, order)
            return strict(candidate * candidate.T, order)

        def from_factor(x):
            candidate = complete(x, order)
            return strict(candidate * candidate.T, order)

        small = mpf(10) ** -20
        of_coordinates = density + log_jacobian(from_coordinates, t, small)
        of_factor = density + log_jacobian(from_factor, strict(lower, order), small * min(diagonal) ** 2)

        # The closed forms in docs/multiple-varying-slopes.md, and the sizes of their terms. The tests allow an error
        # in proportion to those sizes.
        shapes = [exact_eta + mpf(order - 2 - j) / 2 for j in range(order - 1)]
        closed, scale = mpf(0), mpf(0)
        k = 0
        for i in range(order):
            for j in range(i):
                term = 2 * shapes[j] * log(sech(t[k] / 2))
                closed += term - log(2) - log_beta_half(shapes[j])
                scale += fabs(term) + fabs(log(shapes[j])) + 2
                k += 1
        close(of_coordinates, closed, scale, f"{name}, coordinates")
        closed_factor, factor_scale = mpf(0), mpf(0)
        for j in range(order - 1):
            closed_factor -= (order - 1 - j) * log_beta_half(shapes[j])
            factor_scale += (order - 1 - j) * (fabs(log(shapes[j])) + 2)
        for i in range(1, order):
            closed_factor += (order - 1 - i + 2 * exact_eta - 2) * log(diagonal[i])
            factor_scale += (2 * exact_eta + abs(order - 3 - i)) * fabs(log(diagonal[i]))
        close(of_factor, closed_factor, factor_scale, f"{name}, factor")

        return {
            "name": name,
            "order": order,
            "eta": eta,
            "coordinates": coordinates,
            "factor": [float(lower[i, j]) for i in range(order) for j in range(order)],
            "correlations": [float(v) for v in correlations],
            "log_determinant": float(log_determinant),
            "log_density_of_coordinates": float(of_coordinates),
            "coordinates_scale": float(scale),
            "log_density_of_factor": float(of_factor),
            "factor_scale": float(factor_scale),
        }


def log_density_changes():
    """How far the log density falls from independence, where the constant is far larger than the change.

    The constant is the same for both densities, so the change has only the terms that depend on the coordinates.
    """
    order, eta = 1024, 1e300
    count = order * (order - 1) // 2
    # Every coordinate, or every entry of the first column of the factor, has the same value. The change is about -1.
    coordinate = 2 / math.sqrt(eta) / math.sqrt(count)
    entry = 1 / math.sqrt(eta) / math.sqrt(order - 1)
    with workdps(700):
        log_sech = log(sech(mpf(coordinate) / 2))
        of_coordinates = sum((order - 1 - j) * (2 * mpf(eta) + order - 2 - j) * log_sech for j in range(order - 1))
        log_diagonal = log(1 - mpf(entry) ** 2) / 2
        of_factor = sum((order - 3 - i + 2 * mpf(eta)) * log_diagonal for i in range(1, order))
        constant = -sum((order - 1 - j) * log_beta_half(mpf(eta) + mpf(order - 2 - j) / 2) for j in range(order - 1))
        return {
            "order": order,
            "eta": eta,
            "coordinate": coordinate,
            "change_of_coordinates": float(of_coordinates),
            "entry": entry,
            "change_of_factor": float(of_factor),
            "log_density_of_independent_coordinates": float(constant - count * log(2)),
            "log_density_of_independent_factor": float(constant),
        }


def check_integrals():
    """Confirms that the printed constant normalizes the density, at orders two and three."""
    with workdps(20):
        for eta in (mpf(1) / 2, mpf(1), mpf(2), mpf(7) / 2):
            constant = exp(log_constant(2, eta))
            total = quad(lambda r, eta=eta: (1 - r * r) ** (eta - 1), [-1, 0, 1]) / constant
            if not fabs(total - 1) <= mpf(10) ** -8:
                raise ValueError(f"Order 2, eta {eta}: {total}")
        for eta in (mpf(1), mpf(2), mpf(3)):
            # At order three, integrate over the third correlation between the limits that the first two set.
            def inner(a, b, eta=eta):
                half = sqrt((1 - a * a) * (1 - b * b))
                return quad(lambda c: (half * half - (c - a * b) ** 2) ** (eta - 1), [a * b - half, a * b + half])

            total = quad(inner, [-1, 1], [-1, 1], maxdegree=5) / exp(log_constant(3, eta))
            if not fabs(total - 1) <= mpf(10) ** -6:
                raise ValueError(f"Order 3, eta {eta}: {total}")


def cases():
    yield "three coefficients", 3, 2.0, [math.log(4), -math.log(9), math.log(4)]
    for order in (2, 3, 4, 8):
        for eta in (0.5, 1.0, 2.0, 4.0):
            count = order * (order - 1) // 2
            yield f"order {order} eta {eta}", order, eta, [round(1.5 * math.sin(k + 0.4), 4) for k in range(count)]
    yield "independent", 3, 1.0, [0.0, 0.0, 0.0]
    yield "almost independent", 4, 2.0, [1e-12, -2e-9, 3e-7, 1e-100, -4e-5, 6e-3]
    yield "upper tail", 2, 2.0, [80.0]
    yield "lower tail", 2, 1.0, [-80.0]
    yield "smallest diagonal", 2, 0.5, [1400.0]
    yield "several tails", 3, 1.0, [300.0, -600.0, 500.0]
    yield "tiny shape", 3, 1e-3, [0.7, -40.0, 9.0]
    yield "large shape", 4, 1e10, [1e-5, -2e-5, 7e-6, 3e-5, -1e-5, 4e-6]
    yield "huge shape", 2, 1e300, [1e-150]


if __name__ == "__main__":
    check_integrals()
    log_betas = []
    for shape in SHAPES:
        value = log_beta_half(shape)
        if 1e-10 < shape < 1e5:
            theirs = float(special.betaln(0.5, shape))
            if not fabs(value - theirs) <= 1e-10:
                raise ValueError(f"log B(1/2, {shape}): {float(value)!r}, but SciPy gives {theirs!r}")
        log_betas.append({"shape": shape, "value": float(value)})
    if not (
        fabs(log_beta_half(0.5) - log(pi)) <= mpf(10) ** -40
        and fabs(log_beta_half(1) - log(beta(0.5, 1))) <= 1e-40
    ):
        raise ValueError("The log beta function disagrees with its known values.")
    document = {
        "versions": {p: version(p) for p in ("mpmath", "scipy")},
        "log_beta_half": log_betas,
        "cases": [case(*arguments) for arguments in cases()],
        "log_density_changes": log_density_changes(),
    }
    text = json.dumps(document, indent=1, allow_nan=False) + "\n"
    (Path(__file__).parent / "lkj.json").write_text(text, encoding="utf-8", newline="\n")
