"""The SciPy side of each case. Compare.cs runs it through eng/benchmarks/suite/serve.py.

Each function takes the size and the input arrays, and does the work that is not timed. It returns the call to time and
a function that turns the result into the array to compare with Axiotypic.
"""

import numpy as np
from scipy import fft, integrate, linalg, optimize, stats

PACKAGES = ["numpy", "scipy"]


def least_squares(size, design, response):
    design = design.reshape(-1, size)
    # gelsy uses a QR factorization with pivoting, as Axiotypic does. The default of SciPy, gelsd, uses a slower SVD.
    return lambda: linalg.lstsq(design, response, lapack_driver="gelsy"), lambda fit: fit[0]


def fourier(size, real, imaginary):
    signal = real + 1j * imaginary
    return lambda: fft.fft(signal), lambda spectrum: np.concatenate([spectrum.real, spectrum.imag])


def bounded_minimum(size, start, lower, upper):
    bounds = optimize.Bounds(lower, upper)
    # Without ftol=0, SciPy also stops when the value changes little, before the slope is as small as Axiotypic's.
    options = {"maxcor": 10, "gtol": 1e-6, "ftol": 0}

    def rosenbrock(x):
        error = x[1:] - x[:-1] ** 2
        shift = x[:-1] - 1
        gradient = np.zeros_like(x)
        gradient[:-1] = 2 * shift - 400 * x[:-1] * error
        gradient[1:] += 200 * error
        return 100 * error @ error + shift @ shift, gradient

    def answer(result):
        if not result.success:
            raise ArithmeticError(f"The search stopped early: {result.message}")
        return np.append(result.x, result.fun)

    return lambda: optimize.minimize(
        rosenbrock, start, jac=True, method="L-BFGS-B", bounds=bounds, options=options), answer


def differential_equation(size, initial):
    def pair(t, y):
        # For two equations, plain numbers are faster than arrays.
        prey, predators = y
        return [prey * (1.5 - predators), predators * (prey - 3)]

    def pairs(t, y):
        prey, predators = y[::2], y[1::2]
        derivative = np.empty_like(y)
        derivative[::2] = prey * (1.5 - predators)
        derivative[1::2] = predators * (prey - 3)
        return derivative

    def answer(solution):
        if not solution.success:
            raise ArithmeticError(f"The solver stopped early: {solution.message}")
        return solution.y[:, -1]

    function = pair if size == 2 else pairs
    return lambda: integrate.solve_ivp(function, (0, 12), initial, method="RK45", rtol=1e-7, atol=1e-10), answer


def bootstrap(size, sample):
    def interval():
        return stats.bootstrap((sample,), np.mean, n_resamples=9_999, method="BCa", rng=729).confidence_interval

    return interval, lambda ends: [ends.low, ends.high]


CASES = {
    "least-squares": least_squares,
    "fourier": fourier,
    "l-bfgs-b": bounded_minimum,
    "rk45": differential_equation,
    "bootstrap": bootstrap,
}
