"""Damage one recorded value at a time, and check that exchange.py would notice. Run it after `exchange.py compare`."""

import copy
import json
import sys
from itertools import product
from pathlib import Path

import exchange


def leaves(content, path=()):
    """Yield the path of every single value. Of a long list, take two at each end and the middle one."""
    if isinstance(content, dict):
        for key, value in content.items():
            yield from leaves(value, (*path, key))
    elif isinstance(content, list) and content:
        size = len(content)
        for i in sorted({0, 1, size // 2, size - 2, size - 1} & set(range(size))) if size > 50 else range(size):
            yield from leaves(content[i], (*path, i))
    else:
        yield path


def other(value):
    """Return a different value of the same kind where there is one."""
    match value:
        case bool():
            return not value
        case int():
            return value + 1
        case None:
            return "0"
        case []:
            return ["extra"]
        case _:
            return value + "0"


def kind(path):
    return ".".join("*" if isinstance(part, int) else part for part in path)


def main(root):
    written = [line.split(",") for line in (exchange.HERE / "steps.csv").read_text(encoding="utf-8").splitlines()]
    expected = sorted(line[-1] for line in written[1:])
    files = [*root.glob("*.*.*.*/[0-9]*.json"), *root.glob("declared/*.json")]
    files += [root / name / "results.json" for name in exchange.CHECKS]
    chains = product(exchange.CASES, ["net", "python"], ["duckdb", "arrow"], exchange.TOOLS)
    if len(files) != len(expected) or len(list(chains)) != len(list(root.glob("*.*.*.*"))):
        sys.exit("Run exchange.py compare first.")
    tried, missed = {}, []
    for path in files:
        content = exchange.load(path)
        if exchange.digest(content) not in expected:
            sys.exit(f"{path} already differs from steps.csv.")
        for leaf in leaves(content):
            damaged = copy.deepcopy(content)
            target = damaged
            for part in leaf[:-1]:
                target = target[part]
            target[leaf[-1]] = other(target[leaf[-1]])
            tried[kind(leaf)] = tried.get(kind(leaf), 0) + 1
            if exchange.digest(damaged) in expected:
                missed.append((path, leaf))
    print(json.dumps(tried, indent=1))
    print(f"{sum(tried.values())} values changed, {len(missed)} not noticed")
    return 1 if missed else 0


if __name__ == "__main__":
    if len(sys.argv) != 2:
        sys.exit("Usage: damage.py DIRECTORY")
    sys.exit(main(Path(sys.argv[1])))
