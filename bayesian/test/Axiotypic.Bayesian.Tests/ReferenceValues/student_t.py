"""Writes the Student t and half-Student t values that StudentTReferenceTests compares with.

Run `uv run --locked student_t.py` in this directory. README.md defines the scale of each tolerance.
"""

from distributions import case, check, write
from mpmath import fabs, gamma, log, loggamma, mp, mpf, pi, psi, sqrt
from scipy import stats

# Degrees of freedom, location, scale and value.
STUDENT_T = [
    (4.0, 0.0, 1.0, 0.0), (4.0, 0.3, 2.0, -1.7), (4.0, 0.3, 2.0, 25.0), (1.0, 0.0, 1.0, 3.0), (1.0, -2.0, 0.5, -2.0),
    (0.5, 0.0, 1.0, 0.7), (0.1, 1.0, 3.0, 1e5), (2.5, 1e10, 3.0, 10_000_000_007.0), (30.0, 1.0, 1e-8, 1.00000005),
    (1e-10, 0.0, 1.0, 1.5), (1e-10, 0.0, 1.0, 1e250), (1e-300, 0.0, 1.0, 1.5), (1e-300, 0.0, 1.0, 1e300),
    (3.0, 0.0, 1.0, 1e200), (1.0, 0.0, 1e-5, 1e300), (3.0, 0.0, 1.0, 1e-200), (23.9, 0.0, 1.0, 1.0),
    (24.1, 0.0, 1.0, -1.7), (100.0, 0.0, 1.0, 2.0), (1e5, 0.0, 1.0, 400.0), (1e6, 0.0, 1.0, 1.3), (1e10, 5.0, 2.0, 2.0),
    (1e15, 0.0, 1.0, 2.0), (1e15, 0.0, 1.0, 1e9), (1e300, 0.0, 1.0, -3.0), (1e300, 0.0, 1.0, 30.0),
    (4.0, 0.0, 1e200, 3e199), (4.0, 0.0, 1e-300, 2e-300),
]  # fmt: skip

# Degrees of freedom, scale and the logarithm of the value.
HALF_STUDENT_T = [
    (4.0, 1.0, 0.0), (3.0, 2.5, 1.7), (3.0, 2.5, -4.0), (1.0, 5.0, 1.0), (1.0, 5.0, 1.6094379124341003),
    (1.0, 1.0, -700.0), (1.0, 1.0, 700.0), (1.0, 1e-200, 400.0), (1.0, 1e200, -400.0), (1.0, 1.0, -1000.0),
    (1.0, 1.0, 1000.0), (0.01, 1.0, 650.0), (0.5, 0.2, 30.0), (1e-300, 1.0, 2.0), (1e-300, 1.0, 600.0),
    (1e-10, 3.0, -9.0), (24.1, 0.7, 0.4), (1e6, 1.0, 0.3), (1e10, 2.0, 1.2), (1e15, 1.0, 0.7), (1e15, 1.0, 20.0),
    (1e300, 1.0, 1.0), (1e300, 1.0, 345.0),
]  # fmt: skip

SMALLEST, LARGEST = 5e-324, 1.7976931348623157e308

# Degrees of freedom, scale and an observed value.
HALF_STUDENT_T_DATA = [
    (4.0, 1.0, 0.0), (1.0, 5.0, 0.0), (4.0, 0.7, 0.3), (1.0, 2.0, 5.5), (0.3, 1.0, 40.0), (1.0, 1.0, SMALLEST),
    (1.0, 1.0, LARGEST), (1.0, 1e300, LARGEST), (1e-300, 1.0, 2.0), (1e8, 3.0, 9.0), (1e300, 1e-300, 2e-300),
]  # fmt: skip

# Degrees of freedom above 1, where the mean of a half-Student t exists.
HALF_STUDENT_T_MEAN = [1 + 2**-52, 1.001, 1.5, 2.0, 4.0, 23.9, 24.1, 1e3, 1e10, 1e300]


def standard(nu, z):
    """The log density of a standard Student t, its derivatives for z and nu, and the sizes of their terms."""
    a = nu / 2
    s = z * z / nu
    q = s / (1 + s)
    tail = log(1 + s)
    value = loggamma(a + mpf(1) / 2) - loggamma(a) - log(pi * nu) / 2 - (nu + 1) / 2 * tail
    constant = (psi(0, a + mpf(1) / 2) - psi(0, a) - 1 / nu) / 2
    slope = -(nu + 1) * z / (nu + z * z)
    value_size = 1 + fabs(log(min(nu, mpf(1)))) + (nu + 1) / 2 * tail + (nu + 1) * q
    shape_size = (tail - q) / 2 + q / (2 * nu) + constant
    return value, slope, constant - tail / 2 + (nu + 1) / (2 * nu) * q, q, value_size, shape_size


def student_t_case(freedom, location, scale, observed):
    nu, mu, s, x = mpf(freedom), mpf(location), mpf(scale), mpf(observed)
    z = (x - mu) / s
    value, slope, shape, q, value_size, shape_size = standard(nu, z)
    name = f"freedom={freedom!r} location={location!r} scale={scale!r} observed={observed!r}"
    if 0.1 <= freedom <= 1e6 and 1e-3 < scale < 1e3 and fabs(z) < 1e6:
        check(name, value - log(s), stats.t.logpdf(observed, freedom, loc=location, scale=scale))
    return case(
        name,
        [freedom, location, scale, observed],
        value - log(s),
        value_size + fabs(log(s)),
        [shape, -slope / s, (-z * slope - 1) / s],
        [shape_size, fabs(slope) / s, (1 + (nu + 1) * q) / s],
    )


def half_student_t_case(freedom, scale, log_value):
    nu, s, u = mpf(freedom), mpf(scale), mpf(log_value)
    z = mp.exp(u) / s
    value, slope, shape, q, value_size, shape_size = standard(nu, z)
    density = log(mpf(2)) + value - log(s)
    # A double holds the logarithm of z with an error of this size, and so z with a relative error.
    shift = fabs(u) + fabs(log(s))
    derivative = 1 + z * slope
    derivative_size = 1 + (nu + 1) * q * (1 + 2 * (1 - q) * shift)
    name = f"freedom={freedom!r} scale={scale!r} logValue={log_value!r}"
    if 0.1 <= freedom <= 1e6 and fabs(log(z)) < 10:
        check(name, density, mpf(float(stats.t.logpdf(float(mp.exp(u)), freedom, scale=scale))) + log(mpf(2)))
    return case(
        name,
        [freedom, scale, log_value],
        density + u,
        value_size + shift * (1 + (nu + 1) * q),
        [shape, -derivative / s, derivative],
        [shape_size + (q * q + q * (1 - q) / nu) * shift, derivative_size / s, derivative_size],
        jacobian=float(u),
    )


def half_student_t_data_case(freedom, scale, observed):
    result = student_t_case(freedom, 0.0, scale, observed)
    nu, s, x = mpf(freedom), mpf(scale), mpf(observed)
    return result | {
        "name": f"freedom={freedom!r} scale={scale!r} observed={observed!r}",
        "inputs": [freedom, scale, observed],
        "value": float(log(mpf(2)) + standard(nu, x / s)[0] - log(s)),
        "gradient": [result["gradient"][0], result["gradient"][2]],
        "gradientTolerance": [result["gradientTolerance"][0], result["gradientTolerance"][2]],
    }


def half_student_t_mean_case(freedom):
    nu = mpf(freedom)
    log_ratio = loggamma((nu + 1) / 2) - loggamma(nu / 2)
    value = 2 * sqrt(nu / pi) * mp.exp(log_ratio) / (nu - 1)
    if freedom == 4.0:
        exact = 2 * sqrt(nu / pi) * gamma(mpf(5) / 2) / (gamma(mpf(2)) * 3)
        if fabs(value - exact) > mpf("1e-30"):
            raise SystemExit("The mean of a half-Student t with 4 degrees of freedom is wrong.")
    return case(f"freedom={freedom!r}", [freedom], value, value, [], [])


def main():
    # A log gamma value near 1e303 minus another must keep the digits of a double after the point.
    mp.dps = 700
    write(
        "student_t.json",
        {
            "studentT": [student_t_case(*c) for c in STUDENT_T],
            "halfStudentT": [half_student_t_case(*c) for c in HALF_STUDENT_T],
            "halfStudentTData": [half_student_t_data_case(*c) for c in HALF_STUDENT_T_DATA],
            "halfStudentTMean": [half_student_t_mean_case(c) for c in HALF_STUDENT_T_MEAN],
        },
    )


if __name__ == "__main__":
    main()
