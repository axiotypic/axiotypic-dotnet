# Energy reference values

[`SamplerEnergyTests`](../../SamplerEnergyTests.cs) compares the energy-based fraction of missing information (E-BFMI)
with `energy_fraction.json`. `energy_fraction.py` writes that file with [ArviZ](https://python.arviz.org/). The file holds
the energies, the value that ArviZ computes from them and the package versions. The .NET build and tests only read the
JSON, so they do not need Python.

ArviZ has its own project here, so the scripts in the parent directory do not install it.

## Update the values

Install [uv](https://docs.astral.sh/uv/), then run the script from this directory:

```shell
uv run --locked energy_fraction.py
```

With nothing changed, the energies stay the same. NumPy picks its code to suit the processor, so the last one or two
digits of `ebfmi` can differ. To move to newer packages, edit `pyproject.toml` and run `uv lock` first. Commit `uv.lock`
and the JSON together, and check any value that moved.

## Tolerance

The relative tolerance is 1e-12. It was set from the inputs and not from our results. Each series has at most 200
energies. A plain sum of 200 squares has a relative error of at most 200 × 2⁻⁵³, which is 2.2e-14, and the value is the
quotient of two such sums. The rest allows for the rounding of each difference. Leaving out one draw, or dividing one sum
by 200 and the other by 199, changes a value by about 5e-3.
