"""Derives the coefficients in DistributionCoefficients.cs from the definitions of the functions.

Run `uv run --locked coefficients.py` in this directory. It calculates with 50 digits, fits Chebyshev series until
what they leave out is below a quarter of the rounding of a double, and writes the C# file.
"""

from pathlib import Path

from mpmath import atanh, cos, erfc, erfinv, euler, exp, log, mp, mpf, nstr, pi, sqrt

mp.dps = 50
TARGET = Path(__file__).parents[3] / "src" / "Axiotypic.Numerics" / "DistributionCoefficients.cs"
NEGLIGIBLE = mpf(2) ** -55


def chebyshev(function, low, high, nodes=90):
    """The Chebyshev series of a function between two limits, as short as NEGLIGIBLE allows."""
    low, high = mpf(low), mpf(high)
    angles = [pi * (k + mpf(1) / 2) / nodes for k in range(nodes)]
    values = [function((high - low) / 2 * cos(a) + (high + low) / 2) for a in angles]
    series = [2 * sum(v * cos(j * a) for v, a in zip(values, angles, strict=True)) / nodes for j in range(nodes)]
    series[0] /= 2
    allowed, left_out = NEGLIGIBLE / 4 * min(abs(v) for v in values), mpf(0)
    while left_out + abs(series[-1]) <= allowed:
        left_out += abs(series.pop())
    return series


def upper_normal(y):
    return erfc(y / sqrt(2)) / 2


def scaled_upper_normal(t):
    """(y + 5) exp(y^2 / 2) Q(y), where t = (y - 5) / (y + 5) maps nonnegative y to [-1, 1)."""
    y = 5 * (1 + t) / (1 - t)
    if y < 1000:
        return (y + 5) * exp(y * y / 2) * upper_normal(y)
    return (y + 5) * (1 / y - 1 / y**3 + 3 / y**5 - 15 / y**7) / sqrt(2 * pi)


def gamma_correction(function):
    """In 1 / (z + 1/2) - 0.54, the interval 1/2 <= z <= 12 becomes [-0.46, 0.46].

    Scaling by z keeps each correction nearly constant. Return ordinary powers in ascending order for Horner's rule.
    """
    width = mpf("0.46")
    polynomial, error = mp.chebyfit(
        lambda t: function(1 / (t + mpf("0.54")) - mpf("0.5")), [-width, width], 24, error=True
    )
    assert error < NEGLIGIBLE * abs(polynomial[-1])
    return polynomial[::-1]


def atanh_tail():
    """(atanh(s) / s - 1) / s^2 as a polynomial in s^2, for s from -1/3 to 1/3, in ascending order."""

    def tail(square):
        # The interpolation never asks for zero itself, where the limit is 1/3.
        s = sqrt(square)
        return (atanh(s) / s - 1) / square

    polynomial, error = mp.chebyfit(tail, [0, mpf(1) / 9], 11, error=True)
    assert error < NEGLIGIBLE * abs(polynomial[-1])
    return polynomial[::-1]


def scaled_stirling_error(z):
    return z * (mp.loggamma(z) - (z - mpf("0.5")) * log(z) + z - log(2 * pi) / 2)


def scaled_digamma_error(z):
    return z * (log(z) - mp.digamma(z)) - mpf("0.5")


def log_gamma_ratio(z):
    """ln gamma(z) / ((1 - z) (2 - z)), which has no zeros or poles for positive z."""
    if abs(z - 1) < mpf(10) ** -20:
        return +euler
    if abs(z - 2) < mpf(10) ** -20:
        return 1 - euler
    return mp.loggamma(z) / ((1 - z) * (2 - z))


def log_gamma_near_zeros():
    """In 1 / (z + 5/4) - 0.4, the interval 1/2 <= z <= 3 is within [-0.172, 0.172]. Return ascending powers."""
    width = mpf("0.172")
    polynomial, error = mp.chebyfit(
        lambda t: log_gamma_ratio(1 / (t + mpf("0.4")) - mpf("1.25")), [-width, width], 26, error=True
    )
    # The ratio falls with z, so it is smallest at 3.
    assert error < NEGLIGIBLE * log_gamma_ratio(mpf(3))
    return polynomial[::-1]


def central_quantile(square):
    """The normal quantile of 1/2 + q, over q, as a function of q^2."""
    q = sqrt(square)
    return sqrt(2) * erfinv(2 * q) / q


def tail_quantile(r):
    """The y with Q(y) = exp(-r^2), by Newton's method on the logarithm."""
    y = sqrt(2) * r if r > 1.3 else mpf(1)
    while True:
        q = upper_normal(y)
        step = (log(q) + r * r) * q * sqrt(2 * pi) * exp(y * y / 2)
        y += step
        if abs(step) < mpf(10) ** -45:
            return y


def divide(a, b, length):
    result = []
    for n in range(length):
        result.append((a[n] - sum(result[i] * b[n - i] for i in range(n))) / b[0])
    return result


def gamma_expansion(orders, length):
    """Power series in eta of the C_k in Temme's uniform expansion of the incomplete gamma function.

    Q(a, x) = erfc(eta sqrt(a / 2)) / 2 + exp(-a eta^2 / 2) / sqrt(2 pi a) * sum of C_k(eta) / a^k, where
    eta^2 / 2 = mu - ln(1 + mu), mu = (x - a) / a and eta has the sign of mu. Differentiating by eta gives
    C_0 = 1 / mu - 1 / eta and C_k = C_(k-1)' / eta + g_k / mu. Each g_k is the number that cancels 1 / eta.
    """
    size = length + 2 * orders + 4
    # mu = eta m(eta), from mu mu' = eta (1 + mu).
    m = [mpf(1)]
    for n in range(1, size):
        known = sum(m[i] * m[n - i] * (n - i + 1) for i in range(1, n))
        m.append((m[n - 1] - known) / (n + 2))
    # 1 / mu = w(eta) / eta.
    w = divide([mpf(1)] + [mpf(0)] * (size - 1), m, size)
    c = w[1:]
    rows = [c]
    for _ in range(1, orders):
        slope = [(n + 1) * c[n + 1] for n in range(len(c) - 1)]
        c = [slope[n + 1] - slope[0] * w[n + 1] for n in range(len(slope) - 1)]
        rows.append(c)
    return [row[:length] for row in rows]


def table(name, summary, values):
    lines = [f"    /// <summary>{summary}</summary>", f"    public static ReadOnlySpan<double> {name} =>", "    ["]
    lines += [f"        {float(v)!r}," for v in values]
    return "\n".join(lines + ["    ];"])


GAMMA_ORDERS, GAMMA_LENGTH = 10, 26

if __name__ == "__main__":
    rows = gamma_expansion(GAMMA_ORDERS, GAMMA_LENGTH)
    near = sqrt(-log(mpf("0.125")))
    tables = [
        table(
            "ScaledUpperNormal",
            "(y + 5) exp(y²/2) Q(y) for y ≥ 0, by (y - 5) / (y + 5).",
            chebyshev(scaled_upper_normal, -1, 1),
        ),
        table(
            "CentralNormalQuantile",
            "The quantile of 1/2 + q over q, for |q| ≤ 0.375, by q² from 0 to 0.140625.",
            chebyshev(central_quantile, 0, mpf("0.140625")),
        ),
        table(
            "NearNormalQuantile",
            "The y with Q(y) = exp(-r²), by r from √ln 8 to 4.",
            chebyshev(tail_quantile, near, 4),
        ),
        table(
            "MiddleNormalQuantile",
            "The y with Q(y) = exp(-r²), by r from 4 to 10.",
            chebyshev(tail_quantile, 4, 10),
        ),
        table(
            "FarNormalQuantile",
            "The y with Q(y) = exp(-r²), by r from 10 to 27.5.",
            chebyshev(tail_quantile, 10, mpf("27.5")),
        ),
        table(
            "GammaExpansion",
            f"Power series in η of Temme's C₀ to C₉, {GAMMA_LENGTH} coefficients each.",
            [v for row in rows for v in row],
        ),
        table(
            "ScaledStirlingError",
            "z times the Stirling error, in powers of 1 / (z + 1/2) - 0.54.",
            gamma_correction(scaled_stirling_error),
        ),
        table(
            "ScaledDigammaError",
            "z (ln(z) - ψ(z)) - 1/2, in powers of 1 / (z + 1/2) - 0.54.",
            gamma_correction(scaled_digamma_error),
        ),
        table(
            "AtanhTail",
            "(atanh(s) / s - 1) / s², in powers of s², for |s| ≤ 1/3.",
            atanh_tail(),
        ),
        table(
            "LogGammaRatio",
            "ln Γ(z) / ((1 - z) (2 - z)) for z from 1/2 to 3, in powers of 1 / (z + 5/4) - 0.4.",
            log_gamma_near_zeros(),
        ),
    ]
    text = f"""// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>
/// Coefficients of the distribution functions. <c>coefficients.py</c>, beside the reference values of the tests,
/// derives them from the definitions and writes this file. The first five are Chebyshev series.
/// </summary>
internal static class DistributionCoefficients
{{
    public const int GammaExpansionLength = {GAMMA_LENGTH};

{(chr(10) * 2).join(tables)}
}}
"""
    TARGET.write_text(text, encoding="utf-8", newline="\n")
    print(nstr(rows[0][:4], 12), nstr(rows[1][:3], 12), [nstr(abs(r[-1]), 2) for r in rows])
