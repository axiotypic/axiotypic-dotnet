"""Write least_squares.json and nist_least_squares.json with uv run --locked least_squares.py."""

import argparse
import json
import re
from importlib.metadata import version
from pathlib import Path
from urllib.request import Request, urlopen

import numpy as np
from scipy import linalg, stats

NIST = "https://www.itl.nist.gov/div898/strd/lls/data/LINKS/DATA/"
DATASETS = ("Norris", "Pontius", "NoInt1", "NoInt2", "Filip", "Longley",
            "Wampler1", "Wampler2", "Wampler3", "Wampler4", "Wampler5")


def read_nist(source, directory):
    """Read a NIST file from its URL or a local copy, and split its description from its observations."""
    if directory is None:
        request = Request(source, headers={"User-Agent": "Axiotypic.Numerics reference generator"})
        with urlopen(request, timeout=30) as response:
            raw = response.read()
    else:
        raw = (directory / source.rsplit("/", 1)[1]).read_bytes()

    return raw.decode("ascii").replace("\r", "").rsplit("Data:", 1)


def nist_case(name, directory):
    source = NIST + name + ".dat"
    # Read the published estimates, standard deviations and ANOVA table directly.
    header, data = read_nist(source, directory)
    rows = np.loadtxt(data.splitlines()[1:])
    params = re.findall(r"^ *B(\d+) +(\S+) +(\S+) *$", header, re.M)
    estimates = [float(b) for _, b, _ in params]
    errors = [float(se) for _, _, se in params]
    intercept = params[0][0] == "0"
    regression = re.search(r"^Regression +(\d+) +(\S+) +(\S+) +(\S+)", header, re.M)
    residual = re.search(r"^Residual +(\d+) +(\S+) +(\S+)", header, re.M)
    f = float(regression[4])
    x = rows[:, 1:]
    if x.shape[1] == 1:
        # Construct the published polynomial basis, including powers 1 through 10 for Filip.
        x = np.vander(x[:, 0], len(params) - int(intercept) + 1, increasing=True)[:, 1:]
    assert len(rows) == int(residual[1]) + len(params)
    assert x.shape[1] == int(regression[1])
    return dict(name=name, source=source, x=x, y=rows[:, 0], intercept=intercept,
                coefficients=estimates, standardErrors=errors, df=int(residual[1]),
                sigma=float(re.search(r"Standard Deviation +(\S+)", header)[1]),
                r2=float(re.search(r"R-Squared +(\S+)", header)[1]),
                modelSS=float(regression[2]), residualSS=float(residual[2]),
                f=f if np.isfinite(f) else None)


def python_case(name, x, y, intercept):
    a = np.column_stack((np.ones(len(x)), x)) if intercept else x
    beta, _, rank, _ = np.linalg.lstsq(a, y, rcond=None)
    solution, _, scipy_rank, _ = linalg.lstsq(a, y, lapack_driver="gelsy")
    assert scipy_rank == rank == a.shape[1]
    np.testing.assert_allclose(beta, solution, rtol=2e-10, atol=2e-11)
    fitted = a @ beta
    residuals = y - fitted
    rss = residuals @ residuals
    centered = y - y.mean() if intercept else y
    explained = fitted - y.mean() if intercept else fitted
    total = centered @ centered
    model = explained @ explained
    df = len(x) - rank
    r2 = 1 - rss / total
    sigma = np.sqrt(rss / df)
    # Obtain the covariance independently of the QR triangular solves used in .NET.
    inverse = linalg.pinv(a)
    covariance = (inverse @ inverse.T) * sigma**2
    se = np.sqrt(np.diag(covariance))
    t = beta / se
    margin = stats.t.isf(0.025, df) * se
    f = (model / x.shape[1]) / (rss / df)
    return dict(name=name, x=x, y=y, intercept=intercept, coefficients=beta, scipy=solution,
                fitted=fitted, residuals=residuals, residualNorm=np.linalg.norm(residuals),
                residualSS=rss, modelSS=model, totalSS=total, sigma=sigma, df=int(df), r2=r2,
                adjusted=1 - (1 - r2) * (len(x) - int(intercept)) / df,
                covariance=covariance, standardErrors=se, t=t, p=2 * stats.t.sf(abs(t), df),
                lower=beta - margin, upper=beta + margin, f=f, modelP=stats.f.sf(f, x.shape[1], df))


def python_cases():
    rng = np.random.Generator(np.random.PCG64DXSM(1793))
    for n, p in [(4, 1), (6, 4), (13, 3), (32, 5), (65, 8), (127, 2)]:
        x = rng.standard_normal((n, p))
        y = x @ rng.standard_normal(p) + 0.25 + rng.standard_normal(n) * 0.7
        for intercept in (False, True):
            yield python_case(f"random-{n}-{p}-{int(intercept)}", x, y, intercept)
    x = rng.standard_normal((37, 3))
    y = x @ [0.75, -0.003, 4.2] + rng.standard_normal(37)
    for name, design in [("scaled", x * [0.01, 100, 1]),
                         ("offset", x + [9, -3, 12]),
                         ("correlated", np.column_stack((x[:, :2], x[:, 0] + 0.002 * x[:, 2])))]:
        yield python_case(name, design, y, True)


def write(filename, cases, **metadata):
    def encode(value):
        return json.dumps(value, allow_nan=False, default=lambda a: a.ravel().tolist())

    # Keep each vector on one line to make per-field changes visible.
    lines = ["{"]
    for key, value in metadata.items():
        lines.append(f'  "{key}": {encode(value)},')
    blocks = [",\n".join(f'      "{key}": {encode(value)}' for key, value in case.items())
              for case in cases]
    lines.append('  "cases": [\n    {\n' + "\n    },\n    {\n".join(blocks) + "\n    }\n  ]\n}")
    Path(__file__).with_name(filename).write_text("\n".join(lines) + "\n", encoding="utf-8", newline="\n")


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--nist-directory", type=Path, help="Use local copies of the original .dat files")
    args = parser.parse_args()
    write("nist_least_squares.json", (nist_case(n, args.nist_directory) for n in DATASETS))
    write("least_squares.json", python_cases(), numpy=version("numpy"), scipy=version("scipy"))
