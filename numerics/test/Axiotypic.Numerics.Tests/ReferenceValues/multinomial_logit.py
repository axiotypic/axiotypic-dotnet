"""Regenerate multinomial_logit.json with uv run --locked multinomial_logit.py.

Joint fits of several classes, from Newton steps with 100 digits and the last class as the reference. The information
comes from central differences of the log likelihood, so it shares no formula with the steps. The script stops if the
steps do not settle or if the two kinds of information disagree.
"""

import json
from importlib.metadata import version
from pathlib import Path

import mpmath
import numpy as np
from mpmath import mpf

mpmath.mp.dps = 100

M = 10_000_000
REPEATED = np.array([0.1, 0.7, -0.3, 1.2, -1.1, 0.4, 0.9, -0.6])
OVERLAP = [[4, 2], [3, 4], [2, 5], [1, 2]]
OUTLIER = [*OVERLAP, [0, 3]]
OTHERS = [-0.5, 1.3, 1.2, -0.9, 0.7, -0.9, 1.6]
CONTRADICTION = [[5, 0], [2, 3], [0, 5], [0, 5], [3, 2], [4, 1], [4, 1], [1, 4]]
LARGE_SCORES = np.array(
    [
        0.16605366913883657,
        0.8812812324060506,
        0.8595797269882539,
        0.19746584221602692,
        0.8408571015302357,
        0.493417120302756,
    ]
)
CENTERED = np.array([0.1, 0.2, 0.3, 0.6])


def dot(row, coefficients):
    return mpmath.fsum(x * b for x, b in zip(row, coefficients, strict=True))


def probabilities(logits):
    largest = max(logits)
    terms = [mpmath.exp(value - largest) for value in logits]
    return [term / mpmath.fsum(terms) for term in terms]


def log_likelihood(design, counts, beta):
    """Sum the log multinomial probabilities. There is one list of coefficients for each class."""
    total = mpf(0)
    for row, ys in zip(design, counts, strict=True):
        p = probabilities([dot(row, b) for b in beta])
        total += mpmath.loggamma(sum(ys) + 1)
        total += mpmath.fsum(y * mpmath.log(q) - mpmath.loggamma(y + 1) for y, q in zip(ys, p, strict=True))
    return total


def newton(design, counts):
    classes, width = len(counts[0]), len(design[0])
    size = (classes - 1) * width
    beta = [[mpf(0)] * width for _ in range(classes)]
    for _ in range(200):
        score, information = mpmath.zeros(size, 1), mpmath.zeros(size)
        for row, ys in zip(design, counts, strict=True):
            n = sum(ys)
            p = probabilities([dot(row, b) for b in beta])
            for k in range(classes - 1):
                for j in range(width):
                    score[k * width + j] += row[j] * (ys[k] - n * p[k])
                    for m in range(classes - 1):
                        weight = n * p[k] * ((k == m) - p[m])
                        for i in range(width):
                            information[k * width + j, m * width + i] += weight * row[j] * row[i]
        step = mpmath.lu_solve(information, score)
        if mpmath.norm(step, mpmath.inf) < mpf(10) ** -45:
            return beta, information
        before = log_likelihood(design, counts, beta)
        scale = mpf(1)
        while True:
            trial = [[beta[k][j] + scale * step[k * width + j] for j in range(width)] for k in range(classes - 1)]
            trial.append([mpf(0)] * width)
            if log_likelihood(design, counts, trial) >= before - mpf(10) ** -40:
                break
            scale /= 2
        beta = trial
    raise RuntimeError("The iterations did not converge.")


def second_difference(design, counts, beta, first, second):
    h = mpf(10) ** -14

    def shifted(a, b):
        moved = [list(row) for row in beta]
        moved[first[0]][first[1]] += a * h
        moved[second[0]][second[1]] += b * h
        return log_likelihood(design, counts, moved)

    return -(shifted(1, 1) - shifted(1, -1) - shifted(-1, 1) + shifted(-1, -1)) / (4 * h * h)


def numbers(values):
    return [float(value) for value in values]


def case(name, columns, counts, *, information=True):
    """Fit the rows that have trials. The empty rows stay in the file for the library to skip.

    The steps use each column divided by its largest entry. Otherwise a very wide column would need more digits.
    """
    counts = [[int(y) for y in ys] for ys in counts]
    sizes = [max(abs(mpf(float(value))) for value in column) for column in columns]
    pairs = list(zip(columns, sizes, strict=True))
    rows = [[mpf(float(column[i])) / size for column, size in pairs] for i in range(len(counts))]
    kept = [i for i, ys in enumerate(counts) if sum(ys) > 0]
    design, observed = [rows[i] for i in kept], [counts[i] for i in kept]
    beta, expected = newton(design, observed)
    classes, width = len(beta), len(columns)
    mean = [mpmath.fsum(b[j] for b in beta) / classes for j in range(width)]
    p = [probabilities([dot(row, b) for b in beta]) for row in design]
    deviance = pearson = mpf(0)
    for ys, ps in zip(observed, p, strict=True):
        for y, q in zip(ys, ps, strict=True):
            fitted = sum(ys) * q
            deviance += 2 * y * mpmath.log(y / fitted) if y else 0
            pearson += (y - fitted) ** 2 / fitted
    places = [(k, j) for k in range(classes) for j in range(width)]
    blocks = [[second_difference(design, observed, beta, a, b) for b in places] for a in places]
    for a in range(expected.rows):
        for b in range(expected.rows):
            allowance = mpf(10) ** -12 * mpmath.sqrt(expected[a, a] * expected[b, b])
            if abs(blocks[a][b] - expected[a, b]) > allowance:
                raise RuntimeError(f"The information of {name} disagrees.")
    result = {
        "name": name,
        "columns": [[float(value) for value in column] for column in columns],
        "counts": counts,
        "coefficients": [numbers((b[j] - mean[j]) / sizes[j] for j in range(width)) for b in beta],
        "rows": kept,
        "probabilities": [numbers(ps) for ps in p],
        "deviance": float(deviance),
        "pearson": float(pearson),
        "logLikelihood": float(log_likelihood(design, observed, beta)),
    }
    if information:
        scale = [sizes[j] for _ in range(classes) for j in range(width)]
        result["information"] = [
            numbers(value * scale[a] * scale[b] for b, value in enumerate(row)) for a, row in enumerate(blocks)
        ]
    return result


def one_row(logits, counts):
    p = probabilities([mpf(value) for value in logits])
    n = sum(counts)
    return {
        "logits": logits,
        "counts": counts,
        "logs": numbers(mpmath.log(q) for q in p),
        "probabilities": numbers(p),
        "score": numbers(y - n * q for y, q in zip(counts, p, strict=True)),
        "deviance": float(mpmath.fsum(2 * y * mpmath.log(y / (n * q)) for y, q in zip(counts, p, strict=True) if y)),
    }


def wide(value):
    return np.array([1 / value, 2 / value, 3 / value, value])


def draw(rng, columns, slopes, trials):
    logits = np.column_stack(columns) @ np.array(slopes).T
    p = np.exp(logits - logits.max(axis=1, keepdims=True))
    return [rng.multinomial(n, q / q.sum()) for n, q in zip(trials, p, strict=True)]


def main():
    rng = np.random.Generator(np.random.PCG64DXSM(1064))
    one = np.ones(12)
    x, z = rng.normal(0, 1, 12).round(2), rng.normal(0, 2, 12).round(2)
    trials = rng.integers(5, 40, 12)
    trials[4] = 0
    single = rng.normal(0, 1, 40).round(3)
    year = 2000.1 + np.arange(8)
    data = {
        "versions": {package: version(package) for package in ("mpmath", "numpy")},
        "cases": [
            case("continuous", [one, x, z],
                 draw(rng, [one, x, z], [[0.5, 1, 0], [0, -0.5, 0.4], [-1, 0, 0.3], [0, 0, 0]], trials)),
            case("sparse", [np.ones(40), single],
                 draw(rng, [np.ones(40), single], [[0.3, 1], [0, -0.7], [0, 0]], [1] * 40)),
            # The counts are near the largest Int32, and the predictor nearly repeats the constant.
            case("largeCounts", [np.ones(8), year],
                 draw(rng, [np.ones(8), year - 2003], [[1, 0.3], [-4, 0.1], [0, 0]], [2_000_000_000] * 8)),
            # No one chose the last class. Without a constant its coefficient still has a finite estimate.
            case("missingClassWithoutConstant", [np.array([-2.0, -1, 0.5, 1, 3])],
                 [[3, 4, 0], [5, 2, 0], [1, 6, 0], [2, 7, 0], [1, 9, 0]]),
            # Rare outcomes and large counts. A small rounding error in the deviance is larger than its last decreases.
            case("rare", [np.ones(3)], [[7, 99993], [7, 99993], [3, 99997]]),
            case("nearlyEqualRates", [np.ones(3)], [[12, 9988], [13, 9987], [14, 9986]]),
            case("nearlyEqualLargeCounts", [np.ones(2)], [[19680026, 21440870], [14943745, 16279687]]),
            case("rareAmongSix", [np.ones(3)],
                 [[237836, 202720, 596, 7759032, 58, 37312904], [439569, 373896, 1078, 14307890, 92, 68845936],
                  [364927, 311584, 934, 11909046, 87, 57281377]]),
            # Where the second class was observed, the predictor is zero.
            case("observedOnlyAtZero", [np.ones(3), np.array([-1.0, 0, 1])],
                 [[M, 0, M // 3], [M // 2, M, M // 4], [M // 3, 0, M]]),
            case("largeMissingClassWithoutConstant", [np.array([-1.3, -0.4, 0.7, 1.1])],
                 [[10 * M, 5 * M, 0], [5 * M, 10 * M, 0], [10 * M // 3, 10 * M // 7, 0], [2 * M, 10 * M, 0]]),
            # The last two columns differ by about 1e-10.
            case("nearlyRepeated", [np.ones(8), REPEATED, REPEATED + 1e-10 * np.array([3.0, -1, 4, 1, -5, 9, 2, -6])],
                 [[4, 7, 3], [6, 2, 5], [3, 8, 4], [5, 5, 5], [7, 1, 6], [2, 9, 4], [4, 4, 8], [9, 3, 2]]),
            # The last profile is far from the others.
            case("outlier5e3", [np.ones(5), np.array([0.0, 1, 2, 3, 5e3])], OUTLIER),
            case("outlier7e4", [np.ones(5), np.array([0.0, 1, 2, 3, 7e4])], OUTLIER),
            case("outlier1e6", [np.ones(5), np.array([0.0, 1, 2, 3, 1e6])], OUTLIER),
            # The counts of the first profile contradict the trend of the others.
            case("contradiction1e3", [np.ones(8), np.array([1e3, *OTHERS])], CONTRADICTION, information=False),
            case("contradiction1e16", [np.ones(8), np.array([1e16, *OTHERS])], CONTRADICTION, information=False),
            case("contradictionOfThree", [np.ones(6), np.array([1e6, -1, 0.5, 1, 1.5, 2])],
                 [[5, 1, 0], [4, 1, 2], [2, 3, 1], [1, 3, 3], [1, 4, 2], [0, 5, 3]], information=False),
            # Rounding in the logits changes this deviance by more than its last decreases.
            case("largeScores", [np.ones(6), LARGE_SCORES],
                 [
                     [633379273, 253, 1366652462],
                     [7371979, 1, 1992538421],
                     [8527914, 0, 1991446300],
                     [545345249, 205, 1454661352],
                     [9677066, 0, 1990311772],
                     [96672040, 22, 1903225696],
                 ], information=False),
            # A full first step overshoots.
            case("overshoot", [np.array([-0.697412, 0.687384, -0.762289, -0.317256, -0.916885])],
                 [
                     [9232, 669, 1, 80],
                     [9654, 172, 1, 181],
                     [9274, 711, 3, 64],
                     [9447, 426, 1, 111],
                     [9175, 774, 1, 78],
                 ], information=False),
            # The mean of the column rounds one entry to almost zero.
            case("rowNearZero", [CENTERED - CENTERED.mean()], OVERLAP, information=False),
            case("smallFirstRow", [np.array([1e-8, 1, 2, -1])], OVERLAP, information=False),
            # The largest entry divided by a typical one is too large for a double from 1e155 on.
            *[
                case(f"wide{power}", [np.ones(4), wide(10.0**power)], OVERLAP, information=False)
                for power in (50, 153, 155, 300)
            ],
        ],
        "rows": [
            one_row([800, 0, -800.5], [5, 0, 0]),
            one_row([800, 0, -800.5], [0, 2, 1]),
            one_row([-3000, -3000.25, -2999], [4, 1, 7]),
            one_row([0, -40, -41], [2_000_000_000, 0, 0]),
            one_row([1e300, 0], [1, 0]),
            one_row([1e-9, 0, 0], [100, 100, 100]),
        ],
    }
    path = Path(__file__).with_suffix(".json")
    path.write_text(json.dumps(data, allow_nan=False) + "\n", encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()
