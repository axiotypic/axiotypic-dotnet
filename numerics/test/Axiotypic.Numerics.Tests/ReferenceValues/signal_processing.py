"""Regenerate the offline transform and correlation cases with uv run --locked signal_processing.py."""

import json
from importlib.metadata import version
from pathlib import Path

import numpy as np
from scipy import fft, signal


def check(actual, expected):
    np.testing.assert_allclose(actual, expected, rtol=2e-13, atol=2e-13)
    return actual


def parts(data):
    return [data.real.tolist(), data.imag.tolist()]


def transforms(rng):
    for i, n in enumerate((1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 15, 16, 17, 23, 25, 30, 31,
                           32, 37, 48, 64, 65, 97, 128, 257)):
        z = rng.normal(size=n) + 1j * rng.normal(size=n)
        norm = ("backward", "forward", "ortho")[i % 3]
        forward = check(fft.fft(z, norm=norm), np.fft.fft(z, norm=norm))
        inverse = check(np.fft.ifft(z, norm=norm), fft.ifft(z, norm=norm))
        real = check(np.fft.rfft(z.real, norm=norm), fft.rfft(z.real, norm=norm))
        # Independent inverse input, including imaginary DC and Nyquist components.
        half = z[:n // 2 + 1]
        restored = check(fft.irfft(half, n, norm=norm), np.fft.irfft(half, n, norm=norm))
        yield dict(name=f"{norm}-{n}", normalization=norm, input=parts(z), forward=parts(forward),
                   inverse=parts(inverse), real=parts(real), restored=restored.tolist())


def grids():
    for n in (1, 2, 3, 4, 5, 6, 7, 8, 9, 15, 16, 31, 32):
        spacing = (-0.125, 0.2, 1.0)[n % 3]
        frequencies = check(np.fft.fftfreq(n, spacing), fft.fftfreq(n, spacing))
        positive = check(fft.rfftfreq(n, spacing), np.fft.rfftfreq(n, spacing))
        indices = np.arange(n)
        yield dict(name=f"grid-{n}", spacing=spacing, frequencies=frequencies.tolist(),
                   real=positive.tolist(), shift=np.fft.fftshift(indices).tolist(),
                   inverseShift=np.fft.ifftshift(indices).tolist())


def long_signals(rng):
    # Repeat short input vectors and record selected bins, including the
    # frequencies either side of the real Nyquist boundary and the last bin.
    for n in (1009, 2048, 8192, 65537):
        period = rng.normal(size=113) + 1j * rng.normal(size=113)
        z = np.resize(period, n)
        bins = [0, 1, 2, n // 113, n // 7, n // 2 - 1, n // 2]
        full_bins = bins + [n // 2 + 1, n - 2, n - 1]
        forward = fft.fft(z, norm="ortho")
        real = np.fft.rfft(z.real, norm="ortho")
        check(forward, np.fft.fft(z, norm="ortho"))
        check(real, fft.rfft(z.real, norm="ortho"))
        yield dict(name=f"periodic-{n}", length=n, period=parts(period), bins=full_bins,
                   forward=parts(forward[full_bins]), real=parts(real[bins]))


def products(rng):
    for n, m in ((1, 1), (1, 6), (5, 1), (2, 2), (2, 3), (3, 2), (3, 4), (4, 3),
                 (4, 8), (8, 4), (11, 11), (13, 7), (17, 6), (23, 29), (64, 17), (127, 32)):
        x, y = rng.normal(size=n), rng.normal(size=m)
        full_lags = signal.correlation_lags(n, m, mode="full")
        for mode in ("full", "same", "valid"):
            convolution = signal.convolve(x, y, mode=mode, method="direct")
            check(convolution, signal.fftconvolve(x, y, mode=mode))
            correlation = signal.correlate(x, y, mode=mode, method="direct")
            check(correlation, signal.correlate(x, y, mode=mode, method="fft"))
            # NumPy's same mode returns max(n, m) elements. SciPy keeps n.
            if mode != "same" or n >= m:
                check(convolution, np.convolve(x, y, mode=mode))
                check(correlation, np.correlate(x, y, mode=mode))
            # Crop full lags with the output, including even kernels and odd n.
            start = (len(full_lags) - len(correlation)) // 2
            lags = full_lags[start:start + len(correlation)]
            for lag, value in zip(lags, correlation, strict=True):
                check(value, sum(x[j + lag] * y[j] for j in range(m) if 0 <= j + lag < n))
            yield dict(name=f"{mode}-{n}-{m}", mode=mode, x=x.tolist(), y=y.tolist(), lags=lags.tolist(),
                       convolution=convolution.tolist(), correlation=correlation.tolist())


def statistics(rng):
    for n in (2, 3, 4, 7, 8, 9, 13, 16, 25, 31, 64, 131, 256):
        x = rng.normal(size=n) + 2.5
        centered = x - np.mean(x)
        raw = np.correlate(centered, centered, "full")[n - 1:]
        check(raw, signal.correlate(centered, centered, method="fft")[n - 1:])
        yield dict(name=f"lags-{n}", x=x.tolist(), covariance=(raw / n).tolist(),
                   adjusted=(raw / np.arange(n, 0, -1)).tolist(),
                   correlation=(raw / raw[0]).tolist())


if __name__ == "__main__":
    rng = np.random.default_rng(1700)
    data = dict(versions={name: version(name) for name in ("numpy", "scipy")},
                transforms=list(transforms(rng)), grids=list(grids()),
                products=list(products(rng)), statistics=list(statistics(rng)),
                longSignals=list(long_signals(rng)))
    # Keep each reference case on one line, as in linear_algebra.py.
    groups = []
    for key, rows in data.items():
        if isinstance(rows, list):
            entries = [json.dumps(row, allow_nan=False) for row in rows]
            value = "[\n    " + ",\n    ".join(entries) + "\n  ]"
        else:
            value = json.dumps(rows)
        groups.append(f'  "{key}": {value}')
    Path(__file__).with_suffix(".json").write_text(
        "{\n" + ",\n".join(groups) + "\n}\n", encoding="utf-8", newline="\n")
