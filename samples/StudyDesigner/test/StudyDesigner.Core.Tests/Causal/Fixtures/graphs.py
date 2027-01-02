"""Write study-designer-graphs.json, the analyses and plans that Study Designer shares with apps in other languages.

Run `uv run graphs.py` in this directory. The script uses another method than the app where it can:

- It gets the covariances from the inverse of a matrix, and not from one variable after another.
- It knows no rules for paths. A choice of variables is valid if a regression finds the whole effect when the effects
  are random, and a pair has no link if its partial correlation is then zero.
- The power is an average of noncentral t distributions from SciPy, over how much the cause varies in a study. The app
  averages central ones over an angle.
- The chance of success comes from numerical integration.
"""

import json
import math
from itertools import combinations
from pathlib import Path

import numpy as np
from scipy import integrate, optimize, stats

LEVEL = 0.025
MOST_PEOPLE = 100_000
LARGEST_PLAN = 1_000_000
USUAL_SD = 10
USUAL_PLANNER = {
    "standardDeviation": USUAL_SD,
    "analysis": "pValue",
    "claim": "gainOnly",
    "level": LEVEL,
    "gainIsUncertain": True,
}
RANDOM = np.random.default_rng(20270101)
NODES, WEIGHTS = np.polynomial.legendre.leggauss(64)

DESCRIPTION = (
    "What Study Designer says about causal graphs, for apps in other languages too. CausalCasesTests checks it, and "
    "graphs.py calculates it with NumPy and SciPy. study is a file in the format of study-designer-files.json. "
    "effect, finds and spread are in standard deviations. finds is the coefficient of the cause in a regression with "
    "the adjusted variables. power is for a one-sided t test at level 0.025 in the direction of finds, with the "
    "people of the study. The variables have normal distributions. The cause varies more in some studies than in "
    "others. So the standard error is spread divided by the square root of a number with a chi-squared distribution, "
    "which has people less the adjusted variables and 1 degrees of freedom. power is the average over that number, "
    "and every result that uses the power uses this average. The people in a choice are the smallest size with the "
    "target power, up to 100,000. null is a result that does not exist, and not zero. current is the choice of the "
    "study. Its noSize says why people is null: biased, noEffect, overLimit or impossible. impossible names a "
    "variable whose causes explain more than all of it, and then there are no numbers. choices has every choice of "
    "measured variables in order. The valid ones come first, and of those the one that needs the fewest people. Of "
    "the others, the ones with the fewest variables come first. Those with equally many go by the sum of 2 to the "
    "power of each variable's place, from 0, among the ones to choose from. faults are the reasons for bias in order, "
    "and the app explains the first. fix is a variable to add to the choice or to take out, or null if neither helps. "
    "obstacle is the reason that no choice removes. A remedy measures a variable, or chooses the cause at random. In "
    "the second, arrows has the effects in the standard deviations of the new study. Do not round them, because paths "
    "that cancel would then leave a small effect. predictions are the pairs without a link among people who are alike "
    "in some variables. Each of plans sends the current choice to the planner. before has the settings that the "
    "planner had. Its standardDeviation is the points in one standard deviation of the outcome, or null for an empty "
    "box. inputs is what the planner then has, or null if it gets nothing. It keeps the points and gainIsUncertain, "
    "and the other settings in before change to those of the graph page. Its gain is never negative, and "
    "lowersOutcome says that a lower outcome is the gain. In results, standardError is spread, in points, divided by "
    "the square root of people less the adjusted variables and 3. Its square is the average over many studies. "
    "criticalEstimate is the smallest estimate that is significant with that standard error. smallestGain has the "
    "target power with the people of the study. success is the chance that there is a gain and that it is "
    "significant. The plausible gains have a normal distribution with mean gain and standard deviation "
    "gainStandardDeviation. success is the integral of the power times the density of that distribution over the "
    "gains above zero. A gain of zero or less adds nothing, and the density of the others stays the same. So success "
    "never exceeds ceiling, the chance of a gain above zero. sizeForPower is the size with the target power, and "
    "sizeForSuccess the one with the target success, both up to 1,000,000. If gainIsUncertain is false, the gain is "
    "fixed, and success and sizeForSuccess are null. tolerances are the largest absolute differences. A value without "
    "one must be equal: counts, sizes, names, order, what is valid and why something is missing."
)

# Set from the precision of the methods, before any comparison. Linear algebra on a few variables loses a few digits,
# and the distributions have about ten.
TOLERANCES = {
    "effect": 1e-12,
    "explained": 1e-12,
    "finds": 1e-12,
    "spread": 1e-12,
    "gain": 1e-12,
    "standardDeviation": 0,
    "gainStandardDeviation": 1e-12,
    "level": 0,
    "targetPercent": 0,
    "power": 1e-9,
    "standardError": 1e-12,
    "criticalEstimate": 1e-9,
    "smallestGain": 1e-9,
    "success": 1e-9,
    "ceiling": 1e-12,
}


class Graph:
    def __init__(self, variables, arrows, cause, outcome):
        self.names = [name for name, *_ in variables]
        self.measured = [is_measured for _, is_measured, *_ in variables]
        self.arrows = arrows
        self.cause, self.outcome = self.names.index(cause), self.names.index(outcome)
        self.others = [i for i in range(len(variables)) if self.measured[i] and i not in (self.cause, self.outcome)]

    def total(self, effects=None):
        """Row i and column j hold the whole effect of variable j on variable i."""
        direct = np.zeros((len(self.names), len(self.names)))
        for i, (source, target, effect) in enumerate(self.arrows):
            direct[self.names.index(target), self.names.index(source)] = effect if effects is None else effects[i]
        return np.linalg.inv(np.eye(len(self.names)) - direct)

    def chance(self):
        """The variance that chance adds to each variable, so that every variance is 1."""
        return np.linalg.solve(self.total() ** 2, np.ones(len(self.names)))

    def covariance(self):
        return self.total() @ np.diag(self.chance()) @ self.total().T

    def random_models(self):
        """Total effects and covariances for random effects, so that nothing is zero by chance."""
        for _ in range(5):
            total = self.total(RANDOM.uniform(0.3, 1.5, len(self.arrows)) * RANDOM.choice([-1, 1], len(self.arrows)))
            yield total, total @ total.T

    def is_valid(self, adjusted):
        return all(
            abs(regress(covariance, self.cause, self.outcome, adjusted)[0] - total[self.outcome, self.cause]) < 1e-9
            for total, covariance in self.random_models()
        )

    def reaches(self, source, target):
        return source != target and any(abs(total[target, source]) > 1e-9 for total, _ in self.random_models())

    def find(self, names):
        return [self.names.index(name) for name in names]


def drop_rounding(effect):
    """Effects that cancel leave about 1e-17, and the answer is zero."""
    return 0 if abs(effect) < 1e-15 else float(effect)


def regress(covariance, cause, outcome, adjusted):
    """The coefficient of the cause, and its standard error times the square root of the size in a large study."""
    used = [cause, *adjusted]
    inverse = np.linalg.inv(covariance[np.ix_(used, used)])
    coefficients = inverse @ covariance[used, outcome]
    left = covariance[outcome, outcome] - coefficients @ covariance[used, outcome]
    return coefficients[0], math.sqrt(left * inverse[0, 0])


class Test:
    """The one-sided t test of a coefficient. The cause varies more in some studies than in others."""

    def __init__(self, spread, adjusted):
        self.spread, self.adjusted = spread, adjusted

    def error(self, people):
        """The standard error whose square is the average over many studies. The variation costs two people."""
        return self.spread / math.sqrt(people - self.adjusted - 3)

    def freedom(self, people):
        return people - self.adjusted - 2

    def critical(self, people):
        return stats.t.isf(LEVEL, self.freedom(people))

    def power(self, people, gain):
        # Divide what the adjusted variables leave of the cause by its standard deviation. The sum of the squares then
        # has a chi-squared distribution. Its root has a standard deviation of about 0.7, so nothing of note is farther
        # than six from the middle.
        degrees = people - self.adjusted - 1
        low, high = max(0, math.sqrt(degrees) - 6), math.sqrt(degrees) + 6
        roots = low + (high - low) * (1 + NODES) / 2
        found = stats.nct.sf(self.critical(people), self.freedom(people), gain * roots / self.spread)
        return float(np.average(found, weights=WEIGHTS * stats.chi.pdf(roots, degrees)))

    def success(self, people, gain, deviation):
        """The chance that there is a gain and that it is significant. A gain of zero or less adds nothing."""

        def found(at):
            return stats.norm.pdf(at, gain, deviation) * self.power(people, at)

        # Nothing of note is farther than ten standard deviations away. The power rises near the critical estimate.
        rise = self.critical(people) * self.error(people)
        last = gain + 10 * deviation
        points = [point for point in (rise, gain) if 0 < point < last]
        return integrate.quad(found, 0, last, points=points, epsabs=1e-13, epsrel=1e-12, limit=500)[0]

    def size(self, target, chance, largest):
        """The smallest size that reaches the target, or null. The chance never falls with the size."""
        if chance(largest) < target:
            return None
        low, high = self.adjusted + 3, largest
        while high - low > 1:
            middle = (low + high) // 2
            low, high = (low, middle) if chance(middle) >= target else (middle, high)
        return high


def get_faults(graph, adjusted):
    """Why a choice is biased, in the order of the app.

    This is enough for the graphs below. What affects both ends does so with an arrow to each, and what follows from two
    variables is the cause, the outcome or something that follows from the outcome.
    """
    faults = []
    arrows = {(source, target) for source, target, _ in graph.arrows}
    cause, outcome = graph.names[graph.cause], graph.names[graph.outcome]
    for i, name in enumerate(graph.names):
        if i not in adjusted and {(name, cause), (name, outcome)} <= arrows:
            fix = name if graph.measured[i] else None
            faults.append({"kind": "commonCause", "variable": name, "sources": [], "fix": fix})
    for i in adjusted:
        if graph.reaches(graph.cause, i) and graph.reaches(i, graph.outcome):
            faults.append({"kind": "mediator", "variable": graph.names[i], "sources": [], "fix": graph.names[i]})
    for i in adjusted:
        if graph.reaches(graph.outcome, i):
            sources = [cause, outcome] if (cause, graph.names[i]) in arrows else [outcome]
            faults.append({"kind": "result", "variable": graph.names[i], "sources": sources, "fix": graph.names[i]})
    assert graph.is_valid(adjusted) == (not faults), (graph.names, adjusted)
    return faults


def compare(graph, adjusted, study, is_possible=True):
    faults = get_faults(graph, adjusted)
    choice = {"adjusted": [graph.names[i] for i in adjusted], "valid": not faults, "faults": faults}
    if not is_possible:
        return choice | {"finds": None, "spread": None, "power": None, "people": None}
    finds, spread = regress(graph.covariance(), graph.cause, graph.outcome, adjusted)
    finds = drop_rounding(finds)
    test = Test(spread, len(adjusted))
    people = None
    if not faults and abs(finds) > 1e-9:
        people = test.size(study["targetPercent"] / 100, lambda size: test.power(size, abs(finds)), MOST_PEOPLE)
    return choice | {
        "finds": finds,
        "spread": spread,
        "power": test.power(study["people"], abs(finds)),
        "people": people,
    }


def get_choices(graph, study):
    """Every choice. Python sorts without changing the order of equals, and so does the app."""
    choices = [
        compare(graph, [other for place, other in enumerate(graph.others) if bits >> place & 1], study)
        for bits in range(1 << len(graph.others))
    ]
    return sorted(
        choices,
        key=lambda choice: (
            not choice["valid"],
            choice["people"] or math.inf,
            -round(choice["power"], 12) if choice["valid"] else 0,
            len(choice["adjusted"]),
        ),
    )


def get_predictions(graph):
    measured = [i for i, is_measured in enumerate(graph.measured) if is_measured]
    models = [covariance for _, covariance in graph.random_models()]
    predictions = []
    for first, second in combinations(measured, 2):
        rest = [i for i in measured if i not in (first, second)]
        sets = (alike for size in range(len(rest) + 1) for alike in combinations(rest, size))
        for alike in sets:
            if all(abs(regress(covariance, first, second, alike)[0]) < 1e-9 for covariance in models):
                names = [graph.names[i] for i in alike]
                predictions.append({"first": graph.names[first], "second": graph.names[second], "alike": names})
                break
    return predictions


def get_remedies(graph, study):
    remedies = []
    variables = [(variable["name"], variable["isMeasured"]) for variable in study["variables"]]
    for name, is_measured in variables:
        if not is_measured:
            measured = Graph(
                [(other, other == name or known) for other, known in variables],
                graph.arrows,
                study["cause"],
                study["outcome"],
            )
            remedies.append({"measure": name, "random": False, "choice": get_choices(measured, study)[0]})

    # Chance decides the cause, with a variance of 1. Every other variable keeps its effects and its own chance.
    arrows = [arrow for arrow in graph.arrows if arrow[1] != study["cause"]]
    changed = Graph(variables, arrows, study["cause"], study["outcome"])
    chance = graph.chance()
    chance[graph.cause] = 1
    variances = np.diag(changed.total() @ np.diag(chance) @ changed.total().T)
    spreads = dict(zip(graph.names, np.sqrt(variances), strict=True))
    changed.arrows = [
        (source, target, float(effect * spreads[source] / spreads[target])) for source, target, effect in arrows
    ]
    remedies.append(
        {
            "measure": None,
            "random": True,
            "choice": get_choices(changed, study)[0],
            "arrows": [{"from": source, "to": target, "effect": effect} for source, target, effect in changed.arrows],
        }
    )
    return remedies


def round_amount(amount):
    """Six decimals, or six digits if the amount is small."""
    return round(amount, min(15, max(6, 5 - math.floor(math.log10(amount)))))


def get_plan(study, choice, effect, before):
    """The planner gets a valid choice with an effect to find. An empty box gets the usual standard deviation.

    Of the settings before, only the standard deviation stays, and whether the gain is uncertain.
    """
    if not choice["valid"] or effect is None or abs(effect) <= 1e-9:
        return {"before": before, "inputs": None, "results": None}
    points = USUAL_SD if before["standardDeviation"] is None else before["standardDeviation"]
    gain = round_amount(abs(effect) * points)
    gain_deviation = max(1e-9, round_amount(gain / 2))
    is_uncertain = before["gainIsUncertain"]
    adjusted, people, target = len(choice["adjusted"]), study["people"], study["targetPercent"] / 100
    test = Test(points * choice["spread"], adjusted)
    ceiling = float(stats.norm.sf(0, gain, gain_deviation))
    power_size = test.size(target, lambda size: test.power(size, gain), LARGEST_PLAN)
    success_size = None
    if is_uncertain and target < ceiling:
        success_size = test.size(target, lambda size: test.success(size, gain, gain_deviation), LARGEST_PLAN)
    smallest = optimize.brentq(
        lambda at: test.power(people, at) - target, 0, 20 * test.error(people), xtol=1e-15, rtol=1e-14
    )
    return {
        "before": before,
        "inputs": {
            "cause": study["cause"],
            "outcome": study["outcome"],
            "adjusted": choice["adjusted"],
            "spread": choice["spread"],
            "lowersOutcome": effect < 0,
            "gain": gain,
            "standardDeviation": points,
            "gainIsUncertain": is_uncertain,
            "gainStandardDeviation": gain_deviation,
            "analysis": "pValue",
            "claim": "gainOnly",
            "level": LEVEL,
            "people": people,
            "targetPercent": study["targetPercent"],
        },
        "results": {
            "degreesOfFreedom": test.freedom(people),
            "standardError": test.error(people),
            "criticalEstimate": float(test.critical(people) * test.error(people)),
            "smallestGain": smallest,
            "power": test.power(people, gain),
            "success": test.success(people, gain, gain_deviation) if is_uncertain else None,
            "sizeForPower": {"status": "found" if power_size else "largestSizeTooSmall", "size": power_size},
            "sizeForSuccess": {
                "status": "found" if success_size else "largestSizeTooSmall" if target < ceiling else "outOfReach",
                "size": success_size,
                "ceiling": ceiling,
            }
            if is_uncertain
            else None,
        },
    }


def analyze(name, variables, arrows, cause, outcome, adjusted, people=150, target=80, planners=({},), choices=False):
    study = {
        "format": "study-designer-causal-graph",
        "version": 1,
        "variables": [
            {"name": name, "isMeasured": is_measured, "x": x, "y": y} for name, is_measured, x, y in variables
        ],
        "arrows": [{"from": source, "to": target, "effect": effect} for source, target, effect in arrows],
        "adjusted": adjusted,
        "cause": cause,
        "outcome": outcome,
        "people": people,
        "targetPercent": target,
    }
    graph = Graph(variables, arrows, cause, outcome)
    left = graph.chance().min()
    is_possible = left >= 0.001
    effect = drop_rounding(graph.total()[graph.outcome, graph.cause]) if is_possible else None
    current = compare(graph, graph.find(adjusted), study, is_possible)
    if current["people"] is None:
        current["noSize"] = (
            "impossible"
            if not is_possible
            else "biased"
            if not current["valid"]
            else "noEffect"
            if abs(effect) <= 1e-9
            else "overLimit"
        )
    case = {"name": name, "study": study, "effect": effect}
    if not is_possible:
        case["impossible"] = {"variable": graph.names[int(graph.chance().argmin())], "explained": 1 - float(left)}
    case["current"] = current
    if choices:
        case["choices"] = get_choices(graph, study)
    has_answer = any(
        graph.is_valid(chosen) for size in range(len(graph.others) + 1) for chosen in combinations(graph.others, size)
    )
    if not has_answer:
        hidden = next(fault for fault in current["faults"] if fault["fix"] is None)
        case |= {"obstacle": hidden, "remedies": get_remedies(graph, study)}
    case["predictions"] = get_predictions(graph)
    case["plans"] = [get_plan(study, current, effect, USUAL_PLANNER | planner) for planner in planners]
    return case


TUTORING = [
    ("Prior grade", True, 0.5, 0),
    ("Exam version", True, 1, 0.02),
    ("Distance", True, 0, 0.02),
    ("Tutoring", True, 0.16, 0.37),
    ("Practice", True, 0.5, 0.68),
    ("Score", True, 0.84, 0.37),
    ("Survey reply", True, 0.5, 1),
]
TUTORING_ARROWS = [
    ("Prior grade", "Tutoring", 0.4),
    ("Distance", "Tutoring", -0.4),
    ("Tutoring", "Practice", 0.4),
    ("Prior grade", "Score", 0.4),
    ("Exam version", "Score", 0.45),
    ("Practice", "Score", 0.2),
    ("Tutoring", "Score", 0.12),
    ("Tutoring", "Survey reply", 0.3),
    ("Score", "Survey reply", 0.3),
]
QUESTION = ("Tutoring", "Score")
BEST = ["Prior grade", "Exam version"]

# What the planner can have from an earlier study. A regression needs other settings.
BAYESIAN = {"analysis": "posteriorProbability", "claim": "gainOrLoss", "level": 0.05}
CERTAIN = {"gainIsUncertain": False}


def place(*names):
    return [(name, True, i / (len(names) - 1), 0.5) for i, name in enumerate(names)]


def dump(value, indent=0):
    """JSON with each list and object on one line if it fits."""
    line = json.dumps(value, ensure_ascii=False)
    if not isinstance(value, dict | list) or len(line) + indent <= 240:
        return line
    inner = " " * (indent + 2)
    if isinstance(value, dict):
        parts = [f"{inner}{json.dumps(key)}: {dump(item, indent + 2)}" for key, item in value.items()]
        return "{\n" + ",\n".join(parts) + "\n" + " " * indent + "}"
    return "[\n" + ",\n".join(inner + dump(item, indent + 2) for item in value) + "\n" + " " * indent + "]"


def main():
    decrease = [(*arrow[:2], -0.5) if arrow[:2] == QUESTION else arrow for arrow in TUTORING_ARROWS]
    hidden = [("Motivation", "Tutoring", 0.3), ("Motivation", "Score", 0.3)]
    cases = [
        analyze("tutoring", TUTORING, TUTORING_ARROWS, *QUESTION, BEST, planners=[BAYESIAN, CERTAIN], choices=True),
        analyze("tutoring without adjustment", TUTORING, TUTORING_ARROWS, *QUESTION, []),
        analyze(
            "a cause of both that nobody measures",
            [*TUTORING, ("Motivation", False, 0.9, 0.9)],
            [*TUTORING_ARROWS, *hidden],
            *QUESTION,
            BEST,
        ),
        analyze(
            "a decrease",
            TUTORING,
            decrease,
            *QUESTION,
            BEST,
            people=60,
            target=98,
            planners=[{"standardDeviation": None}],
        ),
        analyze(
            "effects that no data can have", place("T", "B", "Y"), [("T", "Y", 0.9), ("B", "Y", 0.5)], "T", "Y", []
        ),
        analyze(
            "effects that cancel",
            place("T", "M", "Y"),
            [("T", "M", 0.3), ("M", "Y", 0.3), ("T", "Y", -0.09)],
            "T",
            "Y",
            [],
        ),
        analyze(
            "a small effect",
            place("T", "Y"),
            [("T", "Y", 0.01)],
            "T",
            "Y",
            [],
            people=50_000,
            planners=[{"standardDeviation": 15}],
        ),
        analyze(
            "an effect that only the planner finds a size for",
            place("T", "Y"),
            [("T", "Y", 0.005)],
            "T",
            "Y",
            [],
            people=1000,
        ),
        analyze(
            "an effect too small for any study",
            place("T", "A", "B", "Y"),
            [("T", "A", 0.01), ("A", "B", 0.01), ("B", "Y", 0.01)],
            "T",
            "Y",
            [],
        ),
    ]
    document = {"description": DESCRIPTION, "tolerances": TOLERANCES, "analyses": cases}
    path = Path(__file__).with_name("study-designer-graphs.json")
    path.write_text(dump(document) + "\n", encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()
