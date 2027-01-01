"""Write stan_gradients.json from Stan with uv run --locked --group stan stan_gradients.py.

This needs make and a C++ compiler. The first run downloads BridgeStan and Stan into ~/.bridgestan.
With --check, compare the file with new results instead, and write nothing.
"""

import argparse
import json
import math
import random
import re
import subprocess
import sys
import tempfile
from concurrent.futures import ThreadPoolExecutor
from importlib.metadata import version
from pathlib import Path

import bridgestan
import numpy as np
from published_posteriors import COMMIT, POSTERIORS, REPOSITORY, read, read_json, read_zip, write

FILENAME = "stan_gradients.json"

# The points were fixed before the first comparison with our results.
SEED = 20261231
NEAR = 5
RANDOM = 5

# The references do not list these parameters. Both have independent standard normal priors.
STANDARD_NORMAL = {"theta_trans", "f_tilde"}

# Another compiler or processor can round differently. The .NET tests allow ten times as much.
CHECK_LIMIT = 1e-9


def near(name, summaries, rng):
    """Choose a value for a parameter that the model samples.

    It lies within one posterior standard deviation of the reference mean, or within 1 of zero without a reference.
    """
    parameter, *index = name.split(".")
    if parameter in STANDARD_NORMAL:
        return rng.uniform(-1, 1)
    mean, square = summaries[f"{parameter}[{index[0]}]" if index else parameter]
    return mean + math.sqrt(square - mean * mean) * rng.uniform(-1, 1)


def gradient_case(name, library, data, summaries, rng):
    model = bridgestan.StanModel(library, json.dumps(data))
    parameters = model.param_names()
    positions = [model.param_unconstrain(np.array([near(p, summaries, rng) for p in parameters])) for _ in range(NEAR)]
    positions += [np.array([rng.uniform(-2, 2) for _ in model.param_unc_names()]) for _ in range(RANDOM)]
    # Keep every constant, and include the change of variables for each parameter with a bound.
    results = [model.log_density_gradient(position, propto=False, jacobian=True) for position in positions]
    return {
        "name": name,
        "coordinates": model.param_unc_names(),
        "positions": [position.tolist() for position in positions],
        "logDensities": [value for value, _ in results],
        "gradients": [gradient.tolist() for _, gradient in results],
        "parameters": model.param_names(include_tp=True),
        "values": [model.param_constrain(position, include_tp=True).tolist() for position in positions],
    }, re.search(r"^Stan version: (\S+)$", model.model_info(), re.MULTILINE)[1]


def compile_models(directory):
    """Compile each Stan program once and return the library of each posterior."""
    programs = {}
    for name in POSTERIORS:
        model = read_json(f"posteriors/{name}.json")["model_name"]
        programs[name] = directory / f"{model}.stan"
        programs[name].write_bytes(read(f"models/stan/{model}.stan"))
    first, *others = programs.values()
    # The first run also builds the parts that the models share, so it must finish before the others start.
    libraries = {first: bridgestan.compile_model(first)}
    with ThreadPoolExecutor(3) as pool:
        libraries |= zip(others, pool.map(bridgestan.compile_model, others), strict=True)
    return {name: libraries[program] for name, program in programs.items()}


def run(*command):
    return subprocess.run(command, cwd=bridgestan.compile.get_bridgestan_path(), capture_output=True, text=True,
                          check=True).stdout


def build_tools():
    """Return the first line that the compiler prints about itself, and its options without the include paths."""
    make = bridgestan.compile.MAKE
    compiler, options = (run(make, "-s", f"print-{name}").partition("=")[2].split() for name in ("CXX", "CXXFLAGS"))
    kept = [option for i, option in enumerate(options) if option != "-I" and options[i - 1] != "-I"]
    return {"compiler": run(*compiler, "--version").splitlines()[0], "options": " ".join(kept)}


def gap(old, new):
    """Return the largest difference, relative to the largest number in the old list or to 1.

    The gap is infinite if any number is not finite. max() can drop a NaN, depending on its place.
    """
    if not all(map(math.isfinite, (*old, *new))):
        return math.inf
    return max(abs(a - b) for a, b in zip(old, new, strict=True)) / max(1, *map(abs, old))


def differences(saved, result):
    for key in ("commit", "versions", "seed", "near"):
        if saved[key] != result[key]:
            yield f"{key}: the file has {saved[key]}, and this run used {result[key]}"
    for old, new in zip(saved["cases"], result["cases"], strict=True):
        for key in ("name", "coordinates", "parameters"):
            if old[key] != new[key]:
                yield f"{new['name']}: {key} differ"
        for key in ("positions", "gradients", "values"):
            for point, pair in enumerate(zip(old[key], new[key], strict=True)):
                if not gap(*pair) <= CHECK_LIMIT:
                    yield f"{new['name']}: {key} differ by {gap(*pair):.1e} at point {point}"
        for point, (a, b) in enumerate(zip(old["logDensities"], new["logDensities"], strict=True)):
            if not gap([a], [b]) <= CHECK_LIMIT:
                yield f"{new['name']}: the log densities differ at point {point}"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--check", action="store_true", help="compare without writing")
    check = parser.parse_args().check

    published = json.loads(Path(__file__).with_name("published_posteriors.json").read_text(encoding="utf-8"))
    if published["commit"] != COMMIT:
        sys.exit("published_posteriors.json comes from another version of posteriordb. Write it first.")

    cases, stan = [], set()
    with tempfile.TemporaryDirectory() as directory:
        libraries = compile_models(Path(directory))
        for index, case in enumerate(published["cases"]):
            name = case["name"]
            summaries = {p: (case["mean"][i], case["meanSquare"][i]) for i, p in enumerate(case["parameters"])}
            data = read_zip(f"data/data/{read_json(f'posteriors/{name}.json')['data_name']}.json.zip")
            result, version_line = gradient_case(name, libraries[name], data, summaries, random.Random(SEED + index))
            cases.append(result)
            stan.add(version_line)

    (stan_version,) = stan
    versions = {"bridgestan": version("bridgestan"), "stan": stan_version}
    if check:
        saved = json.loads(Path(__file__).with_name(FILENAME).read_text(encoding="utf-8"))
        result = {"commit": COMMIT, "versions": versions, "seed": SEED, "near": NEAR, "cases": cases}
        if found := list(differences(saved, result)):
            sys.exit("\n".join([f"{FILENAME} differs in {len(found)} places.", *found]))
        print(f"{FILENAME} matches.")
    else:
        write(FILENAME, cases, source=REPOSITORY, commit=COMMIT, license="BSD-3-Clause", versions=versions,
              **build_tools(), seed=SEED, near=NEAR)


if __name__ == "__main__":
    main()
