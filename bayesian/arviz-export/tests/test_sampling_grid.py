"""Check the optional stationary grid on the exact chain-major arrays scored by .NET."""

import hashlib
import json
import math
from collections import Counter
from pathlib import Path

import arviz as az
import numpy as np
import pytest
from test_diagnostics import R_HAT, SIZE, dotnet_rank_r_hat, dotnet_size, dotnet_tail_size, normal_scores

LENGTHS = (250, 500, 1000, 2000, 4000)
CORRELATIONS = (0, 0.5, 0.6, 0.7, 0.8, 9 / 11)
REPLICATES = 32


def read_grid(directory):
    """Check completeness, row order and the bytes of every prefix before comparing diagnostics."""
    seed = 47010001
    with (directory / "fits.jsonl").open(encoding="utf-8") as records, (directory / "paths.bin").open("rb") as paths:
        for count in (2, 4, 8, 16):
            for rho in CORRELATIONS:
                for _ in range(REPLICATES):
                    offset = paths.tell()
                    full = np.fromfile(paths, dtype="<f8", count=count * LENGTHS[-1]).reshape(count, LENGTHS[-1])
                    for draws in LENGTHS:
                        row = json.loads(records.readline())
                        fit = row["Fit"]
                        process = fit["Process"]
                        assert row["ByteOffset"] == offset
                        assert (fit["Seed"], process["Chains"], process["Draws"], process["Correlation"]) == (
                            seed,
                            count,
                            draws,
                            rho,
                        )
                        prefix = np.ascontiguousarray(full[:, :draws])
                        assert hashlib.sha256(prefix).hexdigest() == row["DrawsSha256"], (seed, draws)
                        # Closed form of the covariance sum, independent of the .NET lag loop.
                        variance = draws * (1 + rho) / (1 - rho) - 2 * rho * (1 - rho**draws) / (1 - rho) ** 2
                        assert math.isclose(process["FiniteMeanEss"], count * draws**2 / variance, rel_tol=1e-12)
                        yield fit, prefix
                    seed += 1
        assert not paths.read(1)
        assert not records.read()


def warnings(values, count):
    rank = not values["RankRHat"] <= 1.01
    bulk = not values["BulkEss"] >= 100 * count
    tail = not values["TailEss"] >= 100 * count
    return {
        "RHat": rank,
        "BulkEss": bulk,
        "TailEss": tail,
        "Any": rank or bulk or tail,
        "RHatAlone": rank and not bulk and not tail,
    }


def compare(fit, chains):
    """Keep raw ArviZ results and independently account for convention differences outside tolerance."""
    estimates = fit["Accuracy"]
    assert math.isclose(chains.mean(), estimates["Mean"]["Value"], abs_tol=1e-12, rel_tol=0)
    assert math.isclose(np.quantile(chains, 0.95), estimates["Quantile95"]["Value"], abs_tol=1e-12, rel_tol=0)
    assert np.mean(chains > estimates["Quantile975"]) == estimates["UpperTail"]["Value"]
    raw = {
        "RankRHat": float(az.rhat(chains, method="rank")),
        "MeanEss": float(az.ess(chains, method="mean")),
        "BulkEss": float(az.ess(chains, method="bulk")),
        "TailEss": float(az.ess(chains, method="tail", prob=(0.05, 0.95))),
    }
    expected = {name: float(value) for name, value in fit["Diagnostics"].items()}
    adjusted = {}
    for name, value in raw.items():
        tolerance = R_HAT if name == "RankRHat" else SIZE
        if math.isclose(value, expected[name], rel_tol=tolerance):
            continue

        # Use the independent reference implementations from the saved-draw tests. Never loosen a tolerance.
        if name == "RankRHat":
            aligned = dotnet_rank_r_hat(chains)
        elif name == "MeanEss":
            aligned = dotnet_size(chains, stop_early=False)
        elif name == "BulkEss":
            aligned = dotnet_size(normal_scores(chains), stop_early=True)
        else:
            aligned = dotnet_tail_size(chains)
        adjusted[name] = float(aligned)

    count, draws = chains.shape
    dotnet = warnings(expected, count)
    assert dotnet == fit["QuantityWarnings"]
    arviz = warnings(raw, count)
    changed = [name for name in dotnet if dotnet[name] != arviz[name]]
    unexplained = [
        name
        for name, value in adjusted.items()
        if not math.isclose(value, expected[name], rel_tol=R_HAT if name == "RankRHat" else SIZE)
    ]
    return {
        "Seed": fit["Seed"],
        "Draws": draws,
        "ArviZ": raw,
        "Aligned": adjusted,
        "ChangedWarnings": changed,
        "Unexplained": unexplained,
    }


def test_folding_keeps_the_central_pair_tied():
    # The adjacent binary64 values have a midpoint that rounds to one endpoint.
    chains = np.array(
        [
            [2.8, 3.0, 3.1, 3.4, 1.5, 2.5, np.nextafter(3.0, 4.0), 4.1],
            [-1.0, -7.0, 8.1, 14.0, -2.0, -4.5, 10.7, 23.0],
        ]
    )
    exact = dotnet_rank_r_hat(chains)
    assert math.isfinite(exact)
    assert not math.isclose(az.rhat(chains, method="rank"), exact, rel_tol=R_HAT)


def test_warning_equality_and_overlap():
    values = {"RankRHat": 1.01, "BulkEss": 400, "TailEss": 400}
    assert not warnings(values, 4)["Any"]
    values["RankRHat"] = math.nextafter(1.01, math.inf)
    assert warnings(values, 4)["RHatAlone"]
    values["TailEss"] = math.nan
    assert warnings(values, 4)["Any"] and not warnings(values, 4)["RHatAlone"]


def test_stationary_grid(request, tmp_path):
    directory = request.config.getoption("--sampling-grid")
    if directory is None:
        pytest.skip("Supply --sampling-grid with the output of SamplingWarnings.cs --grid")

    differences = Counter()
    changes = Counter()
    failures = []
    checked = 0
    output = tmp_path / "arviz.jsonl"
    with output.open("w", encoding="utf-8") as results:
        for fit, chains in read_grid(Path(directory)):
            checked += 1
            if fit["Failure"] is not None:
                row = {"Seed": fit["Seed"], "Draws": chains.shape[1], "Failure": fit["Failure"]}
                failures.append(row)
            else:
                row = compare(fit, chains)
                differences.update(row["Aligned"].keys())
                changes.update(row["ChangedWarnings"])
                if row["Unexplained"]:
                    failures.append(row)
            print(json.dumps(row, allow_nan=False), file=results)
    assert checked == 4 * len(CORRELATIONS) * REPLICATES * len(LENGTHS)
    print(f"ArviZ {az.__version__}, {checked} fits")
    print(f"Outside raw tolerances {dict(differences)}, changed warnings {dict(changes)}")
    print(f"Comparison records {output}")
    assert not failures, failures[:3]
