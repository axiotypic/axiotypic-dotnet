"""Writes the energy-based fractions of missing information (E-BFMI) that SamplerEnergyTests compares with.

Run `uv run --locked energy_fraction.py` in this directory. ArviZ computes each value from the energies in the file.
"""

import json
from importlib.metadata import version
from pathlib import Path
from random import Random

from arviz_stats.base import array_stats

# The number of draws, how much of its distance from the center each energy keeps from the one before, and the center.
SERIES = {
    "independent": (200, 0.0, 12.0),
    "close to the rule of thumb": (200, 0.85, 12.0),
    "slow": (200, 0.98, -40.0),
    "alternating": (200, -0.9, 12.0),
    # A log density near -1e6 leaves fewer digits for the changes.
    "far from zero": (200, 0.9, 1e6),
}

SHORT = {
    "two draws": [3.5, -1.25],
    "three draws": [0.0, 1.0, 3.0],
}


def series(draws, kept, center):
    """Makes energies from additions and multiplications alone, so that every platform gives the same ones."""
    random = Random(273)
    distance = 0.0
    energies = []
    for _ in range(draws):
        distance = kept * distance + 4 * random.random() - 2
        energies.append(round(center + distance, 6))
    return energies


def main():
    cases = SHORT | {name: series(*settings) for name, settings in SERIES.items()}
    lines = [
        json.dumps({"name": name, "ebfmi": float(array_stats.bfmi(energies, chain_axis=None)), "energies": energies})
        for name, energies in cases.items()
    ]
    versions = json.dumps({package: version(package) for package in ("arviz-stats", "numpy", "scipy")})
    text = f'{{\n  "versions": {versions},\n  "cases": [\n    ' + ",\n    ".join(lines) + "\n  ]\n}\n"
    Path(__file__).with_name("energy_fraction.json").write_text(text, encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()
