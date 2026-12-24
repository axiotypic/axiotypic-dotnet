"""Writes the negative binomial values that NegativeBinomialReferenceTests compares with.

Run `uv run --locked negative_binomial.py` in this directory. README.md defines the scale of each tolerance.
"""

from distributions import LARGEST_COUNT, case, check, misfit, write
from mpmath import exp, fabs, log, log1p, loggamma, mp, mpf, psi
from scipy import stats

# Count, mean and overdispersion.
MEAN = [
    (3, 2.5, 0.7), (0, 2.5, 0.7), (0, 0.01, 2.0), (1, 1e-5, 1e5), (5, 1e-300, 1.0), (0, 1e-300, 1.0), (12, 3.0, 1e5),
    (3, 2.5, 1e-12), (3, 2.5, 1e-8), (0, 2.5, 1e-12), (0, 2.5, 1e-8), (50, 20.0, 1e-12), (50, 20.0, 1e-8),
    (50, 20.0, 0.0),
    (3, 2.5, 1e-10), (3, 2.5, 1e-300), (3, 2.5, 0.0), (0, 2.5, 0.0), (3, 2.5, 1e10), (0, 2.5, 1e300), (3, 2.5, 1e300),
    (40, 38.0, 0.08), (40, 38.0, 0.09), (40, 40.0, 0.5), (1000, 900.0, 0.01), (30, 900.0, 0.01), (1000, 30.0, 0.01),
    (1_000_000, 1_000_500.0, 1e-3), (1_000_000, 1_000_500.0, 1e-6), (1_000_000, 1_000_500.0, 1e-12),
    (1_000_000, 1_000_500.0, 0.0), (LARGEST_COUNT, 2e9, 0.3), (LARGEST_COUNT, 2.1474e9, 1e-10),
    (LARGEST_COUNT, 1.0, 1.0),
    (0, 1e9, 1e-3), (7, 1e300, 1.0), (7, 1e15, 1e-15), (0, 1e-300, 0.0), (0, 1e-200, 1e200), (3, 1e-200, 1e200),
]  # fmt: skip

# Count, logarithm of the mean and overdispersion.
LOG_MEAN = [
    (3, 0.9, 0.7), (3, -800.0, 1.0), (0, -800.0, 1.0), (3, -800.0, 0.0), (3, 800.0, 1.0), (0, 800.0, 2.0),
    (3, 750.0, 1e-5), (10, 2.2, 1e-8), (100_000, 11.5, 1e-4), (3, -800.0, 1e300), (LARGEST_COUNT, 21.4875, 1e-9),
]  # fmt: skip


def terms(count, log_mean, mean, overdispersion):
    """The log probability, its derivatives for ln(mean) and the overdispersion, and the sizes of their terms."""
    y, k = mpf(count), mpf(overdispersion)
    spread = 1 + k * mean
    excess = (mean - y) / spread
    log_factorial = loggamma(y + 1)
    # A double holds the logarithm of the mean with a relative error, and so the mean with this one.
    rounding = 1 + fabs(log_mean)
    mean_size = (mean + y) / spread + mean * (1 + k * y) / spread**2 * fabs(log_mean)
    log_count = log(y) if count else mpf(0)
    if overdispersion == 0:
        size = 1 + log_count + misfit(y, mean) + fabs(excess) * rounding
        if fabs(excess) > y / 2:
            size += y * (fabs(log_mean) + log_count)
        slope = ((y - mean) ** 2 - y) / 2
        slope_size = excess**2 / 2 + y / 2 + (mpf(1) / 6 if count else 0) + fabs(excess) * mean * rounding
        return y * log_mean - mean - log_factorial, [y - mean, slope], size, [mean_size, slope_size]

    shape = 1 / k
    total = y + shape
    value = loggamma(total) - loggamma(shape) - log_factorial
    value += y * (log_mean + log(k)) - total * log(spread)
    ratio = (1 + k * y) / spread
    # The derivative for the shape, by the chain rule.
    by_shape = psi(0, total) - psi(0, shape) - log(spread) + 1 - ratio
    slope = -shape * shape * by_shape

    logs = log(spread) + log1p(k * y)
    size = (
        1 + log1p(k * y) + log_count + misfit(y, y + excess) + misfit(shape, shape - excess) + fabs(excess) * rounding
    )
    if fabs(excess) > y / 2:
        size += y * (fabs(log_mean) + logs + log_count)
    far = fabs(ratio - 1) > mpf(1) / 2
    if far:
        size += shape * logs
    deviance = shape * misfit(shape, shape - excess)
    slope_size = deviance + (shape * shape * logs if far else 0) + fabs(excess) * mean * rounding / spread
    if count:
        slope_size += y / (1 + k * y) / 2 + corrected(shape) + corrected(total) / (1 + k * y) ** 2
    return value, [-excess, slope], size, [mean_size, slope_size]


def corrected(z):
    """z² (ln(z) - psi(z)) - z / 2, which is about 1 / 12 for a large z and z / 2 near zero."""
    return z * z * (log(z) - psi(0, z)) - z / 2


def count_case(count, parameter, overdispersion, is_log):
    log_mean = mpf(parameter) if is_log else log(mpf(parameter))
    mean = exp(log_mean) if is_log else mpf(parameter)
    value, (by_log, slope), size, (by_log_size, slope_size) = terms(count, log_mean, mean, overdispersion)
    name = f"count={count} {'logMean' if is_log else 'mean'}={parameter!r} overdispersion={overdispersion!r}"
    if count <= 1e4 and 1e-6 < mean < 1e4:
        if overdispersion == 0:
            check(name, value, stats.poisson.logpmf(count, float(mean)))
        elif 1e-3 < overdispersion < 1e3:
            shape = 1 / overdispersion
            check(name, value, stats.nbinom.logpmf(count, shape, 1 / (1 + overdispersion * float(mean))))
    unit = 1 if is_log else mean
    return case(
        name,
        [count, parameter, overdispersion],
        value,
        size,
        [by_log / unit, slope],
        [by_log_size / unit, slope_size],
    )


def main():
    # A log gamma value near 1e303 minus another must keep the digits of a double after the point.
    mp.dps = 1000
    write(
        "negative_binomial.json",
        {
            "mean": [count_case(*c, is_log=False) for c in MEAN],
            "logMean": [count_case(*c, is_log=True) for c in LOG_MEAN],
        },
    )


if __name__ == "__main__":
    main()
