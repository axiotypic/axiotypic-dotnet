"""Compares the diagnostics of ArviZ with those of .NET, and shows the cause of every difference.

The functions below follow the rules in bayesian/Convergence.md with NumPy and SciPy. Where ArviZ and .NET use different
rules, a test shows that the .NET rule gives the .NET result, so nothing else causes the difference.
"""

from fractions import Fraction

import arviz as az
import numpy as np
import pytest
from conftest import EXPECTED, FILES
from saved_draws import read_draws
from scipy import special, stats

pytestmark = pytest.mark.filterwarnings("ignore:The variable 'cost/benefit':UserWarning")

# These were set before the first comparison. The means differ only by the order of the additions, and the bound for
# that is the number of draws times the rounding of one addition. The others allow for more steps.
R_HAT = 1e-10
SIZE = 1e-9
SPREAD = 1e-9
# Both implementations fit a Pareto tail and sum on the log scale. Allow for rounding in the fit and the sums.
LOO = 1e-10

# The divergent chain never moves, and it has a test of its own.
FILES_WITH_CHAINS = ["prior", "hierarchical", "dimensions", "scored"]
SEVERAL_CHAINS = FILES_WITH_CHAINS[1:]


@pytest.mark.parametrize(("name", "response"), [("pooled", "y"), ("pooled", "visits"), ("limited", "y")])
def test_loo_agrees_with_dotnet_for_each_held_out_unit(name, response):
    tree = read_draws(FILES / f"{name}.axiotypic")
    expected = EXPECTED[name]["logLikelihoods"][response]
    loo = az.loo(tree, var_name=response, pointwise=True)
    assert loo.elpd == pytest.approx(expected["elpd"], abs=LOO)
    assert loo.elpd_i.values == pytest.approx(expected["pointwise"], abs=LOO)
    assert loo.pareto_k.values == pytest.approx(expected["paretoK"], abs=LOO)


def test_arviz_leaves_the_weights_unsmoothed_when_the_tail_quartile_equals_the_minimum():
    tree = read_draws(FILES / "scored.axiotypic")
    expected = EXPECTED["scored"]["logLikelihoods"]["y"]
    values = tree["log_likelihood/y"].values.reshape(40, 3)
    # The eight largest importance ratios correspond to the eight smallest log likelihoods.
    # In the first two tails the two smallest ratios are equal. ArviZ declines the fit and .NET accepts it.
    tail = np.sort(values, axis=0)[:8]
    assert (tail[-1] == tail[-2]).tolist() == [True, True, False]
    loo = az.loo(tree, pointwise=True)
    assert np.isnan(loo.pareto_k.values[:2]).all()
    assert np.isfinite(expected["paretoK"]).all()
    unsmoothed = np.log(len(values)) - special.logsumexp(-values[:, :2], axis=0)
    assert loo.elpd_i.values[:2] == pytest.approx(unsmoothed, abs=LOO)
    assert loo.elpd_i.values[2] == pytest.approx(expected["pointwise"][2], abs=LOO)
    assert loo.pareto_k.values[2] == pytest.approx(expected["paretoK"][2], abs=LOO)


def test_compare_uses_the_same_response_from_two_fits():
    fits = {name: read_draws(FILES / f"{name}.axiotypic") for name in ("pooled", "scored")}
    comparison = az.compare(fits, var_name="y", round_to="none")
    for name in fits:
        expected = az.loo(fits[name], var_name="y").elpd
        assert comparison.loc[name, "elpd"] == pytest.approx(expected, abs=LOO)


def quantities(name):
    """Yields the label, the draws by chain and the .NET summary of each element."""
    tree = read_draws(FILES / f"{name}.axiotypic")
    group = tree["prior" if name == "prior" else "posterior"]
    for variable, saved in zip(group.data_vars.values(), EXPECTED[name]["variables"].values(), strict=True):
        values = variable.values.reshape(*variable.shape[:2], -1)
        for element, (label, summary) in enumerate(saved["summary"].items()):
            yield label, values[:, :, element], {key: float(value) for key, value in summary.items()}


def halves(chains):
    count = chains.shape[1] // 2
    return np.vstack((chains[:, :count], chains[:, -count:]))


def r_hat(chains):
    return float(az.rhat(chains, method="identity"))


def normal_scores(values):
    return stats.norm.ppf((stats.rankdata(values).reshape(values.shape) - 0.375) / (values.size + 0.25))


def dotnet_rank_r_hat(chains):
    """Folds around the median of every draw, also the middle one of an odd chain, with exact arithmetic."""
    ordered = sorted(map(Fraction, chains.ravel().tolist()))
    median = (ordered[(len(ordered) - 1) // 2] + ordered[len(ordered) // 2]) / 2
    split = halves(chains)
    distances = [abs(Fraction(value) - median) for value in split.ravel().tolist()]
    positions = {distance: position for position, distance in enumerate(sorted(set(distances)))}
    folded = np.array([positions[distance] for distance in distances]).reshape(split.shape)
    return max(r_hat(normal_scores(split)), r_hat(normal_scores(folded)))


def dotnet_tail_size(chains):
    """Uses the draws at or below the 5% point, and those at or above the 95% point."""
    ordered = np.sort(chains, axis=None)
    offset = (ordered.size - 1) // 20
    indicators = (chains <= ordered[offset], chains >= ordered[-1 - offset])
    return min(dotnet_size(tail.astype(float), stop_early=True) for tail in indicators)


def dotnet_size(chains, stop_early):
    """Adds pairs of autocorrelations up to the first pair that is not positive.

    With stop_early, the last pair is the one at the first even lag of at least n - 5, for halves of n draws, and
    only its even lag counts. That is the rule of R's posterior package.
    """
    split = halves(chains)
    count, draws = split.shape
    centered = split - split.mean(axis=1, keepdims=True)
    squares = np.sum(centered**2)
    within = squares / count / (draws - 1)
    variance = squares / split.size + np.var(split.mean(axis=1), ddof=1)

    def correlation(lag):
        products = np.sum(centered[:, : draws - lag] * centered[:, lag:])
        return 1 - (within - products / split.size) / variance if lag else 1.0

    total = -1.0
    bound = np.inf
    for lag in range(0, draws - 1, 2):
        even = correlation(lag)
        pair = even + correlation(lag + 1)
        if pair <= 0 or (stop_early and lag >= draws - 5):
            total += even if pair >= 0 else max(0, even)
            break
        bound = min(bound, pair)
        total += 2 * bound
    return split.size / max(total, 1 / np.log10(split.size))


@pytest.mark.parametrize("name", FILES_WITH_CHAINS)
def test_the_means_and_intervals_agree(name):
    for label, chains, expected in quantities(name):
        bound = chains.size * np.finfo(float).eps * np.abs(chains).max()
        assert chains.mean() == pytest.approx(expected["mean"], rel=0, abs=bound), label
        assert chains.std(ddof=1) == pytest.approx(expected["standardDeviation"], rel=SPREAD), label
        interval = [expected["lower"], expected["upper"]]
        assert az.eti(chains, prob=0.9, axis=None) == pytest.approx(interval, rel=SPREAD), label


@pytest.mark.parametrize("name", SEVERAL_CHAINS)
def test_split_r_hat_agrees(name):
    for label, chains, expected in quantities(name):
        assert az.rhat(chains, method="split") == pytest.approx(expected["splitRHat"], rel=R_HAT), label


@pytest.mark.parametrize("name", FILES_WITH_CHAINS)
def test_bulk_size_agrees(name):
    for label, chains, expected in quantities(name):
        assert az.ess(chains, method="bulk") == pytest.approx(expected["bulkEss"], rel=SIZE), label


@pytest.mark.parametrize("name", ["prior", "hierarchical", "scored"])
def test_tail_size_agrees_at_the_same_quantiles(name):
    for label, chains, expected in quantities(name):
        assert (chains.size - 1) % 20 != 0
        size = az.ess(chains, method="tail", prob=(0.05, 0.95))
        assert size == pytest.approx(expected["tailEss"], rel=SIZE), label


def test_the_summary_agrees_with_an_interval_of_90_percent():
    # The advice in the README. The tail size of a summary uses the ends of its interval.
    tree = read_draws(FILES / "hierarchical.axiotypic")
    summary = az.summary(tree, ci_prob=0.9, round_to="none")
    default = az.summary(tree, round_to="none")
    for label, _, expected in quantities("hierarchical"):
        assert summary.loc[label, "mean"] == pytest.approx(expected["mean"], rel=1e-10), label
        assert summary.loc[label, "ess_bulk"] == pytest.approx(expected["bulkEss"], rel=SIZE), label
        assert summary.loc[label, "ess_tail"] == pytest.approx(expected["tailEss"], rel=SIZE), label
        assert default.loc[label, "ess_tail"] != pytest.approx(expected["tailEss"], rel=1e-3), label


@pytest.mark.parametrize("name", FILES_WITH_CHAINS)
def test_the_dotnet_rules_explain_the_other_differences(name):
    for label, chains, expected in quantities(name):
        assert r_hat(halves(chains)) == pytest.approx(expected["splitRHat"], rel=R_HAT), label
        assert dotnet_rank_r_hat(chains) == pytest.approx(expected["rankRHat"], rel=R_HAT), label
        assert dotnet_tail_size(chains) == pytest.approx(expected["tailEss"], rel=SIZE), label
        assert dotnet_size(chains, stop_early=False) == pytest.approx(expected["meanEss"], rel=SIZE), label


def test_the_documented_differences_exist():
    # If one of these fails, ArviZ or .NET has changed its rule. Correct the table in the README.
    def differs(name, diagnostic, key, **options):
        return sum(
            diagnostic(chains, **options) != pytest.approx(expected[key], rel=1e-9)
            for _, chains, expected in quantities(name)
        )

    assert all(np.isnan(az.rhat(chains)) for _, chains, _ in quantities("prior"))
    assert differs("hierarchical", az.rhat, "rankRHat") > 0
    assert differs("dimensions", az.rhat, "rankRHat") > 0
    assert differs("dimensions", az.ess, "tailEss", method="tail", prob=(0.05, 0.95)) > 0
    assert differs("scored", az.ess, "meanEss", method="mean") > 0


def test_a_chain_that_never_moves():
    for _, chains, expected in quantities("divergent"):
        assert np.ptp(chains) == 0
        assert np.isnan(expected["bulkEss"])
        assert az.ess(chains) == chains.size
