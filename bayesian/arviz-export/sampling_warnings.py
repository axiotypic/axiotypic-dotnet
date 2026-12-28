"""Compare the exact matrices scored by SamplingWarnings.cs with ArviZ Stats."""

import csv
import gzip
import hashlib
import json
import struct
import sys
from collections import defaultdict
from pathlib import Path

import arviz_stats as az
import numpy as np

HEADER = struct.Struct("<ii")
AXES = {"chain_axis": 1, "draw_axis": 2}
MEASURES = ("RHat", "Bulk", "Tail")


def matrices(stream, fit):
    """Verify dimensions and chain-major order against the archived estimates."""
    trial = fit["Trial"]
    c, n = trial["Chains"], trial["Draws"]
    data = np.empty((trial["Width"], c, n))
    expected = np.empty((trial["Width"], 3))
    for i, quantity in enumerate(fit["Values"]):
        if HEADER.unpack(stream.read(HEADER.size)) != (c, n):
            raise ValueError("unexpected matrix dimensions")
        data[i] = np.frombuffer(stream.read(c * n * 8), dtype="<f8").reshape(c, n)
        if not np.isclose(data[i].mean(), quantity["Mean"]["Value"], rtol=1e-11, atol=1e-12):
            raise ValueError("matrix out of order")
        expected[i] = [float(quantity[key]) for key in MEASURES]
    return expected, data


def compare(path):
    with path.with_suffix(".bin").open("rb") as stream:
        if hashlib.file_digest(stream, "sha256").hexdigest().upper() != path.with_suffix(".sha256").read_text().strip():
            raise ValueError("draw file digest differs from .NET")
    totals = defaultdict(lambda: np.zeros((3, 7)))
    previous = None
    with gzip.open(path.with_suffix(".jsonl.gz"), "rt", encoding="utf-8") as rows, path.with_suffix(".bin").open(
        "rb"
    ) as stream:
        for row in rows:
            fit = json.loads(row)
            if not fit["Complete"]:
                continue
            trial = fit["Trial"]
            expected, data = matrices(stream, fit)
            if trial["Group"] in ("scalar", "benefit"):
                if previous is not None and previous[0] == trial["Seed"]:
                    prefix = previous[1]
                    if not np.array_equal(prefix, data[:, :, : prefix.shape[2]]):
                        raise ValueError("retained prefix changed")
                previous = trial["Seed"], data
            reference = np.column_stack(
                [
                    az.rhat(data, method="rank", **AXES),
                    az.ess(data, method="bulk", **AXES),
                    az.ess(data, method="tail", prob=(0.05, 0.95), **AXES),
                ]
            )
            finite = np.isfinite(expected) & np.isfinite(reference)
            relative = np.zeros_like(expected)
            np.subtract(reference, expected, out=relative, where=finite)
            np.divide(relative, expected, out=relative, where=finite & (expected != 0))
            relative = np.abs(relative)
            limits = np.array([1.01, 100 * trial["Chains"], 100 * trial["Chains"]])
            sign = np.array([1, -1, -1])
            passed = np.isfinite(expected) & (expected * sign <= limits * sign)
            other = np.isfinite(reference) & (reference * sign <= limits * sign)
            held = fit["Unavailable"] or (fit["Nuts"] is not None and fit["Nuts"]["Problem"])
            if (held or not passed.all()) != fit["Warning"]:
                raise ValueError("classification differs before substituting ArviZ")
            result = totals[trial["Group"], trial["Name"]]
            result[:, 0] += len(data)
            result[:, 1] += (~np.isfinite(expected)).sum(axis=0)
            result[:, 2] += (~np.isfinite(reference)).sum(axis=0)
            result[:, 3] += (relative > [1e-10, 1e-9, 1e-9]).sum(axis=0)
            result[:, 4] += (passed != other).sum(axis=0)
            result[:, 5] = np.maximum(result[:, 5], relative.max(axis=0))
            result[:, 6] += not held and passed.all() != other.all()
        if stream.read(1):
            raise ValueError("extra draws after the last fit")
    return totals


def main():
    writer = csv.writer(sys.stdout, lineterminator="\n")
    writer.writerow(["group", "name", "measure", "n", "nonfiniteNet", "nonfiniteAz", "different", "flips", "maxRel",
                     "fitFlipsAllMeasures"])
    for name in sys.argv[1:]:
        for key, values in compare(Path(name)).items():
            for measure, row in zip(MEASURES, values, strict=True):
                writer.writerow([*key, measure, *map(int, row[:5]), f"{row[5]:.8g}", int(row[6])])


if __name__ == "__main__":
    main()
