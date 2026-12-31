"""Fits the models of models.py with nutpie, or times one of its gradients.

uv run fit.py gradient <data folder> <output.jsonl>
uv run fit.py fit <data folder> <fit folder> <model> <size> <form> <diag or low_rank> <warmup> <draws> <seed> ...
"""

import ctypes
import json
import pathlib
import sys
import time

import numpy as np
import nutpie
import pymc as pm
from models import build

CHAINS = 4


def load(folder, name, size, form="standard"):
    """Return the data and the PyMC model for one dataset."""
    data = json.loads((pathlib.Path(folder) / f"{name}-{size}.json").read_text())
    return data, build(name, data, form)


def layout(model):
    """Return the name of each parameter, the name of its sampler coordinate and its length, in the order of nutpie."""
    start = pm.blocking.DictToArrayBijection.map(model.initial_point())
    names = {model.rvs_to_values[rv].name: rv.name for rv in model.free_RVs}
    # PyMC samples the correlation as the logit of (1 + r) / 2, which is the coordinate that Study.cs calls r.logits.
    return [("r.logits" if names[info[0]] == "r" else names[info[0]], info[0], int(np.prod(info[1])) if info[1] else 1)
            for info in start.point_map_info]


def gradient(folder, output):
    """Time one gradient on one thread, as nutpie calls it, at the position that Study.cs uses."""
    for name in ("growth", "linear", "items"):
        for size in (1000, 5000, 15000):
            data, model = load(folder, name, size)
            compiled = nutpie.compile_pymc_model(model, backend="numba")
            typical = [np.atleast_1d(data["Typical"][entry[0]]) for entry in layout(model)]
            position = np.concatenate(typical).astype(float)
            double = ctypes.POINTER(ctypes.c_double)
            call = ctypes.CFUNCTYPE(ctypes.c_int64, ctypes.c_uint64, double, double, double, ctypes.c_void_p)(
                compiled.compiled_logp_func.address)
            result = np.zeros(position.size)
            value = np.zeros(1)
            arguments = (position.size, position.ctypes.data_as(double), result.ctypes.data_as(double),
                         value.ctypes.data_as(double), compiled.user_data.ctypes.data)

            def batch(calls, arguments=arguments, call=call):
                start = time.perf_counter()
                for _ in range(calls):
                    if call(*arguments) != 0:
                        raise ArithmeticError("The gradient is not finite.")
                return (time.perf_counter() - start) / calls

            batch(20)
            calls = max(1, int(0.05 / batch(20)))
            times = sorted(1e6 * batch(calls) for _ in range(15))
            row = {
                "Kind": "nutpie gradient", "Model": name, "Coordinates": position.size, "Evaluate": times[7],
                "EvaluateRange": [times[0], times[-1]], "Value": float(value[0]),
                "GradientNorm": float(np.linalg.norm(result)),
            }
            with open(output, "a") as file:
                file.write(json.dumps(row) + "\n")
            print(f"{name} {position.size}: {times[7]:.1f} µs per gradient", flush=True)


def fit(folder, output, name, size, form, mass, warmup, draws, seeds):
    """Sample and write the draws of every coordinate, with the settings and the checks that Study.cs needs."""
    _, model = load(folder, name, size, form)
    compiled = nutpie.compile_pymc_model(model, backend="numba")
    entries = layout(model)
    target = pathlib.Path(output)
    target.mkdir(parents=True, exist_ok=True)
    for seed in seeds:
        start = time.perf_counter()
        result = nutpie.sample(
            compiled, draws=draws, tune=warmup, chains=CHAINS, cores=CHAINS, target_accept=0.9, seed=seed,
            adaptation=mass, progress_bar=False, save_warmup=True, store_unconstrained=True)
        seconds = time.perf_counter() - start
        stats = result.sample_stats
        stem = f"{name}-{size}-{form.replace(' ', '-')}-{mass}-{warmup}-{draws}-{seed}"
        np.ascontiguousarray(stats["unconstrained_draw"].values, dtype="<f8").tofile(target / f"{stem}.f8")
        chains = [{
            "step": float(stats["step_size"].values[c, -1]),
            "acceptance": float(stats["mean_tree_accept"].values[c].mean()),
            "steps": float(stats["n_steps"].values[c].mean()), "divergences": int(stats["diverging"].values[c].sum()),
            "depthHits": int(stats["maxdepth_reached"].values[c].sum()), "energy": stats["energy"].values[c].tolist(),
        } for c in range(CHAINS)]
        (target / f"{stem}.json").write_text(json.dumps({
            "engine": f"nutpie {nutpie.__version__}", "model": name, "size": size, "form": form,
            "mass": mass, "seed": seed, "warmup": warmup, "draws": draws,
            "seconds": seconds, "warmupSteps": int(result.warmup_sample_stats["n_steps"].values.sum()),
            "coordinates": [[entry[0], entry[2]] for entry in entries], "chains": chains,
        }))
        print(f"{stem}: {seconds:.1f} s", flush=True)


if __name__ == "__main__":
    match sys.argv[1:]:
        case ["gradient", folder, output]:
            gradient(folder, output)
        case ["fit", folder, output, name, size, form, mass, warmup, draws, *seeds]:
            fit(folder, output, name, int(size), form, mass, int(warmup), int(draws), [int(seed) for seed in seeds])
        case _:
            sys.exit(__doc__)
