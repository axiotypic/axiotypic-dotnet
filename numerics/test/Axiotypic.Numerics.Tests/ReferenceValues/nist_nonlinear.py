"""Regenerate the NIST StRD nonlinear least-squares fixtures from the original .dat files."""

import argparse
import math
import re
from pathlib import Path

import numpy as np
from least_squares import read_nist, write

NIST = "https://www.itl.nist.gov/div898/strd/nls/data/LINKS/DATA/"
DATASETS = (
    "Misra1a", "Chwirut2", "Chwirut1", "Lanczos3", "Gauss1", "Gauss2", "DanWood", "Misra1b",
    "Kirby2", "Hahn1", "Nelson", "MGH17", "Lanczos1", "Lanczos2", "Gauss3", "Misra1c",
    "Misra1d", "Roszman1", "ENSO", "MGH09", "Thurber", "BoxBOD", "Rat42", "MGH10",
    "Eckerle4", "Rat43", "Bennett5",
)


def nist_case(name, directory):
    source = NIST + name + ".dat"
    header, data = read_nist(source, directory)
    assert re.search(r"Dataset Name: +(\S+)", header)[1] == name
    params = re.findall(r"^ *b(\d+) *= +(\S+) +(\S+) +(\S+) +(\S+) *$", header, re.M)
    p = int(re.search(r"(\d+) Parameters", header)[1])
    assert [int(row[0]) for row in params] == list(range(1, p + 1)), name
    start1, start2, estimates, errors = np.array([row[1:] for row in params], dtype=float).T

    # Keep the original observations, including both predictors and untransformed y for Nelson.
    columns, *values = data.splitlines()
    assert columns.split() == (["y", "x1", "x2"] if name == "Nelson" else ["y", "x"]), name
    rows = np.loadtxt(values)
    n = int(re.search(r"Number of Observations: +(\d+)", header)[1])
    assert rows.shape == (n, len(columns.split())), name
    rss = float(re.search(r"Residual Sum of Squares: +(\S+)", header)[1])
    sigma = float(re.search(r"Residual Standard Deviation: +(\S+)", header)[1])
    # Rat43.dat prints 9 degrees of freedom. NIST's certified table confirms n - p = 11.
    # https://www.itl.nist.gov/div898/strd/nls/data/LINKS/v-ratkowsky3.shtml
    df = n - p
    assert math.isclose(sigma**2 * df, rss, rel_tol=2e-10), name
    return dict(name=name, source=source, x=rows[:, 1:], y=rows[:, 0],
                start1=start1, start2=start2, parameters=estimates, standardErrors=errors,
                residualSS=rss, sigma=sigma, df=df)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--nist-directory", type=Path, help="Use local copies of the original .dat files")
    args = parser.parse_args()
    write("nist_nonlinear.json", (nist_case(n, args.nist_directory) for n in DATASETS))
