"""Compares the tree with what .NET says about the draws in memory, and checks that bad files are refused."""

import copy
import hashlib
import itertools
import json
import os
import subprocess
import sys
import threading
import time
import tracemalloc

import arviz as az
import numpy as np
import pytest
import saved_draws
import xarray as xr
from conftest import EXPECTED, FILES, SavedFile, write_with_checksum
from saved_draws import SavedDrawsError, read_draws, write_netcdf

ACCEPTED = [name for name in EXPECTED if name != "weighted"]
FITS = [name for name in EXPECTED if "sampler" in EXPECTED[name]]
PRIORS = ["prior", "normal"]
RESAMPLED = ["resampled", "moved", "tuned"]

pytestmark = pytest.mark.filterwarnings("ignore:The variable 'cost/benefit':UserWarning")


def bits(values):
    return hashlib.sha256(np.ascontiguousarray(values, "<f8").tobytes()).hexdigest()


def draws_of(tree):
    return tree["prior" if "prior" in tree else "posterior"]


def assert_same_bits(first, second):
    assert first.identical(second)
    for key, group in first.children.items():
        for name, variable in group.variables.items():
            other = second[key].variables[name]
            # Labels are objects in memory and fixed-width text after a round trip.
            if variable.dtype.kind not in "OU":
                assert variable.dtype == other.dtype
                assert variable.values.tobytes() == other.values.tobytes()


@pytest.mark.parametrize("name", ACCEPTED)
def test_every_value_has_the_bits_that_dotnet_saved(name):
    expected = EXPECTED[name]
    tree = read_draws(FILES / f"{name}.axiotypic")
    groups = {"prior"} if name in PRIORS else {"posterior", "sample_stats"} if name in FITS else {"posterior"}
    if "logLikelihoods" in expected:
        groups.add("log_likelihood")
    assert set(tree.children) == groups
    draws = draws_of(tree)
    sizes = (expected["chains"], expected["draws"])
    if name in RESAMPLED:
        sizes = (sizes[0] * sizes[1],)
    assert [variable.attrs.get("saved_name", key) for key, variable in draws.data_vars.items()] == list(
        expected["variables"]
    )
    for key, variable in draws.data_vars.items():
        saved = expected["variables"][variable.attrs.get("saved_name", key)]
        assert variable.dims[: len(sizes)] == (("sample",) if name in RESAMPLED else ("chain", "draw"))
        assert variable.shape == sizes + (() if variable.ndim == len(sizes) else (saved["length"],))
        assert bits(variable.values) == saved["sha256"]
        assert variable.attrs.get("design_column") == saved["column"]
    assert draws.attrs["seed"] == expected["seed"]


@pytest.mark.parametrize("name", ["scored", "pooled", "limited"])
def test_log_likelihoods_keep_each_bit_and_unit_in_order(name):
    tree = read_draws(FILES / f"{name}.axiotypic")
    group = tree["log_likelihood"]
    expected = EXPECTED[name]["logLikelihoods"]
    assert list(group.data_vars) == list(expected)
    assert group.attrs["training_data"] == "derived"
    for response, scores in expected.items():
        terms = group[response]
        unit = "visits_group" if response == "visits" else "y_row"
        assert terms.dims == ("chain", "draw", unit)
        assert terms[unit].values.tolist() == scores["units"]
        assert terms.dtype == np.float64
        assert bits(terms.values) == scores["sha256"]
        if name == "limited":
            assert terms.attrs["kind"] == "censored"


def test_a_posterior_predictive_plot_and_netcdf_use_the_supplied_rows(tmp_path):
    observed = np.array([0.5, 1.5, 1.0])
    predicted = np.random.default_rng(7).normal(observed, 1, size=(2, 20, 3))
    tree = read_draws(FILES / "scored.axiotypic", posterior_predictive={"y": predicted}, observed_data={"y": observed})
    y = tree["posterior_predictive/y"]
    assert y.dims == tree["log_likelihood/y"].dims
    assert tree["observed_data/y"].dims == ("y_row",)
    assert np.array_equal(y, predicted)
    assert np.array_equal(tree["observed_data/y"], observed)
    observed[:] = 0
    predicted[:] = 0
    assert y.any() and tree["observed_data/y"].any()
    image = tmp_path / "check.png"
    az.plot_ppc_dist(tree, kind="ecdf", num_samples=10).savefig(image)
    assert image.read_bytes().startswith(b"\x89PNG")
    write_netcdf(tree, tmp_path / "check.nc")
    with xr.open_datatree(tmp_path / "check.nc", engine="h5netcdf") as saved:
        assert_same_bits(tree, saved.load())


def test_predictions_use_rows_even_when_the_log_likelihood_holds_group_totals():
    tree = read_draws(
        FILES / "pooled.axiotypic",
        posterior_predictive={"visits": np.ones((2, 50, 4), dtype=int)},
        observed_data={"visits": [1, 2, 0, 3]},
    )
    assert tree["log_likelihood/visits_group"].values.tolist() == [8, -3]
    assert tree["observed_data/visits_row"].values.tolist() == [0, 1, 2, 3]
    assert tree["posterior_predictive/visits"].dims == ("chain", "draw", "visits_row")


def test_response_names_match_across_groups_even_when_renamed(path):
    file = SavedFile("scored")
    file.content["logLikelihoods"][0]["name"] = "draw"
    with pytest.warns(UserWarning, match="draw_3"):
        tree = read_draws(
            file.write(path),
            observed_data={"draw": [1, 2, 3], "draw_2": [0], "draw_3_row": [1, 1]},
            posterior_predictive={
                "draw_2": np.ones((2, 20, 1)),
                "draw": np.ones((2, 20, 3)),
                "draw_3_row": np.ones((2, 20, 2)),
            },
        )
    for group in ("log_likelihood", "posterior_predictive", "observed_data"):
        assert tree[group]["draw_3"].attrs["saved_name"] == "draw"
        assert tree[group]["draw_3"].dims[-1] == "draw_3_row_2"
    assert tree["observed_data/draw_2"].shape == (1,)


@pytest.mark.parametrize(
    ("predictions", "observed", "message"),
    [
        ({"y": np.ones((20, 2, 3))}, None, "shape"),
        ({"y": np.ones((2, 20))}, None, "shape"),
        ({"y": np.ones((2, 20, 1, 3))}, None, "shape"),
        ({"y": np.ones((2, 20, 2))}, None, "rows"),
        ({"other": np.ones((2, 20, 2))}, {"other": [0]}, "rows"),
        ({"y": np.ones((2, 20, 3))}, {"other": [0]}, "names"),
        ({"y": np.ones((2, 20, 3))}, {}, "names"),
        ({}, {"y": [0, 1, 2]}, "names"),
        ({"y": np.full((2, 20, 3), np.nan)}, None, "finite"),
        (None, {"y": [1, 2, np.inf]}, "finite"),
        (None, {"y": np.ma.array([1, 2, 3], mask=[0, 1, 0])}, "finite"),
        (None, {"y": ["a", "b", "c"]}, "finite"),
        (None, {"y": [[1, 2, 3]]}, "shape"),
        (None, {"y": []}, "shape"),
    ],
)
def test_incompatible_response_arrays_are_refused(predictions, observed, message):
    with pytest.raises(ValueError, match=message):
        read_draws(FILES / "scored.axiotypic", posterior_predictive=predictions, observed_data=observed)


def test_omitting_likelihoods_still_checks_response_lengths():
    with pytest.raises(ValueError, match="rows"):
        read_draws(FILES / "scored.axiotypic", observed_data={"y": [1, 2]}, include_log_likelihood=False)
    tree = read_draws(
        FILES / "pooled.axiotypic",
        observed_data={"y": [1, 2, 3], "visits": [1, 2, 3, 4]},
        include_log_likelihood=False,
    )
    assert "log_likelihood" not in tree
    assert tree["observed_data/visits"].shape == (4,)


def test_omitted_likelihoods_still_need_distinct_response_names(path):
    file = SavedFile("pooled")
    file.content["logLikelihoods"][1]["name"] = "y"
    with pytest.raises(SavedDrawsError, match="RepeatedKey"):
        read_draws(file.write(path), include_log_likelihood=False)


@pytest.mark.parametrize("name", ["prior", "resampled"])
def test_only_a_fit_can_take_predictions(name):
    with pytest.raises(ValueError, match="posterior fit"):
        read_draws(FILES / f"{name}.axiotypic", posterior_predictive={"y": np.zeros((1, 60, 1))})


@pytest.mark.parametrize("name", FITS)
def test_the_sampler_records_match(name):
    expected = EXPECTED[name]["sampler"]
    stats = read_draws(FILES / f"{name}.axiotypic")["sample_stats"]
    assert set(stats.data_vars) == set(expected)
    for key, variable in stats.data_vars.items():
        assert variable.dims == ("chain", "draw")
        saved = expected[key]
        assert (bits(variable.values) if isinstance(saved, str) else variable.values.ravel().tolist()) == saved
    if name == "divergent":
        assert stats["diverging"].any()


@pytest.mark.parametrize("name", [name for name in ACCEPTED if name not in RESAMPLED])
def test_the_arviz_summary_has_the_labels_that_dotnet_shows(name):
    tree = read_draws(FILES / f"{name}.axiotypic")
    summary = az.summary(tree, group="prior" if name in PRIORS else "posterior")
    names = [line for variable in EXPECTED[name]["variables"].values() for line in variable["summary"]]
    assert list(summary.index) == [line.replace("/", "_") for line in names]


def test_the_cells_of_a_table_keep_the_names_of_both_groups():
    tree = read_draws(FILES / "table.axiotypic")["posterior"]
    assert tree["both"].dims == ("chain", "draw", "year, size")
    assert tree["year, size"].values.tolist() == [
        "2024, small", "2024, medium", "2024, large", "2025, small", "2025, medium", "2025, large"
    ]
    cells = tree["both"].values.reshape(2, 30, 2, 3)
    assert np.abs(cells.sum(axis=2)).max() < 1e-12
    assert np.abs(cells.sum(axis=3)).max() < 1e-12


def test_three_shares_use_two_coordinates_and_keep_all_three_labels():
    file = SavedFile("shares")
    assert file.arrays["coordinates.0"][1] == [2, 30, 2]
    shares = read_draws(FILES / "shares.axiotypic")["posterior/p"]
    assert shares.dims == ("chain", "draw", "mode")
    assert shares["mode"].values.tolist() == ["sign", "speech", "both"]
    np.testing.assert_allclose(shares.sum("mode"), 1, rtol=0, atol=1e-12)


def test_grouped_shares_need_one_total_per_child(path):
    file = SavedFile("grouped")
    assert file.arrays["coordinates.0"][1] == [2, 30, 4]
    shares = read_draws(FILES / "grouped.axiotypic")["posterior/p"]
    assert shares.shape == (2, 30, 6)
    assert shares["child, mode"].values.tolist() == [
        "A, sign", "A, speech", "A, both", "B, sign", "B, speech", "B, both"
    ]
    np.testing.assert_allclose(shares.values.reshape(2, 30, 2, 3).sum(axis=-1), 1, rtol=0, atol=1e-12)
    # Keep the total across children but change both children's totals.
    values = file.values("values.0")
    values[:6] = [0.25, 0.25, 0.25, 0.5, 0.5, 0.25]
    file.arrays["values.0"][2] = values.tobytes()
    assert_refused(file.write(path), "InvalidValue")


def test_categories_with_keys_have_the_same_labels_as_named_ones():
    shares = read_draws(FILES / "categories.axiotypic")["posterior/p"]
    assert shares["child, stage"].values.tolist() == ["A, 1", "A, 2", "A, 3", "B, 1", "B, 2", "B, 3"]


GROUPS = {
    "format": "axiotypic.design-schema", "version": 1, "intercept": False, "inputs": [], "terms": [], "columns": [],
    "groups": [{"name": "site", "type": "string", "comparer": "ordinal", "keys": ["a", "b"]}],
}  # fmt: skip
CURVE = {"center": 0, "halfWidth": 1, "kernel": "squaredExponential", "holdsCoefficients": True}


# The message shows that this check refuses the file, and not a later one with the same word.
@pytest.mark.parametrize(("name", "index"), [("categories", 0), ("table", 2)])
@pytest.mark.parametrize(("field", "value"), [("curve", CURVE), ("trainingRows", True)])
def test_the_groups_of_a_table_allow_no_curve_and_no_training_rows(path, name, index, field, value):
    file = SavedFile(name)
    file.content["dimensions"][index][field] = value
    assert "groups for a table that it does not allow" in assert_refused(file.write(path), "InvalidValue")


@pytest.mark.parametrize(("name", "index"), [("categories", 0), ("table", 2)])
def test_the_groups_of_a_table_cannot_be_the_columns_of_a_design(path, name, index):
    file = SavedFile(name)
    design = {key: value for key, value in GROUPS.items() if key != "groups"}
    file.content["schemas"].append(design | {"intercept": True, "columns": ["Intercept"]})
    file.content["dimensions"][index]["columnSchema"] = len(file.content["schemas"]) - 1
    assert_refused(file.write(path), "InvalidReference")


@pytest.mark.parametrize("side", ["rowSchema", "columnSchema"])
def test_calculated_coefficients_cannot_have_the_groups_of_a_table(path, side):
    # The coefficients have three names, and the group has three keys, so only the two sources of labels conflict.
    file = SavedFile("standardized")
    file.content["schemas"].append(copy.deepcopy(SavedFile("table").content["schemas"][1]))
    dimension = file.content["dimensions"][file.content["variables"][2]["dimension"]]
    dimension.update({"elementNames": ["a", "b", "c"], side: 1})
    assert "groups of a table" in assert_refused(file.write(path), "InvalidValue")


@pytest.mark.parametrize("version", [4, 5])
def test_a_column_needs_a_dimension_with_groups(path, version):
    file = SavedFile("standardized")
    file.content["version"] = version
    if version < 5:
        del file.arrays[file.content["sampler"].pop("tuning")["inverseMass"]["array"]]
    file.content["variables"][2]["column"] = 0
    assert "has no groups" in assert_refused(file.write(path), "InvalidValue")


def test_the_shares_of_several_groups_cannot_be_groups_themselves(path):
    file = SavedFile("categories")
    dimension = file.content["dimensions"][0]
    groups = file.content["schemas"][0]["groups"][0]
    groups["name"], groups["keys"] = dimension["name"], [1, 2, 3, 4, 5, 6]
    del dimension["elementNames"], dimension["columnSchema"]
    dimension["schema"] = 0
    assert "has groups of its own" in assert_refused(file.write(path), "InvalidValue")


@pytest.mark.parametrize("side", ["rowSchema", "columnSchema"])
def test_an_ordinary_parameter_cannot_have_the_groups_of_a_table(path, side):
    file = SavedFile("limited")
    file.content["schemas"] = [GROUPS | {"groups": [GROUPS["groups"][0] | {"keys": ["a", "b", "c"]}]}]
    file.content["dimensions"][0] |= {"elementNames": ["x", "y", "z"], side: 0}
    assert "has the groups of a table" in assert_refused(file.write(path), "InvalidValue")


def test_three_shares_need_a_valid_total_and_the_right_number_of_coordinates(path):
    file = SavedFile("shares")
    file.arrays["coordinates.0"][1] = [2, 20, 3]
    assert_refused(file.write(path), "DimensionMismatch")
    file = SavedFile("shares")
    values = file.values("values.0")
    values[:3] = 0.25
    file.arrays["values.0"][2] = values.tobytes()
    assert_refused(file.write(path), "InvalidValue")


def test_a_hierarchical_model_shows_its_keys_and_columns():
    posterior = read_draws(FILES / "hierarchical.axiotypic")["posterior"]
    assert posterior["coefficient"].values.tolist() == ["Intercept", "age", "income"]
    assert posterior["school"].values.tolist() == ["C", "A", "B", "D"]
    columns = {name: posterior[f"school.{name}.effect"].attrs["design_column"] for name in ("slope1", "slope2")}
    assert columns == {"slope1": "age", "slope2": "income"}

    # Element 2 of the file is the school B.
    values = SavedFile("hierarchical").values("values.5").reshape(4, 200, 4)
    assert np.array_equal(posterior["school.slope2.effect"].sel(school="B"), values[:, :, 2])


def test_standardized_coefficients_share_the_columns_of_the_design():
    posterior = read_draws(FILES / "standardized.axiotypic")["posterior"]
    beta, z = posterior["beta"], posterior["beta.z"]
    assert beta.dims == z.dims == ("chain", "draw", "coefficient")
    assert posterior["coefficient"].values.tolist() == ["Intercept", "dose", "age"]
    # The intercept has a scale of 5, and the two slopes share one that the model estimates.
    for column, scale in (("Intercept", 5), ("dose", posterior["spread"]), ("age", posterior["spread"])):
        np.testing.assert_allclose(beta.sel(coefficient=column), scale * z.sel(coefficient=column), rtol=1e-14)


def test_only_version_5_has_the_design_of_a_calculation(path):
    file = SavedFile("standardized")
    file.content["version"] = 4
    del file.arrays[file.content["sampler"].pop("tuning")["inverseMass"]["array"]]
    assert "column" in assert_refused(file.write(path), "MissingField")


def test_dimensions_share_a_name_only_with_the_same_labels():
    posterior = read_draws(FILES / "dimensions.axiotypic")["posterior"]
    dimensions = {name: variable.dims[-1] for name, variable in posterior.data_vars.items() if variable.ndim == 3}
    # A variable already has the name item_2, and the sample dimensions have the name draw.
    assert dimensions == {
        "first": "item",
        "second": "item_3",
        "same": "item",
        "third": "item_4",
        "fourth": "item_5",
        "year": "year_2",
        "isNew": "draw_2",
        "curve.z": "input",
        "curve": "input_2",
    }
    labels = {name: posterior[name].values.tolist() for name in dimensions.values()}
    assert labels["item"] == ["a", "b"]
    assert labels["item_3"] == ["b", "a"]
    assert labels["item_4"] == labels["item_5"] == [0, 1]
    assert labels["year_2"] == [2031, -4]
    assert labels["draw_2"] == [True, False]
    assert (len(labels["input"]), len(labels["input_2"])) == (3, 4)


@pytest.mark.parametrize("order", [["item", "item", "item_2"], ["item_2", "item", "item"], ["item", "item_2", "item"]])
def test_a_dimension_named_item_2_in_the_file_keeps_its_name(path, order):
    file = SavedFile("dimensions")
    labels = iter((["a", "b"], ["c", "d"]))
    dimensions = file.content["dimensions"]
    parameters = file.content["parameters"]
    parameters[5]["name"] = "other"
    expected = {}
    for index, name in enumerate(order):
        names = ["x", "y"] if name == "item_2" else next(labels)
        dimensions[parameters[index]["dimension"]].update(name=name, elementNames=names)
        expected[parameters[index]["name"]] = "item_3" if name == "item" and names[0] == "c" else name
    posterior = read_draws(file.write(path))["posterior"]
    assert {name: posterior[name].dims[-1] for name in expected} == expected


@pytest.mark.parametrize(("name", "sample"), [("scored", "chain"), ("scored", "draw"), ("moved", "sample")])
def test_a_dimension_cannot_replace_a_sample_dimension(path, name, sample):
    file = SavedFile(name)
    file.content["dimensions"][1]["name"] = sample
    posterior = read_draws(file.write(path))["posterior"]
    assert posterior["rate"].dims[-1] == f"{sample}_2"
    assert posterior[f"{sample}_2"].values.tolist() == file.content["dimensions"][1]["elementNames"]


def test_training_rows_can_have_element_names(path):
    file = SavedFile("prior")
    file.content["dimensions"][1]["trainingRows"] = True
    file.manifest["trainingData"] = "derived"
    posterior = read_draws(file.write(path))["prior"]
    assert posterior["site"].values.tolist() == file.content["dimensions"][1]["elementNames"]
    assert posterior.attrs["training_data"] == "derived"


@pytest.mark.parametrize(
    ("name", "mark"), [("dimensions", "none"), ("scored", "none"), ("prior", "derived"), ("prior", "rows")]
)
def test_the_training_data_mark_must_match_the_saved_draws(path, name, mark):
    file = SavedFile(name)
    file.manifest["trainingData"] = mark
    assert_refused(file.write(path), "InvalidValue")


def test_a_parameter_that_was_not_kept_contributes_no_training_values(path):
    file = SavedFile("prior")
    file.content["dimensions"][1]["trainingRows"] = True
    del file.content["variables"][2], file.arrays["values.2"], file.arrays["coordinates.2"]
    assert read_draws(file.write(path))["prior"].attrs["training_data"] == "none"


def test_a_parameter_that_was_not_kept_still_needs_a_distinct_name(path):
    file = SavedFile("prior")
    parameters = file.content["parameters"]
    parameters.append(parameters[0])
    assert_refused(file.write(path), "RepeatedKey")


def test_a_name_that_a_tree_cannot_hold_is_replaced_with_a_warning(path):
    file = SavedFile("dimensions")
    parameters = file.content["parameters"]
    assert parameters[8]["name"] == "cost/benefit"
    parameters[5]["name"] = "cost_benefit"
    parameters[0]["name"] = "chain"
    with pytest.warns(UserWarning, match="'cost_benefit_2'"):
        posterior = read_draws(file.write(path))["posterior"]
    assert posterior["cost_benefit"].attrs == {}
    assert posterior["cost_benefit_2"].attrs == {"saved_name": "cost/benefit"}
    assert posterior["chain_2"].attrs == {"saved_name": "chain"}


@pytest.mark.parametrize("name", [".", ".."])
def test_a_name_that_means_a_group_is_replaced(path, tmp_path, name):
    file = SavedFile("prior")
    file.content["parameters"][1]["name"] = name
    file.content["dimensions"][1]["name"] = name
    with pytest.warns(UserWarning, match="has the name '_'"):
        tree = read_draws(file.write(path))
    assert tree["prior/_"].attrs == {"saved_name": name}
    assert tree["prior/rate"].dims[-1] == "__2"
    write_netcdf(tree, tmp_path / "tree.nc")
    with xr.open_datatree(tmp_path / "tree.nc", engine="h5netcdf") as loaded:
        assert_same_bits(tree, loaded.load())


# Each library gives these a meaning, or changes them. ArviZ and xarray compare whole names, and h5netcdf removes its
# text wherever it is. The hyphens and letters around it must not make it again.
SPECIAL_NAMES = [
    "chain",
    "draw",
    "sample",
    "ci_bound",
    "label",
    "summary",
    "__values__",
    ".",
    "..",
    "a/b",
    "/",
    "_nc4_non_coord_",
    "_nc4_non_coord_other",
    "x_nc4_non_coord_y",
    "_nc4_non__nc4_non_coord_coord_other",
    "_nc4_non_coord__nc4_non_coord_other",
    "\x1c",
]
# These need no other name.
PLAIN_NAMES = [
    "_nc4_non_coord",
    "__values",
    "phony_dim_0",
    "_FillValue",
    "CLASS",
    "...",
    " a ",
    "\u00e9",
    "e\u0301",
    "a\nb",
    "1",
]


def assert_every_variable_survives(tree, names, tmp_path):
    """Checks the names in the tree, after netCDF, and in the three functions of ArviZ that rebuild a dataset."""

    def saved_names(dataset):
        return sorted(variable.attrs.get("saved_name", name) for name, variable in dataset.data_vars.items())

    group = draws_of(tree)
    assert saved_names(group) == sorted(names)
    write_netcdf(tree, tmp_path / "tree.nc")
    with xr.open_datatree(tmp_path / "tree.nc", engine="h5netcdf") as loaded:
        assert_same_bits(tree, loaded.load())
    if "chain" in group.dims:
        extracted = az.extract(tree, group=group.name, keep_dataset=True)
        assert saved_names(extracted) == sorted(names)
        for name, variable in group.data_vars.items():
            rows = variable.values.reshape(-1, *variable.shape[2:])
            assert np.array_equal(extracted[name].transpose("sample", ...), rows)
        count = sum(variable[0, 0].size for variable in group.data_vars.values())
        assert len(az.summary(tree, group=group.name)) == count


@pytest.mark.filterwarnings("ignore:The variable:UserWarning")
@pytest.mark.parametrize("source", ["scored", "moved"])
@pytest.mark.parametrize("name", SPECIAL_NAMES + PLAIN_NAMES)
@pytest.mark.parametrize("place", ["variable", "dimension"])
def test_a_special_name_survives(path, tmp_path, source, name, place):
    file = SavedFile(source)
    if place == "variable":
        file.content["parameters"][1]["name"] = name
    else:
        file.content["dimensions"][1]["name"] = name
    names = [item["name"] for item in file.content["parameters"]]
    names += [item["name"] for item in file.content["variables"] if "name" in item]
    tree = read_draws(file.write(path))
    assert_every_variable_survives(tree, names, tmp_path)
    group = draws_of(tree)
    if place == "variable":
        renamed = {
            variable.attrs["saved_name"] for variable in group.data_vars.values() if "saved_name" in variable.attrs
        }
        assert renamed == ({name} if name in SPECIAL_NAMES and name != "\x1c" else set())


@pytest.mark.filterwarnings("ignore:The variable:UserWarning")
@pytest.mark.parametrize("seed", range(15))
def test_random_names_survive(path, tmp_path, seed):
    random = np.random.default_rng(seed)
    pieces = [*SPECIAL_NAMES, *PLAIN_NAMES, "_", "_2", "_3", "nc4", "coord_", "a", "[a]", "sample_2", "_dim_0"]

    def name():
        return "".join(random.choice(pieces, size=random.integers(1, 4)).tolist())

    names = list({name() for _ in range(20)})
    file = SavedFile("prior")
    content = file.content
    labels = [["a", "b"], ["b", "a"], ["c", "d"]]
    content["schemas"] = []
    content["dimensions"] = [{"name": name(), "length": 2, "elementNames": labels[i % 3]} for i in range(10)]
    content["parameters"] = []
    file.arrays = {}
    for position, text in enumerate(names):
        length = 1 + position % 2
        parameter = {"name": text, "length": length, "transform": "identity"}
        if length == 2 and position % 4 == 1:
            parameter["dimension"] = int(random.integers(10))
        content["parameters"].append(parameter)
        file.arrays[f"v{position}"] = ["F64", [1, 60, length], random.normal(size=60 * length).tobytes()]
    content["variables"] = [{"parameter": i, "values": {"array": f"v{i}"}} for i in range(len(names))]
    assert_every_variable_survives(read_draws(file.write(path)), names, tmp_path)


def test_netcdf_refuses_a_saved_name_with_a_null_character(path, tmp_path):
    file = SavedFile("prior")
    file.content["parameters"][1]["name"] = "a\0b"
    with pytest.warns(UserWarning):
        tree = read_draws(file.write(path))
    assert tree["prior/a_b"].attrs == {"saved_name": "a\0b"}
    with pytest.raises(ValueError, match="null character"):
        write_netcdf(tree, tmp_path / "tree.nc")


def test_netcdf_reports_a_name_that_it_lost(tmp_path):
    # read_draws never makes such a tree.
    values = xr.Dataset({"beta": ("x", [1.0]), "_nc4_non_coord_beta": ("x", [2.0])})
    earlier = tmp_path / "tree.nc"
    earlier.write_text("an earlier file")
    with pytest.raises(ValueError, match="did not keep the name"):
        write_netcdf(xr.DataTree.from_dict({"posterior": values}), earlier)
    assert earlier.read_text() == "an earlier file"


def test_repeated_columns_have_different_labels(path, tmp_path):
    file = SavedFile("hierarchical")
    saved = ["age", "age", "age (0)"]
    effects = [item for item in file.content["variables"] if "column" in item]
    for schema in file.content["schemas"]:
        if schema["columns"]:
            schema["columns"] = saved
    tree = read_draws(file.write(path))
    posterior = tree["posterior"]
    # The third column has the label that the first would get.
    labels = ["age (0) (0)", "age (1)", "age (0)"]
    assert posterior["coefficient"].values.tolist() == labels
    assert posterior["coefficient"].attrs == {"saved_labels": saved}
    assert [posterior[item["name"]].attrs["design_column"] for item in effects] == [
        labels[i["column"]] for i in effects
    ]
    assert bits(posterior["beta"].values) == EXPECTED["hierarchical"]["variables"]["beta"]["sha256"]
    summary = az.summary(tree, round_to="none")
    means = [line["mean"] for line in EXPECTED["hierarchical"]["variables"]["beta"]["summary"].values()]
    assert summary.loc[[f"beta[{label}]" for label in labels], "mean"].tolist() == pytest.approx(means, rel=1e-10)
    assert_every_variable_survives(tree, list(EXPECTED["hierarchical"]["variables"]), tmp_path)


def test_a_dimension_of_a_variable_that_was_not_kept_can_be_long(path):
    file = SavedFile("prior")
    file.content["dimensions"].append({"name": "unused", "length": 2**40})
    position = len(file.content["dimensions"]) - 1
    file.content["parameters"].append({"name": "lost", "length": 2**40, "dimension": position, "transform": "identity"})
    assert "unused" not in read_draws(file.write(path))["prior"].dims


def test_special_values_keep_their_bits(path, tmp_path):
    file = SavedFile("prior")
    values = file.values("values.0")
    special = [-0.0, 0.0, 5e-324, -5e-324, 2.2250738585072009e-308, 1.7976931348623157e308, -1.7976931348623157e308]
    values[: len(special)] = special
    file.arrays["values.0"][2] = values.tobytes()
    tree = read_draws(file.write(path))
    assert tree["prior/beta"].values.tobytes() == values.tobytes()
    write_netcdf(tree, tmp_path / "tree.nc")
    with xr.open_datatree(tmp_path / "tree.nc", engine="h5netcdf") as loaded:
        assert_same_bits(tree, loaded.load())


@pytest.mark.parametrize("value", [np.nan, np.inf, -np.inf])
@pytest.mark.parametrize(
    "name", ["values.0", "sampler.logDensity", "sampler.energy", "sampler.meanAcceptance", "logLikelihoods.values.0"]
)
def test_the_format_allows_only_finite_draws(path, name, value):
    file = SavedFile("scored")
    values = file.values(name)
    values[3] = value
    file.arrays[name][2] = values.tobytes()
    assert_refused(file.write(path), "InvalidValue")


def test_group_totals_need_distinct_integer_keys(path):
    file = SavedFile("pooled")
    keys = file.arrays["logLikelihoods.groups.1"]
    keys[2] = np.array([8, 8], dtype="<i4").tobytes()
    assert_refused(file.write(path), "RepeatedKey")
    keys[0] = "U32"
    assert_refused(file.write(path), "InvalidValue")


@pytest.mark.parametrize("name", ACCEPTED)
def test_netcdf_gives_an_equal_tree(name, tmp_path):
    tree = read_draws(FILES / f"{name}.axiotypic")
    path = tmp_path / "tree.nc"
    path.write_text("an earlier file")
    write_netcdf(tree, path)
    assert list(tmp_path.iterdir()) == [path]
    with xr.open_datatree(path, engine="h5netcdf") as loaded:
        assert_same_bits(tree, loaded.load())
        for variable in draws_of(loaded).data_vars.values():
            assert "_FillValue" not in variable.encoding or variable.encoding["_FillValue"] is None


def test_netcdf_refuses_a_label_that_it_would_cut_short(path, tmp_path):
    file = SavedFile("prior")
    file.content["dimensions"][1]["elementNames"] = ["Leeds", "Leeds\0"]
    tree = read_draws(file.write(path))
    assert tree["prior/site"].values.tolist() == ["Leeds", "Leeds\0"]
    earlier = tmp_path / "tree.nc"
    earlier.write_text("an earlier file")
    with pytest.raises(ValueError, match="null character"):
        write_netcdf(tree, earlier)
    assert earlier.read_text() == "an earlier file"


@pytest.mark.parametrize("name", RESAMPLED)
def test_arviz_refuses_r_hat_for_resampled_draws(name):
    tree = read_draws(FILES / f"{name}.axiotypic")
    for diagnostic in (az.summary, az.rhat, az.ess, az.mcse):
        with pytest.raises(ValueError):
            diagnostic(tree)
    for diagnostic in (az.summary, az.rhat):
        with pytest.raises(ValueError):
            diagnostic(tree, sample_dims="sample")
    summary = az.summary(tree, kind="stats", sample_dims="sample", round_to="none")
    expected = EXPECTED[name]["variables"]["beta"]["summary"]
    assert summary.loc["beta[x]", "mean"] == pytest.approx(expected["beta[x]"]["mean"], rel=1e-12)

    # The README warns about this. If ArviZ starts to refuse it, change the README.
    assert np.isfinite(az.ess(tree, sample_dims="sample")["beta"]).all()


@pytest.mark.parametrize("name", FITS)
def test_arviz_and_dotnet_agree_on_the_energy_diagnostic(name):
    # Both add the squared changes and divide by the squared distances from the mean. Set before the first comparison.
    values = az.bfmi(read_draws(FILES / f"{name}.axiotypic"))["energy"].values
    assert values == pytest.approx(EXPECTED[name]["ebfmi"], rel=1e-12)


def test_a_plot_can_be_saved(tmp_path):
    # Without a plotting library, ArviZ makes plots that it can neither show nor save.
    image = tmp_path / "plot.png"
    az.plot_forest(read_draws(FILES / "scored.axiotypic")).savefig(image)
    assert image.read_bytes().startswith(b"\x89PNG")


# Bad files


def assert_refused(path, word):
    with pytest.raises(SavedDrawsError, match=f"^{word}\\. ") as caught:
        read_draws(path)
    return str(caught.value)


def test_weighted_draws_are_refused_with_advice():
    message = assert_refused(FILES / "weighted.axiotypic", "UnsupportedContent")
    assert "call Resample()" in message


@pytest.mark.parametrize(
    ("name", "field", "value"),
    [("prior", "kind", "imported"), ("resampled", "import", {}), ("weighted", "import", {})],
)
def test_draws_that_began_with_an_import_are_refused(path, name, field, value):
    file = SavedFile(name)
    file.content[field] = value
    assert "import from NetMC" in assert_refused(file.write(path), "UnsupportedContent")


def test_every_changed_bit_and_missing_byte_is_found(path):
    data = (FILES / "scored.axiotypic").read_bytes()
    for position in range(0, len(data), 97):
        path.write_bytes(data[:position] + bytes([data[position] ^ 1]) + data[position + 1 :])
        assert_refused(path, "Damaged")
        path.write_bytes(data[:position])
        assert_refused(path, "Damaged")
    path.write_bytes(data + b"\0")
    assert_refused(path, "Damaged")


def test_the_checksum_comes_before_everything_else(path):
    file = SavedFile("weighted")
    file.metadata = {"axiotypic": "9"}
    path.write_bytes(file.body() + bytes(32))
    assert_refused(path, "Damaged")


def test_the_versions_come_before_the_other_fields(path):
    file = SavedFile("weighted")
    file.content["version"] = 6
    del file.content["draws"]
    file.content["unknown"] = 1
    assert "has 6" in assert_refused(file.write(path), "UnknownVersion")
    file.content["format"] = "axiotypic.regression-fit"
    assert "axiotypic.regression-fit" in assert_refused(file.write(path), "UnknownFormat")
    file.metadata = {"axiotypic": "2"}
    assert_refused(file.write(path), "UnknownVersion")
    file.metadata = {}
    assert_refused(file.write(path), "UnknownFormat")


@pytest.mark.parametrize("version", [True, 1.0, 5.0, "1", 0, 6, [1]])
def test_only_the_numbers_1_to_5_are_versions(path, version):
    file = SavedFile("prior")
    file.content["version"] = version
    assert_refused(file.write(path), "UnknownVersion")


# Keep examples written by each version. A newer reader must preserve their values and labels.
@pytest.mark.parametrize("name", ACCEPTED)
def test_a_file_without_the_new_fields_reads_the_same_in_later_versions(path, name):
    file = SavedFile(name)
    newer = {"bounded": 2, "curve": 2, "counts": 3, "normal": 4, "shares": 4, "grouped": 4, "limited": 5, "table": 5}
    newer["categories"] = newer["standardized"] = 5
    first = newer.get(name, 1)
    assert file.content["version"] == first
    for version in range(first, 6):
        file.content["version"] = version
        assert_same_bits(read_draws(FILES / f"{name}.axiotypic"), read_draws(file.write(path)))


def test_the_likelihood_of_a_response_does_not_change_the_tree(path):
    file = SavedFile("counts")
    assert file.content.pop("responses") == [
        {"name": "visits", "distribution": "Poisson", "link": "log", "offset": "logExposure"},
        {"name": "returns", "distribution": "Binomial"},
        {"name": "first"},
    ]
    for version in (1, 2, 3, 4, 5):
        file.content["version"] = version
        assert_same_bits(read_draws(FILES / "counts.axiotypic"), read_draws(file.write(path)))


@pytest.mark.parametrize(("name", "version", "word"), [
    ("counts", 1, "UnknownField"),
    ("counts", 2, "UnknownField"),
    ("prior", 3, "UnknownField"),
    ("prior", 4, "UnknownField"),
    ("prior", 5, "UnknownField"),
    ("resampled", 2, "UnknownField"),
    ("resampled", 3, None),
    ("normal", 4, "UnknownField"),
    ("resampled", 4, None),
    ("resampled", 5, None),
])  # fmt: skip
def test_responses_start_in_version_3_and_never_apply_to_the_prior(path, name, version, word):
    file = SavedFile(name)
    file.content["version"] = version
    file.content["responses"] = [{"name": "y", "distribution": "Normal"}]
    file.write(path)
    if word is None:
        assert_same_bits(read_draws(FILES / f"{name}.axiotypic"), read_draws(path))
    else:
        assert_refused(path, word)


def test_what_warm_up_learned_starts_in_version_5_and_stays_out_of_the_tree(path):
    file = SavedFile("scored")
    file.content["version"] = 4
    file.content["sampler"]["tuning"] = {}
    assert "tuning" in assert_refused(file.write(path), "UnknownField")

    # A file of older draws that a newer library wrote again has version 5 and no such part.
    file = SavedFile("limited")
    del file.content["sampler"]["tuning"], file.arrays["sampler.inverseMass"]
    assert_same_bits(read_draws(FILES / "limited.axiotypic"), read_draws(file.write(path)))


def test_the_marks_of_units_without_trials_start_in_version_5_and_stay_out_of_the_tree(path):
    file = SavedFile("pooled")
    file.content["version"] = 5
    file.content["logLikelihoods"][1]["withoutTrials"] = {"array": "logLikelihoods.withoutTrials.1"}
    file.arrays["logLikelihoods.withoutTrials.1"] = ["U8", [2], bytes([0, 1])]
    assert_same_bits(read_draws(FILES / "pooled.axiotypic"), read_draws(file.write(path)))
    file.content["version"] = 4
    assert "withoutTrials" in assert_refused(file.write(path), "UnknownField")


def test_version_1_has_no_bounds_and_one_transform_for_each_parameter(path):
    file = SavedFile("bounded")
    file.content["version"] = 1
    assert_refused(file.write(path), "UnknownType")
    file.content["parameters"][0]["transform"] = "log"
    assert_refused(file.write(path), "UnknownField")
    del file.content["parameters"][1]["lower"], file.content["parameters"][1]["upper"]
    assert_refused(file.write(path), "UnknownType")


@pytest.mark.parametrize("version", [3, 4])
def test_older_versions_reject_censoring_and_one_sided_bounds(path, version):
    file = SavedFile("scored")
    file.content["version"] = version
    file.content["logLikelihoods"][0]["kind"] = "censored"
    assert_refused(file.write(path), "UnknownType")

    file = SavedFile("limited")
    file.content["version"] = version
    assert_refused(file.write(path), "InvalidValue")  # Mixed block without a design.
    file.content["parameters"][0]["transform"] = "log"
    assert_refused(file.write(path), "UnknownType")


def test_a_single_element_cannot_use_the_transform_for_a_vector_of_proportions(path):
    file = SavedFile("limited")
    file.content["parameters"][0]["transform"][1] = "stickBreaking"
    assert_refused(file.write(path), "UnknownType")


@pytest.mark.parametrize(
    ("element", "key", "limit", "outside"),
    [(0, "lower", 1, 0.9), (1, "upper", -1, -0.9)],
)
def test_each_one_sided_limit_allows_rounding_but_excludes_values_beyond_it(path, element, key, limit, outside):
    file = SavedFile("limited")
    values = file.values("values.0")
    values[element] = limit
    file.arrays["values.0"][2] = values.tobytes()
    read_draws(file.write(path))
    values[element] = outside
    file.arrays["values.0"][2] = values.tobytes()
    assert_refused(file.write(path), "InvalidValue")

    file = SavedFile("limited")
    entry = file.content["parameters"][0]["transform"][element]
    entry.pop(key)
    assert_refused(file.write(path), "MissingField")
    entry[key] = "bad"
    assert_refused(file.write(path), "InvalidValue")
    entry.update(lower=-2, upper=2)
    assert_refused(file.write(path), "InvalidValue")


def test_a_common_one_sided_limit_applies_to_every_draw(path):
    file = SavedFile("limited")
    values = file.values("values.1")
    values[-1] = 0.24
    file.arrays["values.1"][2] = values.tobytes()
    assert_refused(file.write(path), "InvalidValue")


def test_the_attributes_and_the_coefficients_give_the_curve(tmp_path):
    tree = read_draws(FILES / "curve.axiotypic")
    write_netcdf(tree, tmp_path / "curve.nc")
    for posterior in (tree["posterior"], xr.open_datatree(tmp_path / "curve.nc")["posterior"]):
        settings = {"curve_center": 3.25, "curve_half_width": 7.5, "curve_kernel": "squaredExponential"}
        assert {name: item.attrs for name, item in posterior.data_vars.items() if item.attrs} == {
            "trend.coefficients": settings,
            "named": settings,
        }
        assert posterior["wave"].values.tolist() == list("abcdefghij")
        inputs = np.array([0.5, 4, 8])
        angles = np.pi * np.arange(1, 11) * (inputs[:, None] - 3.25 + 7.5) / (2 * 7.5)
        curve = posterior["trend.coefficients"].values @ (np.sin(angles) / np.sqrt(7.5)).T
        assert np.abs(curve - posterior["grid"].values).max() < 1e-12


def test_version_1_has_no_curve(path):
    file = SavedFile("curve")
    file.content["version"] = 1
    assert_refused(file.write(path), "UnknownField")


# The columns are real, between -0.5 and 3, positive, and from 0 to 1.
@pytest.mark.parametrize(
    ("array", "element", "value", "word"),
    [
        ("values.0", 0, -1e9, None),
        ("values.0", 1, -0.5, None),
        ("values.0", 1, 3.0, None),
        ("values.0", 1, -0.51, "InvalidValue"),
        ("values.0", 1, 3.01, "InvalidValue"),
        ("values.0", 2, 1e9, None),
        ("values.0", 2, 0.0, "InvalidValue"),
        ("values.0", 3, 1.0, None),
        ("values.0", 3, 1.01, "InvalidValue"),
        ("values.1", 0, 2.0, None),
        ("values.1", 0, 0.09, "InvalidValue"),
    ],
)
def test_each_column_has_its_own_range(path, array, element, value, word):
    file = SavedFile("bounded")
    values = file.values(array)
    values[element] = value
    file.arrays[array][2] = values.tobytes()
    if word is None:
        read_draws(file.write(path))
    else:
        assert_refused(file.write(path), word)


def header_with(name, field, value):
    def change(header):
        header[name][field] = value

    return change


@pytest.mark.parametrize(
    ("change", "word"),
    [
        (header_with("values.0", "shape", [2**62, 2**62, 4]), "InvalidLayout"),
        (header_with("values.0", "shape", [1, -60, -2]), "InvalidLayout"),
        (header_with("values.0", "shape", [True, 60, 2]), "InvalidLayout"),
        (header_with("values.0", "shape", [1] * 9), "InvalidLayout"),
        (header_with("values.0", "shape", []), "InvalidLayout"),
        (header_with("values.0", "data_offsets", [0, 960]), "InvalidLayout"),
        (header_with("values.0", "data_offsets", [-8, 952]), "InvalidLayout"),
        (header_with("values.0", "data_offsets", "none"), "InvalidLayout"),
        (header_with("values.0", "dtype", "O"), "UnknownType"),
        (header_with("values.0", "dtype", ["F64"]), "UnknownType"),
        (header_with("values.0", "extra", 1), "UnknownField"),
        (lambda header: {**header, "../name": header["values.0"]}, "InvalidLayout"),
        (lambda header: {**header, "extra": header["values.0"]}, "InvalidLayout"),
        (lambda header: dict(reversed(header.items())), "InvalidLayout"),
        (lambda header: json.dumps(header).replace('"values.1"', '"values.0"').encode(), "RepeatedField"),
        (lambda header: b"[]", "InvalidJson"),
        (lambda header: b"\xff\xfe", "InvalidText"),
    ],
)
def test_a_hostile_header_is_refused(path, change, word):
    assert_refused(SavedFile("prior").write(path, change_header=change), word)


def test_arrays_must_be_in_order_of_element_size(path):
    file = SavedFile("resampled")
    name = next(name for name, (dtype, _, _) in file.arrays.items() if dtype == "I32")
    file.arrays = {name: file.arrays.pop(name), **file.arrays}
    assert_refused(file.write(path), "InvalidLayout")


@pytest.mark.parametrize("length", [0, 1, 2**20, 2**63, 2**64 - 1])
def test_a_wrong_header_length_is_refused(path, length):
    write_with_checksum(path, length.to_bytes(8, "little") + SavedFile("prior").body()[8:])
    with pytest.raises(SavedDrawsError):
        read_draws(path)


@pytest.mark.parametrize("body", [b"", b"1234567", bytes(8)])
def test_a_file_that_is_too_short_is_refused(path, body):
    write_with_checksum(path, body)
    with pytest.raises(SavedDrawsError):
        read_draws(path)


@pytest.mark.parametrize(
    ("old", "new", "word"),
    [
        (b'"chains": 1', b'"chains": 1, "chains": 1', "RepeatedField"),
        (b'"moveCount": 0', b'"moveCount": null', "MissingField"),
        (b'"moveCount": 0', b'"moveCount": NaN', "InvalidJson"),
        (b'"moveCount": 0', b'"moveCount": 1e999', "InvalidValue"),
        (b'"moveCount": 0', b'"moveCount": ' + b"9" * 5000, "InvalidValue"),
        (b'"moveCount": 0', b'"moveCount": 0 /* comment */', "InvalidJson"),
        (b'"Leeds"', b'"\\ud800"', "InvalidText"),
        (b'"Leeds"', b'"\xff"', "InvalidText"),
        (b'"draws": 60', b'"draws": 60.0', "InvalidValue"),
        (b'"draws": 60', b'"draws": 61', "DimensionMismatch"),
        # The first is the largest that the format allows. An array for it would take 16 GB of memory.
        (b'"draws": 60', b'"draws": 2147483647', "DimensionMismatch"),
        (b'"draws": 60', b'"draws": 2147483648', "InvalidValue"),
        (b'"chains": 1', b'"chains": true', "InvalidValue"),
    ],
)
def test_a_hostile_manifest_is_refused(path, old, new, word):
    file = SavedFile("prior")
    manifest = json.dumps(file.manifest).encode()
    assert old in manifest
    assert_refused(file.write(path, manifest=manifest.replace(old, new, 1)), word)


def nested(levels, inside=b""):
    """Returns an object with this many levels, counting the object itself."""
    lists = levels - 1
    return b'{"a": ' + b"[" * lists + inside + b"]" * lists + b"}"


# The .NET reader gives the same words for these texts. If too much depth follows a syntax error, it reports the error.
# What json.loads does with deep text depends on the machine.
# MissingField means that the text passed both checks.
@pytest.mark.parametrize(
    ("manifest", "word"),
    [
        (nested(16), "MissingField"),
        (nested(17), "LimitExceeded"),
        (nested(20), "LimitExceeded"),
        (nested(100_000), "LimitExceeded"),
        (b'{"a": ' * 100_000 + b"0" + b"}" * 100_000, "LimitExceeded"),
        # A bracket in a string is not a level, also after an escaped quote or before an escaped backslash.
        (nested(16, b'"[[{{"'), "MissingField"),
        (nested(16, b'"\\"[{"'), "MissingField"),
        (nested(16, b'"[\\\\"'), "MissingField"),
        (nested(16, b'"\\\\", []'), "LimitExceeded"),
        (nested(16, b'"\\"", []'), "LimitExceeded"),
        (nested(2, b'"' + b"[" * 100_000 + b'"'), "MissingField"),
        # Text that is not valid JSON.
        (b"[" * 100_000 + b"]" * 100_000, "InvalidJson"),
        (b"{}" + b"]" * 100_000 + b"[" * 100_000, "InvalidJson"),
        (b'{"a": "' + b'\\"' * 1_000_000, "InvalidJson"),
        (b'{"a": "\\', "InvalidJson"),
        (b"\xef\xbb\xbf{}", "InvalidJson"),
    ],
    ids=lambda value: value[:24].decode("latin-1") if isinstance(value, bytes) else value,
)
def test_the_depth_is_checked_before_the_text_is_parsed(path, manifest, word):
    assert_refused(SavedFile("prior").write(path, manifest=manifest), word)


def test_a_deep_header_is_refused(path):
    assert_refused(SavedFile("prior").write(path, change_header=lambda header: nested(100_000)), "LimitExceeded")


def test_a_parser_that_runs_out_of_stack_gives_the_same_error(monkeypatch):
    def fail(*arguments, **options):
        raise RecursionError

    monkeypatch.setattr(saved_draws.json, "loads", fail)
    assert_refused(FILES / "prior.axiotypic", "LimitExceeded")


def set_field(*keys, value):
    def change(content):
        for key in keys[:-1]:
            content = content[key]
        content[keys[-1]] = value

    return change


def set_keys(kind, keys):
    def change(content):
        content["schemas"][1]["groups"][0].update(type=kind, comparer="default", keys=keys)

    return change


def test_number_keys_never_enter_a_hash_table(monkeypatch):
    # Python does not randomize the hash of a number, so the author of a file can choose keys that collide. A timing
    # test would need a search for such keys.
    def refuse(values):
        pytest.fail("A set holds the keys.")

    monkeypatch.setattr(saved_draws, "set", refuse, raising=False)
    group = {"name": "school", "type": "int64", "comparer": "default", "keys": [2**61, 1, -7]}
    assert len(saved_draws._keys(group, "the group")) == 3
    group["keys"].append(1)
    with pytest.raises(SavedDrawsError, match="RepeatedKey"):
        saved_draws._keys(group, "the group")


def remove_energy(content):
    # The script does not use moveCount, so the reference can go there. Each array must still have one.
    content["moveCount"] = content["sampler"].pop("energy")


def remove_column_in_version_5(content):
    content["version"] = 5
    del content["variables"][3]["column"]


@pytest.mark.parametrize(
    ("name", "change", "word"),
    [
        ("prior", set_field("kind", value="unknown"), "UnknownType"),
        ("prior", set_field("kind", value=["prior"]), "UnknownType"),
        ("prior", set_field("kind", value="posterior"), "MissingField"),
        ("resampled", set_field("kind", value="posterior"), "UnknownField"),
        ("prior", set_field("extra", value=1), "UnknownField"),
        ("prior", lambda content: content.pop("seed"), "MissingField"),
        ("prior", set_field("variables", value=[]), "InvalidReference"),
        ("prior", set_field("variables", 0, "values", value={"array": "values.1"}), "InvalidReference"),
        ("prior", set_field("variables", 0, "parameter", value=99), "InvalidReference"),
        ("prior", set_field("variables", 0, "parameter", value=-1), "InvalidReference"),
        ("prior", set_field("variables", 0, "parameter", value=1), "InvalidValue"),
        ("prior", set_field("dimensions", 1, "length", value=3), "DimensionMismatch"),
        ("prior", set_field("dimensions", 1, "elementNames", value=["a", "a"]), "RepeatedKey"),
        ("prior", set_field("dimensions", 1, "elementNames", value=["a", " "]), "InvalidText"),
        ("prior", set_field("dimensions", 1, "trainingRows", value=False), "InvalidValue"),
        ("hierarchical", set_field("dimensions", 2, "trainingRows", value=True), "InvalidValue"),
        ("hierarchical", set_field("dimensions", 2, "elementNames", value=["a", "b", "c", "d"]), "InvalidValue"),
        ("prior", set_field("dimensions", 1, "name", value=" "), "InvalidText"),
        ("prior", set_field("chains", value=2), "InvalidValue"),
        ("prior", set_field("variables", 3, "name", value="rate"), "RepeatedKey"),
        ("hierarchical", set_field("schemas", 1, "groups", 0, "name", value="class"), "DimensionMismatch"),
        ("prior", set_field("schemas", 0, "version", value=2), "UnknownVersion"),
        ("prior", set_field("schemas", 0, "columns", value=["one"]), "DimensionMismatch"),
        ("prior", set_field("schemas", 0, "columns", 0, value=" "), "InvalidText"),
        ("prior", set_field("parameters", 0, "transform", value="exp"), "UnknownType"),
        ("prior", set_field("parameters", 0, "name", value="scale"), "RepeatedKey"),
        ("prior", set_field("parameters", 0, "lower", value=0), "UnknownField"),
        ("grouped", set_field("parameters", 0, "proportionGroups", value=1), "InvalidReference"),
        ("table", set_field("version", value=4), "UnknownField"),
        ("table", set_field("dimensions", 2, "trainingRows", value=True), "InvalidValue"),
        ("table", lambda content: content["dimensions"][2].pop("elementNames"), "InvalidValue"),
        ("table", set_field("dimensions", 2, "rowSchema", value=1), "DimensionMismatch"),
        ("table", set_field("dimensions", 3, "columnSchema", value=9), "InvalidReference"),
        ("table", set_field("schemas", 0, "groups", 0, "keys", value=[]), "DimensionMismatch"),
        ("table", set_field("schemas", 1, "groups", 0, "keys", value=[]), "DimensionMismatch"),
        ("grouped", set_field("parameters", 0, "transform", value="identity"), "InvalidReference"),
        ("categories", set_field("version", value=4), "UnknownField"),
        ("categories", set_field("dimensions", 0, "rowSchema", value=1), "InvalidValue"),
        ("categories", lambda content: content["dimensions"][0].pop("elementNames"), "InvalidValue"),
        ("categories", set_field("dimensions", 0, "columnSchema", value=9), "InvalidReference"),
        ("categories", set_field("dimensions", 0, "columnSchema", value=1), "DimensionMismatch"),
        ("categories", set_field("schemas", 0, "groups", 0, "keys", value=[1, 2, 3, 4]), "DimensionMismatch"),
        ("categories", set_field("schemas", 0, "groups", 0, "keys", value=[]), "DimensionMismatch"),
        ("standardized", set_field("schemas", 0, "columns", value=["one"]), "DimensionMismatch"),
        ("standardized", set_field("variables", 2, "schema", value=1), "InvalidReference"),
        ("standardized", set_field("variables", 2, "schema", value="0"), "InvalidReference"),
        ("hierarchical", lambda content: content["variables"][3].pop("column"), "MissingField"),
        ("hierarchical", remove_column_in_version_5, "MissingField"),
        ("shares", set_field("version", value=3), "UnknownType"),
        ("shares", set_field("parameters", 0, "length", value=3), "DimensionMismatch"),
        ("shares", set_field("parameters", 0, "lower", value=0), "InvalidValue"),
        ("shares", set_field("parameters", 0, "schema", value=0), "InvalidValue"),
        ("bounded", set_field("parameters", 1, "transform", value="logit"), "InvalidValue"),
        ("bounded", set_field("parameters", 1, "transform", value="other"), "UnknownType"),
        ("bounded", set_field("parameters", 1, "transform", value=["scaledLogit"]), "InvalidValue"),
        ("bounded", lambda content: content["parameters"][1].pop("upper"), "MissingField"),
        ("bounded", set_field("parameters", 1, "upper", value=0.1), "InvalidValue"),
        ("bounded", set_field("parameters", 1, "upper", value="2"), "InvalidValue"),
        ("bounded", set_field("parameters", 1, "upper", value=True), "InvalidValue"),
        ("bounded", set_field("parameters", 1, "upper", value=10**399), "InvalidValue"),
        ("bounded", set_field("parameters", 0, "lower", value=0), "InvalidValue"),
        ("bounded", set_field("parameters", 0, "transform", value=["identity", "log"]), "InvalidValue"),
        ("bounded", set_field("parameters", 0, "transform", value=["log"] * 4), "InvalidValue"),
        ("bounded", set_field("parameters", 0, "transform", value=[]), "InvalidValue"),
        ("bounded", set_field("parameters", 0, "transform", 0, value="other"), "UnknownType"),
        ("bounded", set_field("parameters", 0, "transform", 0, value="scaledLogit"), "MissingField"),
        ("bounded", set_field("parameters", 0, "transform", 1, "extra", value=1), "UnknownField"),
        ("bounded", set_field("parameters", 0, "transform", 1, "transform", value="log"), "InvalidValue"),
        ("bounded", set_field("parameters", 0, "transform", 1, "lower", value=3), "InvalidValue"),
        ("bounded", lambda content: content["parameters"][0]["transform"][1].pop("lower"), "MissingField"),
        ("curve", lambda content: content["dimensions"][1]["curve"].pop("center"), "MissingField"),
        ("curve", lambda content: content["dimensions"][1]["curve"].pop("halfWidth"), "MissingField"),
        ("curve", lambda content: content["dimensions"][1]["curve"].pop("kernel"), "MissingField"),
        ("curve", lambda content: content["dimensions"][1]["curve"].pop("holdsCoefficients"), "MissingField"),
        ("curve", set_field("dimensions", 1, "curve", "order", value=1), "UnknownField"),
        ("curve", set_field("dimensions", 1, "curve", "kernel", value="matern32"), "UnknownType"),
        ("curve", set_field("dimensions", 1, "curve", "center", value="3"), "InvalidValue"),
        ("curve", set_field("dimensions", 1, "curve", "center", value=1e300), "InvalidValue"),
        ("curve", set_field("dimensions", 1, "curve", "halfWidth", value=0), "InvalidValue"),
        ("curve", set_field("dimensions", 1, "curve", "halfWidth", value=-1), "InvalidValue"),
        ("curve", lambda c: c["dimensions"][1]["curve"].update(center=1e308, halfWidth=1e308), "InvalidValue"),
        ("curve", set_field("dimensions", 1, "curve", "holdsCoefficients", value="yes"), "InvalidValue"),
        ("curve", set_field("dimensions", 0, "curve", "holdsCoefficients", value=True), "InvalidValue"),
        ("curve", set_field("dimensions", 1, "curve", value=True), "InvalidValue"),
        ("curve", set_field("dimensions", 1, "trainingRows", value=True), "InvalidValue"),
        ("hierarchical", set_field("schemas", 1, "groups", 0, "keys", value=["C", "A", "B"]), "DimensionMismatch"),
        ("hierarchical", set_field("schemas", 1, "groups", 0, "keys", value=["C", "A", "B", "A"]), "RepeatedKey"),
        ("hierarchical", set_field("schemas", 1, "groups", 0, "keys", value=["C", "A", "B", 1]), "InvalidValue"),
        ("hierarchical", set_keys("int32", [3, -1, 2, -1]), "RepeatedKey"),
        ("hierarchical", set_keys("uint64", [2**64 - 1, 0, 1, 2**64 - 1]), "RepeatedKey"),
        ("hierarchical", set_keys("na_bool", [True, False, True]), "RepeatedKey"),
        ("hierarchical", set_keys("int32", [3, 1, 2]), "DimensionMismatch"),
        ("hierarchical", set_field("schemas", 1, "groups", 0, "type", value="date"), "UnknownType"),
        ("hierarchical", set_field("schemas", 1, "groups", 0, "comparer", value="tr-TR"), "UnsupportedComparer"),
        ("moved", set_field("separateChains", value=False), None),
        ("moved", set_field("separateChains", value=0), "InvalidValue"),
        ("scored", set_field("sampler", "terminations", value=["turning"]), None),
        ("scored", set_field("sampler", "terminations", value=[]), "InvalidValue"),
        ("scored", set_field("sampler", "terminations", value=["turning", "turning"]), "RepeatedKey"),
        ("scored", set_field("sampler", "terminations", value=["os.system"]), "UnknownType"),
        ("scored", set_field("sampler", "method", value="hmc"), "UnknownType"),
        ("scored", set_field("logLikelihoods", 0, "name", value=" "), "InvalidText"),
        ("scored", set_field("logLikelihoods", 0, "distribution", value=""), "InvalidText"),
        ("scored", set_field("logLikelihoods", 0, "kind", value="unknown"), "UnknownType"),
        ("scored", set_field("logLikelihoods", 0, "length", value=2**31 - 1), "DimensionMismatch"),
        ("pooled", set_field("logLikelihoods", 1, "name", value="y"), "RepeatedKey"),
        # An early preview of the library saved no energies.
        ("scored", remove_energy, "MissingField"),
        ("scored", set_field("sampler", "logDensity", value={"array": "values.0"}), "InvalidReference"),
    ],
)
def test_wrong_content_is_refused(path, name, change, word):
    file = SavedFile(name)
    before = copy.deepcopy(file.content)
    change(file.content)
    assert file.content != before
    if word is None:
        read_draws(file.write(path))
    else:
        assert_refused(file.write(path), word)


def set_value(array, value, dtype):
    def change(file):
        values = np.frombuffer(file.arrays[array][2], dtype).copy()
        values[0] = value
        file.arrays[array][2] = values.tobytes()

    return change


def set_sampler(name, value):
    def change(file):
        file.content["sampler"][name] = value

    return change


# The .NET reader refuses each of these with the same word.
WRONG_SAMPLERS = {
    "acceptance below 0": set_value("sampler.meanAcceptance", -1, "<f8"),
    "acceptance above 1": set_value("sampler.meanAcceptance", 1.0000000000000002, "<f8"),
    "depth below 0": set_value("sampler.depth", -1, "<i4"),
    "depth above the maximum": set_value("sampler.depth", 11, "<i4"),
    "no steps": set_value("sampler.leapfrogSteps", 0, "<i4"),
    "energy below its limit": set_value("sampler.energy", -1e9, "<f8"),
    "increase below 0": set_value("sampler.maximumEnergyIncrease", -1e-300, "<f8"),
    "increase that is NaN": set_value("sampler.maximumEnergyIncrease", np.nan, "<f8"),
    "divergence with a small increase": set_value("sampler.termination", 1, "u1"),
    "large increase with no divergence": set_value("sampler.maximumEnergyIncrease", np.inf, "<f8"),
    "increase just above the maximum": set_value("sampler.maximumEnergyIncrease", 1000.0000000000001, "<f8"),
    "termination without a word": set_value("sampler.termination", 3, "u1"),
    "no warmup": set_sampler("warmup", 0),
    "warmup above int32": set_sampler("warmup", 2**31),
    "no depth": set_sampler("maxDepth", 0),
    "maximum depth above 30": set_sampler("maxDepth", 31),
    "adaptMass as a number": set_sampler("adaptMass", 1),
    "target of 0": set_sampler("targetAcceptance", 0),
    "target of 1": set_sampler("targetAcceptance", 1),
    "target as text": set_sampler("targetAcceptance", "0.8"),
    "step size of 0": set_sampler("initialStepSize", 0),
    "half the step size rounds to zero": set_sampler("initialStepSize", 5e-324),
    "step size as true": set_sampler("initialStepSize", True),
    "step size above float64": set_sampler("initialStepSize", 10**350),
    "maximum increase of 0": set_sampler("maxEnergyIncrease", 0),
    "scale of 0": set_value("values.1", 0, "<f8"),
    "rate above 1": set_value("values.2", 1.5, "<f8"),
}


@pytest.mark.parametrize("case", WRONG_SAMPLERS)
def test_values_out_of_range_are_refused(path, case):
    file = SavedFile("scored")
    WRONG_SAMPLERS[case](file)
    assert_refused(file.write(path), "InvalidValue")


@pytest.mark.parametrize(
    "reason, depth, steps, valid",
    [
        ("turning", 0, 1, False),
        ("turning", 1, 1, True),
        ("turning", 2, 2, False),
        ("turning", 2, 3, True),
        ("turning", 2, 4, False),
        ("turning", 2, 5, True),
        ("turning", 2, 7, True),
        ("turning", 2, 9, False),
        ("divergence", 0, 1, True),
        ("divergence", 2, 3, False),
        ("divergence", 2, 4, True),
        ("divergence", 2, 7, True),
        ("divergence", 10, 1024, False),
        ("maximumDepth", 2, 3, False),
        ("maximumDepth", 10, 1, False),
        ("maximumDepth", 10, 1023, True),
    ],
)
def test_steps_agree_with_the_depth_and_reason_for_stopping(path, reason, depth, steps, valid):
    file = SavedFile("scored")
    code = file.content["sampler"]["terminations"].index(reason)
    set_value("sampler.termination", code, "u1")(file)
    set_value("sampler.depth", depth, "<i4")(file)
    set_value("sampler.leapfrogSteps", steps, "<i4")(file)
    if reason == "divergence":
        set_value("sampler.maximumEnergyIncrease", np.inf, "<f8")(file)
    if valid:
        assert read_draws(file.write(path))["sample_stats/n_steps"][0, 0] == steps
    else:
        assert_refused(file.write(path), "InvalidValue")


@pytest.mark.parametrize("name", list(SavedFile("scored").content["sampler"]))
def test_every_sampler_field_is_required(path, name):
    file = SavedFile("scored")
    # Something else must refer to an array that loses its field.
    file.content["moveCount"] = file.content["sampler"].pop(name)
    assert name in assert_refused(file.write(path), "MissingField")


def test_values_at_the_ends_of_their_ranges_are_read(path):
    file = SavedFile("scored")
    lowest = -file.values("sampler.logDensity")[0]
    for change in (
        set_value("sampler.meanAcceptance", 1, "<f8"),
        set_sampler("maxDepth", 30),
        set_value("sampler.depth", 30, "<i4"),
        set_value("sampler.leapfrogSteps", 2**30 - 1, "<i4"),
        set_value("sampler.energy", lowest, "<f8"),
        set_value("sampler.maximumEnergyIncrease", 1000, "<f8"),
        set_value("values.2", 1, "<f8"),
        set_sampler("warmup", 2**31 - 1),
        set_sampler("initialStepSize", 1e-323),
    ):
        change(file)
    assert not read_draws(file.write(path))["sample_stats/diverging"][0, 0]


def test_the_limit_on_the_file_can_change(monkeypatch):
    path = FILES / "prior.axiotypic"
    size = path.stat().st_size
    read_draws(path, max_bytes=size)
    with pytest.raises(SavedDrawsError, match="LimitExceeded"):
        read_draws(path, max_bytes=size - 1)
    for limit in ("MAX_HEADER_BYTES", "MAX_MANIFEST_BYTES", "MAX_ARRAYS"):
        with monkeypatch.context() as context:
            context.setattr(saved_draws, limit, 5)
            assert_refused(path, "LimitExceeded")


def test_many_parameters_can_share_a_long_schema(path):
    # A copy of the labels for each parameter would take more than 1 GB.
    file = SavedFile("prior")
    schemas, parameters = file.content["schemas"], file.content["parameters"]
    schemas.append({**schemas[0], "columns": ["c"] * 100_000})
    for index in range(1000):
        parameters.append(
            {"name": f"lost{index}", "length": 100_000, "schema": len(schemas) - 1, "transform": "identity"}
        )
    file.write(path)
    tracemalloc.start()
    try:
        read_draws(path)
        assert tracemalloc.get_traced_memory()[1] < 100_000_000
    finally:
        tracemalloc.stop()


def test_names_that_clash_do_not_take_long(path):
    # Every name with a slash becomes the same text, and the numbers after it are taken too. Looking through a list of
    # names for each number would take more than a minute.
    count = 2000
    clashing = ["".join(letters) for letters in itertools.islice(itertools.product("/_", repeat=12), count)]
    names = clashing + [f"{'_' * 12}_{number}" for number in range(2, count + 2)]
    file = SavedFile("prior")
    content = file.content
    content.update(chains=1, draws=1, schemas=[], dimensions=[])
    content["parameters"] = [{"name": name, "length": 1, "transform": "identity"} for name in names]
    content["variables"] = [{"parameter": i, "values": {"array": f"v{i}"}} for i in range(len(names))]
    file.arrays = {f"v{i}": ["F64", [1, 1, 1], bytes(8)] for i in range(len(names))}
    file.write(path)
    start = time.process_time()
    with pytest.warns(UserWarning):
        tree = read_draws(path)
    assert time.process_time() - start < 30
    prefix = "_" * 12
    renamed = [prefix, *(f"{prefix}_{number}" for number in range(count + 2, 2 * count + 1))]
    assert list(tree["prior"].data_vars) == renamed + names[count:]


@pytest.mark.skipif(sys.platform == "win32", reason="Windows cannot open a pipe by its number.")
def test_the_limit_applies_to_a_pipe():
    data = (FILES / "prior.axiotypic").read_bytes()

    def read_from_pipe(limit):
        reader, writer = os.pipe()

        def write():
            with open(writer, "wb") as file:
                file.write(data)

        thread = threading.Thread(target=write)
        thread.start()
        try:
            return read_draws(f"/dev/fd/{reader}", max_bytes=limit)
        finally:
            thread.join()
            os.close(reader)

    assert read_from_pipe(len(data)).identical(read_draws(FILES / "prior.axiotypic"))
    with pytest.raises(SavedDrawsError, match="LimitExceeded"):
        read_from_pipe(len(data) - 1)


# The command


def run(*arguments):
    return subprocess.run([sys.executable, "-O", saved_draws.__file__, *arguments], capture_output=True, text=True)


def test_the_command_writes_netcdf(tmp_path):
    result = run(FILES / "scored.axiotypic", "--netcdf", tmp_path / "scored.nc")
    assert (result.returncode, result.stderr) == (0, "")
    assert "'beta' ('chain': 2, 'draw': 20, 'coefficient': 2)" in result.stdout
    with xr.open_datatree(tmp_path / "scored.nc", engine="h5netcdf") as loaded:
        assert_same_bits(read_draws(FILES / "scored.axiotypic"), loaded.load())


def test_log_likelihoods_can_be_left_out_without_changing_the_training_data_mark(tmp_path):
    path = FILES / "scored.axiotypic"
    tree = read_draws(path, include_log_likelihood=False)
    assert set(tree.children) == {"posterior", "sample_stats"}
    assert tree["posterior"].attrs["training_data"] == "derived"
    result = run(path, "--no-log-likelihood", "--netcdf", tmp_path / "draws.nc")
    assert (result.returncode, result.stderr) == (0, "")
    assert "log_likelihood" not in result.stdout
    with xr.open_datatree(tmp_path / "draws.nc", engine="h5netcdf") as loaded:
        assert_same_bits(tree, loaded.load())


def test_the_command_reports_an_error(tmp_path):
    # Python runs with -O here, which removes every assert statement.
    result = run(FILES / "weighted.axiotypic", "--netcdf", tmp_path / "weighted.nc")
    assert result.returncode == 1
    assert result.stderr.startswith("error: UnsupportedContent. ")
    assert not list(tmp_path.iterdir())
    data = (FILES / "scored.axiotypic").read_bytes()
    damaged = tmp_path / "damaged.axiotypic"
    damaged.write_bytes(data[:-40] + bytes([data[-40] ^ 1]) + data[-39:])
    assert run(damaged).stderr.startswith("error: Damaged. ")
    assert run(tmp_path / "missing").returncode == 1


def test_the_command_never_replaces_the_draws(path):
    path.write_bytes((FILES / "scored.axiotypic").read_bytes())
    before = path.read_bytes()
    assert run(path, "--netcdf", path).returncode == 1
    assert path.read_bytes() == before


def test_the_command_prints_names_that_the_output_cannot_encode(path):
    file = SavedFile("prior")
    file.content["parameters"][0]["name"] = "β"
    environment = {**os.environ, "PYTHONIOENCODING": "cp1252"}
    command = [sys.executable, saved_draws.__file__, file.write(path)]
    result = subprocess.run(command, capture_output=True, text=True, env=environment)
    assert (result.returncode, result.stderr) == (0, "")
    assert r"'\u03b2'" in result.stdout
