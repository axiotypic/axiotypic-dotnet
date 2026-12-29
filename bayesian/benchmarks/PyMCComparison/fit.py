"""Fits one model with PyMC for Compare.cs, which starts this script and sends it commands.

fit.py once <model> <engine> <data> <seed> <tune> <draws> <target>   Fit in a fresh process and exit.
fit.py about                                                         Describe the Python environment.
fit.py serve <model> <engine> <data>                                 Read one JSON command per line until end of input.

The engine is "pymc" for PyMC's own NUTS or "nutpie" for the sampler that PyMC picks when nutpie is installed.
"""

import ctypes
import json
import logging
import platform
import sys
import time
import warnings
from importlib.metadata import version

import numpy as np
import pymc as pm
import scipy
from models import build
from threadpoolctl import threadpool_limits

CHAINS = 4


def reply(value):
    print(json.dumps(value), flush=True)


def about():
    # PyTensor takes matrix routines from SciPy. macOS can supply its own.
    blas = scipy.show_config(mode="dicts")["Build Dependencies"]["blas"]
    packages = ("pymc", "nutpie", "pytensor", "numba", "numpy", "scipy")
    reply({
        "python": platform.python_version(),
        "packages": ", ".join(f"{name} {version(name)}" for name in packages),
        "blas": f"{blas['name']} {blas['version']}",
    })


def once(model, engine, seed, tune, draws, target):
    result = pm.sample(
        draws=draws,
        tune=tune,
        chains=CHAINS,
        cores=CHAINS,
        random_seed=seed,
        target_accept=target,
        nuts_sampler=engine,
        # Four chains share four processors. By default PyMC gives each of its own chains one thread for matrix
        # routines, but gives each chain of nutpie four.
        blas_cores=1 if engine == "nutpie" else "auto",
        progressbar=False,
        compute_convergence_checks=False,
        model=model,
    )
    reply({"mean": float(np.mean(result["posterior"][model.free_RVs[0].name].values))})


class Server:
    def __init__(self, model, engine):
        self.model = model
        self.engine = engine
        start = time.perf_counter()
        if engine == "nutpie":
            import nutpie

            # pm.sample compiles with the same call and the same defaults.
            self.compiled = nutpie.compile_pymc_model(model, backend="numba")
        self.compile_seconds = time.perf_counter() - start

    def fit(self, command):
        """Sample, write the draws of the named parameters and describe the run.

        "sampling" ends when the draws are in memory. "conversion" is the time to turn them into
        the result of pm.sample.
        """
        options = {"chains": CHAINS, "cores": CHAINS, "draws": command["draws"], "tune": command["tune"]}
        if self.engine == "nutpie":
            import nutpie

            start = time.perf_counter()
            with threadpool_limits(1):
                sampler = nutpie.sample(
                    self.compiled,
                    seed=command["seed"],
                    target_accept=command["target"],
                    save_warmup=True,
                    progress_bar=False,
                    blocking=False,
                    return_raw_trace=True,
                    **options,
                )
                trace = sampler.wait()
            sampling = time.perf_counter() - start
            # The conversion that nutpie.sample does before it returns, unless it is asked for the raw trace.
            start = time.perf_counter()
            sampler._return_raw_trace = False
            result = sampler._extract(trace)
            conversion = time.perf_counter() - start
            depth = "maxdepth_reached"
        else:
            trace = pm.sample(
                random_seed=command["seed"],
                target_accept=command["target"],
                nuts_sampler="pymc",
                discard_tuned_samples=False,
                return_inferencedata=False,
                progressbar=False,
                compute_convergence_checks=False,
                model=self.model,
                **options,
            )
            # PyMC compiles again in each call. Its own clock starts after that and stops before any conversion.
            sampling = float(trace.report.t_sampling)
            start = time.perf_counter()
            result = pm.to_inference_data(trace, save_warmup=True, log_likelihood=False, model=self.model)
            conversion = time.perf_counter() - start
            depth = "reached_max_treedepth"

        stats = result["sample_stats"]
        warm = result["warmup_sample_stats"]
        posterior = result["posterior"]
        columns = [posterior[name].values.reshape(CHAINS, command["draws"], -1) for name in command["names"]]
        np.concatenate(columns, axis=2).astype("<f8").tofile(command["out"])
        return {
            "sampling": sampling,
            "conversion": conversion,
            "steps": int(stats["n_steps"].values.sum()),
            "warmupSteps": int(warm["n_steps"].values.sum()),
            "divergences": int(stats["diverging"].values.sum()),
            "depthHits": int(stats[depth].values.sum()),
            "coordinates": [int(c.shape[2]) for c in columns],
        }

    def density(self, command):
        """Return the log density and gradient at unconstrained points given by parameter name."""
        value_and_gradient = self.model.logp_dlogp_function(ravel_inputs=True)
        value_and_gradient.set_extra_values({})
        order = [self.model.rvs_to_values[rv].name for rv in self.model.free_RVs]
        start = pm.blocking.DictToArrayBijection.map(self.model.initial_point())
        layout = {info[0]: rv.name for info in start.point_map_info for rv in self.model.free_RVs
                  if self.model.rvs_to_values[rv].name == info[0]}
        assert set(layout) == set(order)
        results = []
        for point in command["points"]:
            flat = np.concatenate([np.atleast_1d(point[layout[info[0]]]) for info in start.point_map_info])
            value, gradient = value_and_gradient(pm.blocking.RaveledVars(flat, start.point_map_info))
            parts = {}
            offset = 0
            for info in start.point_map_info:
                size = int(np.prod(info[1])) if info[1] else 1
                parts[layout[info[0]]] = np.asarray(gradient)[offset : offset + size].tolist()
                offset += size
            results.append({"value": float(value), "gradient": parts})
        return results

    def gradient(self, command):
        """Time one gradient on one thread, as nutpie calls it or as PyMC's own sampler calls it."""
        points = [np.concatenate([np.atleast_1d(p[rv.name]) for rv in self.model.free_RVs]) for p in command["points"]]
        with threadpool_limits(1):
            if self.engine == "nutpie":
                double = ctypes.POINTER(ctypes.c_double)
                call = ctypes.CFUNCTYPE(ctypes.c_int64, ctypes.c_uint64, double, double, double, ctypes.c_void_p)(
                    self.compiled.compiled_logp_func.address
                )
                out = np.zeros(self.compiled.n_dim)
                value = np.zeros(1)
                data = self.compiled.user_data.ctypes.data
                arguments = [
                    (self.compiled.n_dim, p.ctypes.data_as(double), out.ctypes.data_as(double),
                     value.ctypes.data_as(double), data)
                    for p in points
                ]

                def evaluate(i):
                    if call(*arguments[i]) != 0:
                        raise ArithmeticError("The gradient is not finite.")
            else:
                function = self.model.logp_dlogp_function(ravel_inputs=True)
                function.set_extra_values({})
                layout = pm.blocking.DictToArrayBijection.map(self.model.initial_point()).point_map_info
                raveled = [pm.blocking.RaveledVars(p, layout) for p in points]

                def evaluate(i):
                    function(raveled[i])

            return measure(evaluate, len(points), command["seconds"])


def measure(evaluate, points, seconds):
    """Return the median seconds per call over 11 batches that share the time."""
    calls = points
    while True:
        elapsed = batch(evaluate, points, calls)
        if elapsed >= seconds / 22:
            break
        calls *= 2
    return float(np.median([batch(evaluate, points, calls) / calls for _ in range(11)]))


def batch(evaluate, points, calls):
    start = time.perf_counter()
    for i in range(calls):
        evaluate(i % points)
    return time.perf_counter() - start


def main():
    if sys.argv[1:] == ["about"]:
        about()
        return
    mode, name, engine, path, *settings = sys.argv[1:]
    logging.getLogger("pymc").setLevel(logging.ERROR)
    # PyMC warns that a raw trace is deprecated and that it holds the warmup. Both are meant here.
    warnings.filterwarnings("ignore", category=UserWarning)
    warnings.filterwarnings("ignore", category=FutureWarning)
    with open(path) as file:
        data = json.load(file)[name]
    model = build(name, data)
    if mode == "once":
        seed, tune, draws, target = settings
        once(model, engine, int(seed), int(tune), int(draws), float(target))
        return
    server = Server(model, engine)
    reply({"compile": server.compile_seconds})
    for line in sys.stdin:
        command = json.loads(line)
        reply(getattr(server, command["command"])(command))


if __name__ == "__main__":
    main()
