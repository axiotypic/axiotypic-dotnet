"""Times the Python side of a suite for Compare.cs, which starts this script and sends it commands.

serve.py about <suite>                        Describe the Python environment.
serve.py serve <suite> <case> <size> <file>   Read one JSON command per line until end of input.

The suite is a directory whose cases.py has a dictionary CASES. For each name of a case, it holds a function that takes
the size and the input arrays. The function does the work that is not timed and returns two functions: the call to time,
and one that turns its result into the array to compare with Axiotypic. PACKAGES names the packages to report.

The threads in the results are the most that the libraries for matrix routines may use, or null when none of them tells.
Accelerate, which macOS supplies, does not.
"""

import json
import platform
import sys
import time
from importlib.metadata import version

import numpy as np
import scipy
from threadpoolctl import threadpool_info


def reply(value):
    print(json.dumps(value), flush=True)


def about(packages):
    # SciPy brings the library for matrix routines. macOS can supply its own.
    blas = scipy.show_config(mode="dicts")["Build Dependencies"]["blas"]
    reply({
        "python": platform.python_version(),
        "packages": ", ".join(f"{name} {version(name)}" for name in packages),
        "blas": f"{blas['name']} {blas['version']}",
    })


def seconds_per_call(call, seconds):
    """Return the median seconds for one call over 11 batches that share the time, or fewer when a call is slow."""
    calls = 1
    while (elapsed := batch(call, calls)) < seconds / 22:
        calls *= 2
    batches = min(max(int(seconds / elapsed), 1), 11)
    return sorted(batch(call, calls) / calls for _ in range(batches))[batches // 2]


def batch(call, calls):
    start = time.perf_counter()
    for _ in range(calls):
        call()
    return time.perf_counter() - start


def main():
    mode, suite, *rest = sys.argv[1:]
    sys.path.insert(0, suite)
    from cases import CASES, PACKAGES

    if mode == "about":
        about(PACKAGES)
        return
    name, size, path = rest
    with open(path) as file:
        inputs = {key: np.array(values) for key, values in json.load(file).items()}
    call, answer = CASES[name](int(size), **inputs)
    for line in sys.stdin:
        command = json.loads(line)
        if command["command"] == "answer":
            values = np.asarray(answer(call()), dtype=float).ravel()
            if not np.isfinite(values).all():
                raise ArithmeticError(f"An answer of {name} is not finite.")
            reply(values.tolist())
        elif command["command"] == "threads":
            reply(max((pool["num_threads"] for pool in threadpool_info()), default=None))
        else:
            reply(seconds_per_call(call, command["seconds"]))


if __name__ == "__main__":
    main()
