"""Regenerate special_functions.json with uv run --locked special_functions.py.

The log gamma and digamma functions, which mpmath calculates with 60 digits at the exact binary value of each argument.
The script stops if another calculation disagrees. That is SciPy for most arguments. SciPy's log gamma loses digits next
to its zeros at 1 and 2 and overflows for a subnormal argument, so a series checks those.
"""

import json
import math
from importlib.metadata import version
from pathlib import Path

import mpmath
from scipy import special

TARGET = Path(__file__).with_name("special_functions.json")

# Log gamma is zero at 1 and 2, and digamma is zero near 1.46.
NEAR = [sign * size for size in (2**-52, 1e-15, 1e-12, 1e-7, 1e-4, 0.01, 0.2) for sign in (-1, 1)]
ARGUMENTS = sorted(
    {
        *(zero + offset for zero in (1.0, 2.0, 1.4616321449683622) for offset in (0.0, *NEAR)),
        # The library changes its method at 1/2, 3 and 12.
        *(
            value
            for edge in (0.5, 3.0, 12.0)
            for value in (math.nextafter(edge, 0), edge, math.nextafter(edge, math.inf))
        ),
        *(5e-324, 1e-310, 2.2250738585072014e-308, 1e-300, 1e-100, 1e-20, 1e-9, 1e-3, 0.1, 0.3, 0.45),
        *(0.55, 0.625, 0.7, 1.3, 1.5, 1.6, 2.4, 2.5, 2.7, 2.9, 3.1, 3.5, 4.0, 5.0, 7.25, 10.0, 11.5),
        *(20.0, 100.0, 1234.5, 1e6, 1e10, 1e15, 1e17, 1e100, 1e300, 2.5e305),
    }
)


def check_log_gamma(z):
    """Log gamma from SciPy or, where SciPy is not accurate, from its series about 1."""
    if z < 2.2250738585072014e-308:
        return -math.log(z)
    zero = 1 if abs(z - 1) < 0.05 else 2 if abs(z - 2) < 0.05 else None
    if zero is None:
        return float(special.gammaln(z))
    # DLMF 5.7.3, https://dlmf.nist.gov/5.7.E3. Log gamma at 2 + x is log gamma at 1 + x plus ln(1 + x).
    x = mpmath.mpf(z) - zero
    series = -mpmath.euler * x + mpmath.fsum(mpmath.zeta(k) * (-x) ** k / k for k in range(2, 50))
    return float(series if zero == 1 else series + mpmath.log1p(x))


def entry(z):
    with mpmath.workdps(60):
        log_gamma, digamma = float(mpmath.loggamma(z)), float(mpmath.digamma(z))
        check = check_log_gamma(z)
    if not math.isclose(log_gamma, check, rel_tol=1e-13):
        raise RuntimeError(f"The values of log gamma at {z!r} are {log_gamma!r} and {check!r}.")
    # The smallest arguments have a digamma beyond the range of a double.
    if math.isinf(digamma):
        return {"z": z, "logGamma": log_gamma}
    check = float(special.digamma(z))
    if not math.isclose(digamma, check, rel_tol=1e-13, abs_tol=1e-15):
        raise RuntimeError(f"The values of digamma at {z!r} are {digamma!r} and {check!r}.")
    return {"z": z, "logGamma": log_gamma, "digamma": digamma}


if __name__ == "__main__":
    result = {
        "versions": {name: version(name) for name in ("mpmath", "scipy")},
        "values": [entry(z) for z in ARGUMENTS],
    }
    TARGET.write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8", newline="\n")
