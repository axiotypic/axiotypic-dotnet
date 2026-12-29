"""Write published_posteriors.json from posteriordb with uv run --locked published_posteriors.py."""

import io
import json
import math
import zipfile
from pathlib import Path
from urllib.request import Request, urlopen

# The version to read, and the day it was read. Change both together.
COMMIT = "91027f9cdd13b7e76283fec3f2898f59d4b83ec4"
RETRIEVED = "2026-12-23"

REPOSITORY = "https://github.com/stan-dev/posteriordb"
RAW = f"https://raw.githubusercontent.com/stan-dev/posteriordb/{COMMIT}/posterior_database/"

# The posteriors, with the data that each model uses. Before adding one, check the terms and the origin of its data.
# README.md records both.
POSTERIORS = {
    "eight_schools-eight_schools_noncentered": ("y", "sigma"),
    "sblrc-blr": ("y", "X"),
    "kidiq-kidscore_momiq": ("kid_score", "mom_iq"),
    "radon_mn-radon_pooled": ("log_radon", "floor_measure"),
    "wells_data-wells_dist100_model": ("switched", "dist"),
    "nes_logit_data-nes_logit_model": ("vote", "income"),
    "gp_pois_regr-gp_regr": ("x", "y"),
    "gp_pois_regr-gp_pois_regr": ("x", "k"),
    "low_dim_gauss_mix-low_dim_gauss_mix": ("y",),
}


def read(path):
    request = Request(RAW + path, headers={"User-Agent": "Axiotypic.Statistics.Bayesian reference generator"})
    with urlopen(request, timeout=60) as response:
        return response.read()


def read_json(path):
    return json.loads(read(path))


def read_zip(path):
    with zipfile.ZipFile(io.BytesIO(read(path))) as archive:
        (name,) = archive.namelist()
        return json.loads(archive.read(name))


def close(summary, values):
    """Check a published average against the reference draws, to a small part of its Monte Carlo error."""
    count = len(values)
    average = math.fsum(values) / count
    error = math.sqrt(math.fsum((v - average) ** 2 for v in values) / (count - 1) / count)
    return abs(summary - average) < 0.01 * error


def posterior_case(name, fields):
    # Python can run without its assert statements, so raise an error instead.
    def check(condition, problem):
        if not condition:
            raise ValueError(f"{name}: {problem}")

    info = read_json(f"posteriors/{name}.json")
    # The posterior can point to the reference of an equivalent one.
    reference = info["reference_posterior_name"]
    run = read_json(f"reference_posteriors/draws/info/{reference}.info.json")
    means = read_json(f"reference_posteriors/summary_statistics/mean_value/mean_value/{reference}.json")
    squares = read_json(
        f"reference_posteriors/summary_statistics/mean_squared_value/mean_squared_value/{reference}.json")
    names = means["names"]
    check(squares["names"] == names, "the means and mean squares list different parameters")
    for summary, field in ((means, "mean_value"), (means, "mcse_mean"),
                           (squares, "mean_squared_value"), (squares, "mcse_mean")):
        check(len(summary[field]) == len(names), f"{field} does not have one value for each parameter")
    check(sum(run["diagnostics"]["divergent_transitions"]) == 0, "the reference run has divergences")

    # posteriordb names a license in this file only if it differs from its own.
    data_info = read_json(f"data/info/{info['data_name']}.info.json")
    check(not {"licence", "license"} & data_info.keys(), "the data has its own license")
    data = read_zip(f"data/data/{info['data_name']}.json.zip")

    chains = read_zip(f"reference_posteriors/draws/draws/{reference}.json.zip")
    for i, parameter in enumerate(names):
        draws = [float(v) for chain in chains for v in chain[parameter]]
        check(len(draws) == run["diagnostics"]["ndraws"], f"{parameter} has {len(draws)} draws")
        check(close(means["mean_value"][i], draws), f"the mean of {parameter} differs from its draws")
        check(close(squares["mean_squared_value"][i], [v * v for v in draws]),
              f"the mean square of {parameter} differs from its draws")

    return {
        "name": name,
        "model": f"{REPOSITORY}/blob/{COMMIT}/posterior_database/models/stan/{info['model_name']}.stan",
        "data": {field: data[field] for field in fields},
        "referenceDraws": run["diagnostics"]["ndraws"],
        "parameters": names,
        "mean": means["mean_value"],
        "meanError": means["mcse_mean"],
        "meanSquare": squares["mean_squared_value"],
        # The file of squared values gives this error the same name as the file of means does.
        "meanSquareError": squares["mcse_mean"],
    }


def write(filename, cases, **metadata):
    # Keep each vector on one line to make changes visible for each field.
    lines = ["{"]
    for key, value in metadata.items():
        lines.append(f'  "{key}": {json.dumps(value)},')
    blocks = [",\n".join(f'      "{key}": {json.dumps(value, allow_nan=False)}' for key, value in case.items())
              for case in cases]
    lines.append('  "cases": [\n    {\n' + "\n    },\n    {\n".join(blocks) + "\n    }\n  ]\n}")
    Path(__file__).with_name(filename).write_text("\n".join(lines) + "\n", encoding="utf-8", newline="\n")


if __name__ == "__main__":
    write("published_posteriors.json", [posterior_case(*item) for item in POSTERIORS.items()],
          source=REPOSITORY, commit=COMMIT, retrieved=RETRIEVED, license="BSD-3-Clause")
