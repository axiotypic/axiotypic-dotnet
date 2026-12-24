"""Writes the gamma and exponential values that GammaReferenceTests compares with.

Run `uv run --locked gamma_exponential.py` in this directory. README.md defines the scale of each tolerance.
"""

from distributions import case, check, misfit, write
from mpmath import exp, fabs, log, loggamma, mp, mpf, psi
from scipy import stats

# Shape, rate and the logarithm of the value.
GAMMA = [
    (2.0, 3.0, -0.4), (1.0, 1.0, 0.0), (0.5, 0.1, 1.5), (30.0, 4.0, 2.0), (30.0, 4.0, -3.0), (30.0, 4.0, 4.0),
    (0.001, 1.0, -900.0), (0.001, 1.0, 3.0), (1e-10, 2.0, -5.0), (1e-10, 2.0, -1e9), (1e-300, 1.0, -0.2),
    (1e-300, 1e200, -700.0), (3.0, 1e-200, 461.0), (3.0, 1e300, -690.0), (3.0, 1.0, -1000.0), (3.0, 1.0, 709.0),
    (0.49, 1.0, -0.5), (11.9, 2.0, 1.8), (12.1, 2.0, 1.8), (1e6, 1.0, 13.8155), (1e6, 1e6, 0.0015), (1e6, 2.0, 13.0),
    (1e10, 1e10, 1e-5), (1e15, 1.0, 34.538776394910684), (1e15, 1e3, 27.6310211),
]  # fmt: skip

SMALLEST, LARGEST = 5e-324, 1.7976931348623157e308

# Shape, rate and an observed value.
GAMMA_DATA = [
    (2.0, 3.0, 0.4), (1.0, 2.0, 1e-300), (0.5, 0.1, 25.0), (30.0, 4.0, 7.0), (0.001, 1.0, SMALLEST),
    (3.0, 1e-308, LARGEST), (3.0, 1.0, SMALLEST), (1e6, 1.0, 1_000_800.0),
    (1e15, 1e3, 1.00000003e12), (1e-300, 1.0, 0.7),
]  # fmt: skip

# Rate and the logarithm of the value.
EXPONENTIAL = [
    (1.0, 0.0), (0.2, 1.9), (3.0, -5.0), (1.0, -1000.0), (1e-200, 461.0), (1e300, -690.0), (1.0, 709.0),
]  # fmt: skip

# Rate and an observed value.
EXPONENTIAL_DATA = [
    (1.0, 0.0), (0.2, 0.0), (0.2, 1.9), (3.0, 20.0), (1.0, SMALLEST), (1e-308, LARGEST), (1e300, 1e-300),
]  # fmt: skip


def gamma_terms(shape, rate, log_value):
    """The log density of the logarithm of a value, its derivatives, and the sizes of what a double cannot avoid."""
    a, b, u = mpf(shape), mpf(rate), mpf(log_value)
    log_mean = u + log(b)
    m = exp(log_mean)
    # A double holds the logarithm of m with an error of this size, and so m with a relative error.
    shift = fabs(u) + fabs(log(b))
    # Far from the balance point, the ratio of m to the shape can only come from its logarithm.
    far = fabs(log(a)) if fabs(m / a - 1) > mpf(1) / 2 else mpf(0)
    ratio = fabs(log_mean - log(a))
    slope_size = fabs(a - m) + m * (1 + shift)
    return (
        a * log_mean - m - loggamma(a),
        1 + fabs(log(a)) + misfit(a, m) + fabs(a - m) * shift + a * far,
        [log_mean - psi(0, a), (a - m) / b, a - m],
        [log(a) - psi(0, a) + ratio + shift + far, slope_size / b, slope_size],
    )


def gamma_case(shape, rate, log_value):
    value, scale, derivatives, scales = gamma_terms(shape, rate, log_value)
    name = f"shape={shape!r} rate={rate!r} logValue={log_value!r}"
    if 1e-3 <= shape <= 1e4 and 1e-3 < rate < 1e3 and abs(log_value) < 30:
        check(name, value - log_value, stats.gamma.logpdf(float(exp(mpf(log_value))), shape, scale=1 / rate))
    return case(name, [shape, rate, log_value], value, scale, derivatives, scales, jacobian=float(log_value))


def gamma_data_case(shape, rate, observed):
    x = mpf(observed)
    value, scale, derivatives, scales = gamma_terms(shape, rate, log(x))
    name = f"shape={shape!r} rate={rate!r} observed={observed!r}"
    if 1e-3 <= shape <= 1e4 and 1e-3 < rate < 1e3 and observed > 1e-10:
        check(name, value - log(x), stats.gamma.logpdf(observed, shape, scale=1 / rate))
    return case(
        name,
        [shape, rate, observed],
        value - log(x),
        scale + fabs(log(x)),
        derivatives[:2],
        scales[:2],
        jacobian=float(log(x)),
    )


def exponential_case(rate, log_value):
    b, u = mpf(rate), mpf(log_value)
    m = b * exp(u)
    size = 1 + m
    name = f"rate={rate!r} logValue={log_value!r}"
    if 1e-3 < rate < 1e3 and abs(log_value) < 30:
        check(name, log(b) - m, stats.expon.logpdf(float(exp(u)), scale=1 / rate))
    return case(
        name,
        [rate, log_value],
        log(b) - m + u,
        1 + fabs(log(b)) + fabs(u) + m,
        [(1 - m) / b, 1 - m],
        [size / b, size],
        jacobian=float(u),
    )


def exponential_data_case(rate, observed):
    b, x = mpf(rate), mpf(observed)
    name = f"rate={rate!r} observed={observed!r}"
    if 1e-3 < rate < 1e3 and observed < 1e3:
        check(name, log(b) - b * x, stats.expon.logpdf(observed, scale=1 / rate))
    return case(
        name,
        [rate, observed],
        log(b) - b * x,
        1 + fabs(log(b)) + b * x,
        [1 / b - x],
        [1 / b + x],
    )


def main():
    # A log gamma value near 1e303 minus another must keep the digits of a double after the point.
    mp.dps = 700
    write(
        "gamma_exponential.json",
        {
            "gamma": [gamma_case(*c) for c in GAMMA],
            "gammaData": [gamma_data_case(*c) for c in GAMMA_DATA],
            "exponential": [exponential_case(*c) for c in EXPONENTIAL],
            "exponentialData": [exponential_data_case(*c) for c in EXPONENTIAL_DATA],
        },
    )


if __name__ == "__main__":
    main()
