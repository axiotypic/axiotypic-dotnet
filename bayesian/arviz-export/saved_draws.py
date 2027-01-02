"""Opens a file of draws that Axiotypic.Statistics.Bayesian saved as the DataTree that ArviZ uses.

docs/saved-files.md describes the file. The file is untrusted: every size, position and name is checked before use,
and nothing in it can name a type or run code.
"""

import argparse
import hashlib
import itertools
import json
import math
import os
import re
import sys
import tempfile
import warnings
from collections import Counter
from collections.abc import Mapping
from pathlib import Path
from typing import NamedTuple

import numpy as np
import xarray as xr

# The default limits in docs/saved-files.md.
MAX_FILE_BYTES = 1 << 30
MAX_HEADER_BYTES = 2 << 20
MAX_MANIFEST_BYTES = 16 << 20
MAX_ARRAYS = 4096
MAX_NESTING = 16

READ_BYTES = 1 << 20

# The largest finite float64 has 309 digits. Python has a limit too, but an environment variable can change it.
MAX_DIGITS = 400
MAX_INT32 = (1 << 31) - 1

HASH_BYTES = 32
ELEMENT_BYTES = {
    "BOOL": 1, "U8": 1, "I8": 1, "U16": 2, "I16": 2, "F16": 2,
    "U32": 4, "I32": 4, "F32": 4, "U64": 8, "I64": 8, "F64": 8,
}  # fmt: skip
# The three types that axiotypic.posterior uses.
NUMPY_TYPES = {"F64": np.dtype("<f8"), "I32": np.dtype("<i4"), "U8": np.dtype("u1")}
INTEGER_KEYS = {f"{sign}int{bits}": np.dtype(f"{sign}int{bits}") for sign in ("", "u") for bits in (8, 16, 32, 64)}

COMMON_FIELDS = {
    "format", "version", "kind", "chains", "draws", "seed", "randomStreams", "moveCount", "parameters", "variables",
}  # fmt: skip
# For each kind, the parts that it must have and the parts that it can have.
PARTS = {
    "prior": (set(), set()),
    "posterior": ({"sampler"}, {"logLikelihoods"}),
    "resampled": ({"update", "weightCheck", "resampling", "sources"}, {"sampler", "moves", "rowIds", "separateChains"}),
}
SAMPLER_SETTINGS = {"method", "warmup", "adaptMass", "targetAcceptance", "maxDepth", "maxEnergyIncrease"}
# Names with a meaning in ArviZ or xarray. A variable or dimension with one of them would disappear or cause an error:
# az.extract joins chain and draw into sample, az.summary adds the other three dimensions while it works, and xarray
# reads __values__ from netCDF as a variable without a name.
RESERVED_NAMES = {"chain", "draw", "sample", "ci_bound", "label", "summary", "__values__"}
TERMINATIONS = {"turning", "divergence", "maximumDepth"}


class SavedDrawsError(ValueError):
    """The file is damaged, unknown or not suitable for ArviZ.

    The message starts with a word from the list in docs/saved-files.md.
    """

    def __init__(self, word, message):
        super().__init__(f"{word}. {message}")


def read_draws(
    path, *, max_bytes=MAX_FILE_BYTES, include_log_likelihood=True, posterior_predictive=None, observed_data=None
):
    """Reads a file of saved draws and returns a DataTree with the group ``prior`` or ``posterior``.

    A fit also has ``sample_stats`` and, unless disabled, any saved ``log_likelihood``. For a fit, pass mappings from
    response names to arrays in (chain, draw, row) order for ``posterior_predictive`` and (row,) for ``observed_data``.
    The tree takes a copy of each array. Resampled draws have the one sample dimension ``sample``.

    Raises SavedDrawsError for a damaged or unsupported file and ValueError for incompatible response arrays.
    """
    with open(path, "rb") as file:
        # A pipe does not know its size, so count the bytes too.
        size = os.fstat(file.fileno()).st_size
        data = bytearray()
        while size <= max_bytes and (part := file.read(READ_BYTES)):
            data += part
            size = len(data)
        if size > max_bytes:
            raise SavedDrawsError("LimitExceeded", f"The file has more than {max_bytes} bytes.")
    arrays, manifest = _read_layout(data)
    content, training_data = _read_format(manifest)
    posterior = _Posterior(data, arrays, content, training_data)
    return posterior.tree(include_log_likelihood, posterior_predictive, observed_data)


def write_netcdf(tree, path):
    """Writes the tree as netCDF. A failure leaves any earlier file at the path as it was."""
    path = Path(path)
    for group in tree.children.values():
        for name, variable in group.variables.items():
            texts = [name]
            for value in variable.attrs.values():
                texts.extend(value if isinstance(value, list) else [value])
            if variable.dtype.kind in "OU":
                texts.extend(variable.values.flat)
            if any(isinstance(text, str) and "\0" in text for text in texts):
                raise ValueError(f"netCDF cannot hold the null character in the names or labels of {name!r}.")

    # Without this, xarray declares NaN as the mark for a missing value. The file has no missing values.
    encoding = {
        f"/{key}": {name: {"_FillValue": None} for name in group.variables if group[name].dtype.kind == "f"}
        for key, group in tree.children.items()
    }
    with tempfile.TemporaryDirectory(dir=path.absolute().parent) as directory:
        temporary = Path(directory) / "draws.nc"
        tree.to_netcdf(temporary, engine="h5netcdf", encoding=encoding)
        # The libraries can lose a name without an error. This reads the names and not the draws.
        with xr.open_datatree(temporary, engine="h5netcdf") as saved:
            for key, group in tree.children.items():
                if set(saved[key].variables) != set(group.variables):
                    raise ValueError(f"netCDF did not keep the name of every variable in the group {key!r}.")
        os.replace(temporary, path)


def _read_layout(data):
    """Checks the checksum and the layout. Returns the type, shape and start of each array, and the manifest's bytes."""
    # The hash is always the last 32 bytes, so this check trusts nothing in the file.
    end = len(data) - HASH_BYTES
    if end < 8 or hashlib.sha256(memoryview(data)[:end]).digest() != data[end:]:
        raise SavedDrawsError(
            "Damaged",
            "The checksum does not match. The file has changed since it was saved, or Axiotypic did not save it.",
        )

    length = int.from_bytes(data[:8], "little")
    if length > MAX_HEADER_BYTES:
        raise SavedDrawsError("LimitExceeded", f"The header has more than {MAX_HEADER_BYTES} bytes.")
    start = 8 + length
    if start > end or length % 8 != 0:
        raise SavedDrawsError("InvalidLayout", "The length of the header is wrong.")
    header = _parse(data[8:start], "header")
    layout = header.pop("__metadata__", None)
    if not isinstance(layout, dict) or "axiotypic" not in layout:
        raise SavedDrawsError("UnknownFormat", "The header does not say that Axiotypic saved this file.")
    if layout != {"axiotypic": "1"}:
        raise SavedDrawsError("UnknownVersion", "This script reads version 1 of the file layout.")
    if len(header) > MAX_ARRAYS:
        raise SavedDrawsError("LimitExceeded", f"The file has more than {MAX_ARRAYS} arrays.")

    arrays = {}
    position = 0
    for name, entry in header.items():
        if not re.fullmatch(r"[A-Za-z0-9._-]{1,200}", name):
            raise SavedDrawsError("InvalidLayout", f"The name of array {len(arrays)} is not allowed.")
        _fields(entry, f"array {name}", {"dtype", "shape", "data_offsets"})
        dtype, shape, offsets = entry["dtype"], entry["shape"], entry["data_offsets"]
        if not isinstance(dtype, str) or dtype not in ELEMENT_BYTES:
            raise SavedDrawsError("UnknownType", f"The type of array {name} is unknown.")
        if not isinstance(shape, list) or not 1 <= len(shape) <= 8 or not all(_is_integer(size, 1) for size in shape):
            raise SavedDrawsError("InvalidLayout", f"The shape of array {name} is wrong.")
        # Python integers do not overflow.
        stop = position + math.prod(shape) * ELEMENT_BYTES[dtype]
        if not isinstance(offsets, list) or not all(map(_is_integer, offsets)) or offsets != [position, stop]:
            raise SavedDrawsError("InvalidLayout", f"The position of array {name} is wrong.")
        arrays[name] = (dtype, tuple(shape), start + position)
        position = stop
    if start + position != len(data):
        raise SavedDrawsError("InvalidLayout", "The arrays do not fill the file.")

    names = list(arrays)
    if len(names) < 2 or names[0] != "manifest" or names[-1] != "sha256":
        raise SavedDrawsError("InvalidLayout", "The first array must be the manifest and the last one the checksum.")
    # The order by size starts after the manifest.
    sizes = [ELEMENT_BYTES[arrays[name][0]] for name in names[1:]]
    if any(size > previous for previous, size in itertools.pairwise(sizes)):
        raise SavedDrawsError("InvalidLayout", "Arrays with larger elements must come first.")
    dtype, shape, first = arrays.pop("manifest")
    if dtype != "U8" or len(shape) != 1 or shape[0] % 8 != 0 or arrays.pop("sha256")[:2] != ("U8", (HASH_BYTES,)):
        raise SavedDrawsError("InvalidLayout", "The manifest or the checksum has a wrong type or size.")
    if shape[0] > MAX_MANIFEST_BYTES:
        raise SavedDrawsError("LimitExceeded", f"The manifest has more than {MAX_MANIFEST_BYTES} bytes.")
    return arrays, data[first : first + shape[0]]


def _read_format(manifest):
    """Parses the manifest, and checks the name and the version of the format before any other field of the content."""
    manifest = _parse(manifest, "manifest")
    _fields(manifest, "the manifest", {"trainingData", "content"})
    content = manifest["content"]
    version = _check_format(content, "axiotypic.posterior", newest=5)
    if manifest["trainingData"] not in ("none", "derived", "rows"):
        raise SavedDrawsError("UnknownType", "The value of trainingData is unknown.")
    kind = content.get("kind")
    # Look for an import first. The advice for weighted draws would lead to another file that this script refuses.
    if kind == "imported" or "import" in content:
        raise SavedDrawsError(
            "UnsupportedContent",
            "This script does not read draws that began with an import from NetMC.",
        )
    if kind == "updated":
        raise SavedDrawsError(
            "UnsupportedContent",
            "These draws have weights, and ArviZ would ignore them, so every summary would be wrong. "
            "In .NET, call Resample() on the draws, save the result and open that file.",
        )
    if not isinstance(kind, str) or kind not in PARTS:
        raise SavedDrawsError("UnknownType", "The kind of draws is unknown.")
    required, optional = PARTS[kind]
    # The likelihood of each response, which the tree leaves out. Draws from the prior do not depend on it.
    added = {"responses"} if version >= 3 and kind != "prior" else set()
    _fields(content, "content", COMMON_FIELDS | required, {"schemas", "dimensions"} | optional | added)
    return content, manifest["trainingData"]


def _check_format(value, name, newest=1):
    """Checks the name and the version, and returns the version."""
    if not isinstance(value, dict) or value.get("format") != name:
        saved = value.get("format") if isinstance(value, dict) else None
        raise SavedDrawsError("UnknownFormat", f"Expected the format {name}, and the file has {_shorten(saved)}.")
    if not _is_integer(value.get("version")) or not 1 <= value["version"] <= newest:
        saved = _shorten(value.get("version"))
        known = "version 1" if newest == 1 else f"versions 1 to {newest}"
        raise SavedDrawsError("UnknownVersion", f"This script reads {known} of {name}, and the file has {saved}.")
    return value["version"]


class _Labels(NamedTuple):
    values: np.ndarray
    # The labels in the file, if two of them are equal and the values are therefore different.
    saved: list | None
    # Equal for equal labels. The kind keeps the text "1" apart from the number 1.
    identity: tuple


class _Dimension(NamedTuple):
    name: str
    length: int
    # None stands for the positions 0, 1 and so on. The length is not yet checked against an array, so do not make them.
    labels: np.ndarray | None
    saved_labels: list | None
    # Variables whose dimensions have equal identities share one dimension in the tree.
    identity: tuple
    # What a variable with this dimension needs as attributes, if it has the coefficients of a curve.
    curve: dict | None = None


class _Range(NamedTuple):
    """The transform of a value and its limits. A one-sided range has one infinite end."""

    transform: str
    lower: float | None = None
    upper: float | None = None


IDENTITY = _Range("identity")


def _range(transform, bounds, version, where):
    if transform == "scaledLogit" and version >= 2:
        for key in ("lower", "upper"):
            if key not in bounds:
                raise SavedDrawsError("MissingField", f"{where} has no {key}.")
        lower, upper = (_number(bounds[key], where) for key in ("lower", "upper"))
        if not lower < upper:
            raise SavedDrawsError("InvalidValue", f"The upper bound of {where} is not above the lower one.")
        return _Range(transform, lower, upper)
    if version >= 5 and transform in ("lowerLog", "upperLog"):
        key = "lower" if transform == "lowerLog" else "upper"
        if bounds.keys() - {key}:
            raise SavedDrawsError("InvalidValue", f"The transform {transform} of {where} takes only {key}.")
        if key not in bounds:
            raise SavedDrawsError("MissingField", f"{where} has no {key}.")
        limit = _number(bounds[key], where)
        return _Range(transform, limit, math.inf) if key == "lower" else _Range(transform, -math.inf, limit)
    if transform not in ("identity", "log", "logit") and not (version >= 4 and transform == "stickBreaking"):
        raise SavedDrawsError("UnknownType", f"The transform of {where} is unknown.")
    if bounds:
        raise SavedDrawsError("InvalidValue", f"The transform {transform} of {where} takes no bounds.")
    return _Range(transform, 0, 1) if transform in ("logit", "stickBreaking") else _Range(transform)


def _curve(item, where):
    """Returns the settings of an approximate curve, or None if the values are not its coefficients."""
    where = f"The curve of {where}"
    _fields(item, where, {"center", "halfWidth", "kernel", "holdsCoefficients"}, set())
    center, half_width = (_number(item[key], where) for key in ("center", "halfWidth"))
    if not -math.inf < center - half_width < center < center + half_width < math.inf:
        raise SavedDrawsError("InvalidValue", f"{where} has no interval on both sides of its center.")
    if item["kernel"] != "squaredExponential":
        raise SavedDrawsError("UnknownType", f"{where} has an unknown kernel.")
    if not isinstance(item["holdsCoefficients"], bool):
        raise SavedDrawsError("InvalidValue", f"{where} does not say with true or false whether it holds coefficients.")
    if not item["holdsCoefficients"]:
        return None
    return {"curve_center": center, "curve_half_width": half_width, "curve_kernel": item["kernel"]}


class _Posterior:
    """The content of an axiotypic.posterior file, after the check of its format and version."""

    def __init__(self, data, arrays, content, training_data):
        self._data = data
        self._arrays = arrays
        self._content = content
        self._kind = content["kind"]
        self._chains = _integer(content["chains"], "chains", 1, MAX_INT32)
        self._draws = _integer(content["draws"], "draws", 1, MAX_INT32)
        if self._kind == "prior" and self._chains != 1:
            raise SavedDrawsError("InvalidValue", "Draws from the prior have one chain.")
        if self._kind == "resampled":
            # The draws of a chain are in no order, so ArviZ would give a wrong effective sample size. It gives an error
            # if there is no chain dimension. This also leaves out R-hat for a file with separateChains.
            if not isinstance(content.get("separateChains", False), bool):
                raise SavedDrawsError("InvalidValue", "separateChains is not true or false.")
            self._sample = {"sample": self._chains * self._draws}
        else:
            self._sample = {"chain": self._chains, "draw": self._draws}
        self._check_references()
        self._schemas = [self._schema(item, i) for i, item in enumerate(_items(content, "schemas"))]
        self._dimensions = [self._dimension(item, i) for i, item in enumerate(_items(content, "dimensions"))]
        self._attributes = {
            "inference_library": "Axiotypic.Statistics.Bayesian",
            "kind": self._kind,
            # As text, because a seed can be too large for a signed integer.
            "seed": str(_integer(content["seed"], "seed")),
            "training_data": training_data,
        }

    def tree(self, include_log_likelihood, posterior_predictive, observed_data):
        groups = {"prior" if self._kind == "prior" else "posterior": self._variables()}
        if self._kind == "posterior":
            groups["sample_stats"] = self._sample_stats()
            groups.update(self._responses(include_log_likelihood, posterior_predictive, observed_data))
        elif posterior_predictive is not None or observed_data is not None:
            raise ValueError("Predictions and observed values need a posterior fit.")
        return xr.DataTree.from_dict(groups)

    def _log_likelihoods(self, include, row_counts):
        likelihoods = {}
        seen = set()
        kinds = ("probability", "density", "censored") if self._content["version"] >= 5 else ("probability", "density")
        for index, item in enumerate(_items(self._content, "logLikelihoods")):
            where = f"logLikelihoods[{index}]"
            # ArviZ counts every unit in a standard error, so the tree leaves out the marks of units without trials.
            added = {"withoutTrials"} if self._content["version"] >= 5 else set()
            _fields(item, where, {"name", "distribution", "kind", "length", "values"}, {"groups"} | added)
            name = _text(item["name"], where)
            if name in seen:
                raise SavedDrawsError("RepeatedKey", "Two log likelihoods have the same name.")
            seen.add(name)
            distribution = _text(item["distribution"], where)
            if item["kind"] not in kinds:
                raise SavedDrawsError("UnknownType", f"The kind of likelihood in {where} is unknown.")
            length = _integer(item["length"], where, 1, MAX_INT32)
            # Omitting a likelihood should not let incompatible observations through. Group totals have their
            # own units, so their length says nothing about the number of rows.
            if "groups" not in item and name in row_counts and row_counts[name] != length:
                raise ValueError(f"The numbers of rows for response {name!r} do not match.")
            if not include:
                continue
            values = self._finite(item["values"], (self._chains, self._draws, length), where)
            keys = None
            if "groups" in item:
                keys = self._array(item["groups"], "I32", (length,), f"{where}.groups")
                if np.unique(keys).size != length:
                    raise SavedDrawsError("RepeatedKey", f"{where} repeats a group key.")
            likelihoods[name] = (values, keys, {"distribution": distribution, "kind": item["kind"]})
        return likelihoods

    def _responses(self, include_log_likelihood, posterior_predictive, observed_data):
        predictions = _response_arrays(posterior_predictive, "posterior_predictive", (self._chains, self._draws))
        observed = _response_arrays(observed_data, "observed_data", ())
        if posterior_predictive is not None and observed_data is not None and predictions.keys() != observed.keys():
            raise ValueError("Predictions and observed values must have the same response names.")
        row_counts = {name: values.shape[-1] for name, values in (predictions or observed).items()}
        likelihoods = self._log_likelihoods(include_log_likelihood, row_counts)

        # ArviZ matches responses by name across groups. Reserve all names before choosing any dimension names.
        names = dict.fromkeys([*likelihoods, *predictions, *observed])
        if not names:
            return {}
        taken = set(RESERVED_NAMES)
        suffixes = {}
        renamed = {name: _free_name(name, taken, names, suffixes) for name in names}
        data = {"log_likelihood": {}, "posterior_predictive": {}, "observed_data": {}}
        coordinates = self._sample_coordinates()
        for name, new_name in renamed.items():
            attributes = {}
            if name != new_name:
                attributes["saved_name"] = name
                warnings.warn(f"The response {name!r} has the name {new_name!r} in the tree.", stacklevel=4)

            row = _free_name(f"{new_name}_row", taken, (), suffixes)
            # Group totals and observations for the same response have different units.
            if name in likelihoods:
                values, keys, metadata = likelihoods[name]
                unit = row
                if keys is not None:
                    unit = _free_name(f"{new_name}_group", taken, (), suffixes)
                    coordinates[unit] = keys
                else:
                    coordinates[row] = np.arange(values.shape[-1])
                data["log_likelihood"][new_name] = (("chain", "draw", unit), values, attributes | metadata)
            for group, arrays in (("posterior_predictive", predictions), ("observed_data", observed)):
                if name in arrays:
                    values = arrays[name]
                    if row not in coordinates:
                        coordinates[row] = np.arange(values.shape[-1])
                    elif len(coordinates[row]) != values.shape[-1]:
                        raise ValueError(f"The numbers of rows for response {name!r} do not match.")
                    axes = ("chain", "draw", row) if group == "posterior_predictive" else (row,)
                    data[group][new_name] = (axes, values, attributes)

        groups = {}
        for group, variables in data.items():
            if variables:
                coords = {axis: coordinates[axis] for axes, _, _ in variables.values() for axis in axes}
                groups[group] = xr.Dataset(variables, coords, self._attributes)
        return groups

    def _variables(self):
        parameters = [self._parameter(item, i) for i, item in enumerate(_items(self._content, "parameters"))]
        variables = [self._variable(item, i, parameters) for i, item in enumerate(_items(self._content, "variables"))]
        if not variables:
            raise SavedDrawsError("InvalidValue", "The file has no variables.")
        names = {variable["name"] for variable in variables}
        if len(names) != len(variables):
            raise SavedDrawsError("RepeatedKey", "Two variables have the same name.")
        # A parameter keeps its name even when the caller left its values out.
        parameter_names = {parameter["name"] for parameter in parameters}
        if len(parameter_names) != len(parameters):
            raise SavedDrawsError("RepeatedKey", "Two parameters have the same name.")
        calculations = {variable["name"] for variable in variables if variable["calculated"]}
        if calculations & parameter_names:
            raise SavedDrawsError("RepeatedKey", "A parameter and a calculation have the same name.")
        self._check_training_data()

        # A dataset has one list of names for its variables and its dimensions. Name the variables first.
        taken = set(RESERVED_NAMES)
        suffixes = {}
        for variable in variables:
            variable["new_name"] = _free_name(variable["name"], taken, names, suffixes)
            if variable["new_name"] != variable["name"]:
                message = f"The variable {variable['name']!r} has the name {variable['new_name']!r} in the tree."
                warnings.warn(message, stacklevel=4)

        reserved = {variable["dimension"].name for variable in variables if variable["dimension"]}
        suffixes.clear()  # The reserved names have changed.
        dimensions = {}
        coordinates = self._sample_coordinates()
        data = {}
        for variable in variables:
            axes = tuple(self._sample)
            shape = tuple(self._sample.values())
            if variable["dimension"]:
                name, length, labels, saved_labels, identity, curve = variable["dimension"]
                if identity not in dimensions:
                    new_name = dimensions[identity] = _free_name(name, taken, reserved, suffixes)
                    values = np.arange(length) if labels is None else labels
                    attributes = {} if saved_labels is None else {"saved_labels": saved_labels}
                    coordinates[new_name] = (new_name, values, attributes)
                axes += (dimensions[identity],)
                shape += (length,)
            attributes = dict(curve or {}) if variable["dimension"] else {}
            if variable["new_name"] != variable["name"]:
                attributes["saved_name"] = variable["name"]
            if variable["column"] is not None:
                attributes["design_column"] = variable["column"]
            data[variable["new_name"]] = (axes, variable["values"].reshape(shape), attributes)
        return xr.Dataset(data, coordinates, self._attributes)

    def _check_training_data(self):
        """Checks the file's mark after validating the references. Only retained values count."""

        def has_training_rows(variable):
            if "parameter" in variable:
                variable = self._content["parameters"][variable["parameter"]]
            return "dimension" in variable and "trainingRows" in self._content["dimensions"][variable["dimension"]]

        derived = _items(self._content, "logLikelihoods") or any(map(has_training_rows, self._content["variables"]))
        if self._attributes["training_data"] != ("derived" if derived else "none"):
            raise SavedDrawsError("InvalidValue", "The trainingData field does not match the saved draws.")

    def _parameter(self, item, index):
        where = f"parameters[{index}]"
        # Version 1 has no bounds, and one transform for each parameter.
        added = {"lower", "upper"} if self._content["version"] >= 2 else set()
        if self._content["version"] >= 4:
            added.add("proportionGroups")
        _fields(item, where, {"name", "length", "transform"}, {"dimension", "schema"} | added)
        ranges = self._ranges(item, where)
        splits = item["transform"] == "stickBreaking"
        if splits and ("dimension" not in item or "schema" in item):
            raise SavedDrawsError("InvalidValue", f"{where} needs a dimension of proportions without a design.")
        sets = 1 if splits else 0
        if "proportionGroups" in item:
            keys = _at(self._schemas, item["proportionGroups"], where)["keys"]
            if not splits or keys is None or len(keys.values) == 0:
                raise SavedDrawsError("InvalidReference", f"{where} needs a group schema for proportions.")
            sets = len(keys.values)
        dimension = self._dimension_of(item, where, extra=sets)
        if splits and item["length"] % sets != 0:
            raise SavedDrawsError("DimensionMismatch", f"{where} needs the same number of shares in each group.")
        # Only a calculation can be a table. The shares of several groups can have groups of columns, their categories.
        table = self._content["dimensions"][item["dimension"]] if "dimension" in item else {}
        if "rowSchema" in table or ("columnSchema" in table and "proportionGroups" not in item):
            raise SavedDrawsError("InvalidValue", f"The dimension of {where} has the groups of a table.")
        if "schema" in table and "proportionGroups" in item:
            raise SavedDrawsError("InvalidValue", f"The dimension of {where} has groups of its own.")
        columns = self._schemas[table["columnSchema"]]["keys"].values if "columnSchema" in table else None
        if columns is not None and len(columns) * sets != table["length"]:
            raise SavedDrawsError("DimensionMismatch", f"The groups of {where} do not match its shares.")
        # A model calculates the coefficients of a curve, and never samples them.
        if dimension and dimension.curve:
            raise SavedDrawsError("InvalidValue", f"The dimension of {where} holds the coefficients of a curve.")
        if "schema" in item:
            dimension = self._columns(item, dimension, where)
        return {"name": _text(item["name"], where), "dimension": dimension, "length": item["length"],
                "column": None, "ranges": ranges, "calculated": False}  # fmt: skip

    def _columns(self, item, dimension, where):
        """Returns the dimension of coefficients, with the columns of their design as its labels."""
        labels = _at(self._schemas, item["schema"], where)["labels"]
        if len(labels.values) != item["length"]:
            raise SavedDrawsError("DimensionMismatch", f"{where} and its schema have different lengths.")
        return _labeled(dimension.name if dimension else "coefficient", labels)

    def _ranges(self, item, where):
        """Returns the range of each element, or one range for all of them."""
        version = self._content["version"]
        transform = item["transform"]
        bounds = {key: item[key] for key in ("lower", "upper") if key in item}
        if version < 2 or not isinstance(transform, list):
            return [_range(transform, bounds, version, where)]
        if (version < 5 and "schema" not in item) or not transform or len(transform) != item["length"]:
            raise SavedDrawsError("InvalidValue", f"{where} needs one transform for each element.")
        if bounds:
            raise SavedDrawsError("InvalidValue", f"The bounds of {where} belong to its elements.")
        ranges = []
        for element in transform:
            if isinstance(element, dict):
                _fields(element, where, {"transform"}, {"lower", "upper"})
                limits = {key: element[key] for key in ("lower", "upper") if key in element}
                interval = _range(element["transform"], limits, version, where)
                if not limits:
                    raise SavedDrawsError("InvalidValue", f"Use a name for a transform without bounds in {where}.")
                ranges.append(interval)
            else:
                ranges.append(_range(element, {}, version, where))
        if any(item.transform == "stickBreaking" for item in ranges):
            raise SavedDrawsError("UnknownType", f"The proportions of {where} need one transform for the whole vector.")
        if all(item == ranges[0] for item in ranges):
            raise SavedDrawsError("InvalidValue", f"Use one transform for all elements of {where}.")
        return ranges

    def _variable(self, item, index, parameters):
        where = f"variables[{index}]"
        if isinstance(item, dict) and "parameter" in item:
            _fields(item, where, {"parameter", "values"}, {"coordinates"})
            variable = dict(_at(parameters, item["parameter"], where))
            if ("coordinates" in item) != (variable["ranges"] != [IDENTITY]):
                raise SavedDrawsError("InvalidValue", f"{where} and its transform disagree on coordinates.")
        else:
            _fields(item, where, {"name", "length", "values"}, {"dimension", "schema", "column"})
            variable = {"name": _text(item["name"], where), "dimension": self._dimension_of(item, where),
                        "length": item["length"], "column": None, "ranges": [IDENTITY],
                        "calculated": True}  # fmt: skip
            # From version 5, a calculation without groups can have one value for each column of a design.
            table = self._content["dimensions"][item["dimension"]] if "dimension" in item else {}
            if self._content["version"] >= 5 and "schema" in item and "column" not in item and "schema" not in table:
                if {"rowSchema", "columnSchema"} & table.keys():
                    raise SavedDrawsError("InvalidValue", f"{where} has a design and the groups of a table.")
                variable["dimension"] = self._columns(item, variable["dimension"], where)
            elif ("schema" in item) != ("column" in item):
                raise SavedDrawsError("MissingField", f"{where} needs both a schema and a column, or neither.")
            elif "schema" in item:
                if "schema" not in table:
                    raise SavedDrawsError("InvalidValue", f"{where} has a column, but its dimension has no groups.")
                columns = _at(self._schemas, item["schema"], where)["labels"].values
                variable["column"] = _at(columns, item["column"], where)
        shape = (self._chains, self._draws, variable["length"])
        if variable["ranges"][0].transform == "stickBreaking":
            self._finite(item["coordinates"], shape, where)
            shape = (self._chains, self._draws, variable["dimension"].length)
        values = variable["values"] = self._finite(item["values"], shape, where)
        for column, (transform, lower, upper) in enumerate(variable["ranges"]):
            part = values if len(variable["ranges"]) == 1 else values[..., column]
            if transform == "log":
                _require(part > 0, where, "numbers above 0")
            elif transform != "identity":
                _require((part >= lower) & (part <= upper), where, f"numbers from {lower} to {upper}")
            if transform == "stickBreaking":
                # Each group reports one more share than it has coordinates.
                sets = part.shape[-1] - variable["length"]
                totals = part.reshape(self._chains, self._draws, sets, -1).sum(axis=-1)
                _require(np.abs(totals - 1) <= 1e-12, where, "proportions that sum to one in each group")
        return variable

    def _dimension_of(self, item, where, extra=0):
        """Returns the dimension of an item, or None for a single value."""
        length = _integer(item["length"], where, 1) + extra
        if "dimension" in item:
            dimension = _at(self._dimensions, item["dimension"], where)
            if dimension.length != length:
                raise SavedDrawsError("DimensionMismatch", f"{where} and its dimension have different lengths.")
            return dimension
        if length == 1:
            return None
        # The name that ArviZ gives to a dimension without one.
        return _Dimension(f"{_text(item['name'], where)}_dim_0", length, None, None, (where,))

    def _dimension(self, item, index):
        where = f"dimensions[{index}]"
        # Version 1 has no approximate curves.
        added = {"curve"} if self._content["version"] >= 2 else set()
        if self._content["version"] >= 5:
            added |= {"rowSchema", "columnSchema"}
        _fields(item, where, {"name", "length"}, {"schema", "elementNames", "trainingRows"} | added)
        name = _text(item["name"], where)
        length = _integer(item["length"], where, 1)
        if item.get("trainingRows", True) is not True:
            raise SavedDrawsError("InvalidValue", f"trainingRows in {where} can only be true.")
        # The rows of a curve can have names, but the elements of groups already have their keys.
        if "schema" in item and {"elementNames", "trainingRows"} & item.keys():
            raise SavedDrawsError("InvalidValue", f"{where} has groups and something else that describes its elements.")
        if "curve" in item and {"schema", "trainingRows"} & item.keys():
            raise SavedDrawsError("InvalidValue", f"{where} has a curve, and groups or training rows.")
        sides = [item[side] for side in ("rowSchema", "columnSchema") if side in item]
        if sides and ("elementNames" not in item or {"curve", "trainingRows"} & item.keys()):
            raise SavedDrawsError("InvalidValue", f"{where} has groups for a table that it does not allow.")
        curve = _curve(item["curve"], where) if "curve" in item else None
        if "schema" in item:
            labels = _at(self._schemas, item["schema"], where)["keys"]
            if labels is None:
                raise SavedDrawsError("InvalidReference", f"The schema of {where} has no groups.")
            if self._schemas[item["schema"]]["group"] != name:
                raise SavedDrawsError("DimensionMismatch", f"{where} and its groups have different names.")
        elif "elementNames" in item:
            names = item["elementNames"]
            if not isinstance(names, list):
                raise SavedDrawsError("InvalidValue", f"The element names of {where} are not a list of text.")
            for text in names:
                _text(text, where)
            if len(set(names)) != len(names):
                raise SavedDrawsError("RepeatedKey", f"{where} repeats an element name.")
            # The names already join the keys of the two sets of groups, so the groups only need a check.
            cells = 1
            for side in sides:
                keys = _at(self._schemas, side, where)["keys"]
                if keys is None:
                    raise SavedDrawsError("InvalidReference", f"A schema of {where} has no groups.")
                cells *= len(keys.values)
            if cells == 0 or (length != cells if len(sides) == 2 else length % cells):
                raise SavedDrawsError("DimensionMismatch", f"The groups of {where} do not match its cells.")
            labels = _text_labels(names)
        else:
            # Nothing shows that the elements of two unlabeled dimensions match, so keep them apart.
            return _Dimension(name, length, None, None, (where,), curve)
        if len(labels.values) != length:
            raise SavedDrawsError("DimensionMismatch", f"The number of labels of {where} is not its length.")
        return _labeled(name, labels)._replace(curve=curve)

    def _schema(self, item, index):
        """Reads the column names and the group keys of a design schema. Nothing else in it is used."""
        where = f"schemas[{index}]"
        _check_format(item, "axiotypic.design-schema")
        required = {"format", "version", "intercept", "inputs", "terms", "columns"}
        _fields(item, where, required, {"groups", "designs", "varying"})
        columns = item["columns"]
        if not isinstance(columns, list):
            raise SavedDrawsError("InvalidValue", f"The columns of {where} are not a list of text.")
        for column in columns:
            _text(column, where)
        keys = group = None
        if "groups" in item:
            groups = _items(item, "groups")
            if len(groups) != 1 or columns:
                raise SavedDrawsError("InvalidValue", f"{where} must hold either columns or one set of groups.")
            keys = _keys(groups[0], f"{where}.groups[0]")
            group = groups[0]["name"]
        # Many parameters can refer to one schema, so make its labels once.
        return {"labels": _column_labels(columns), "keys": keys, "group": group}

    def _sample_stats(self):
        sampler = self._content["sampler"]
        records = {
            "logDensity", "energy", "meanAcceptance", "maximumEnergyIncrease", "depth", "leapfrogSteps", "termination",
        }  # fmt: skip
        # The tree leaves out what warm-up learned, as it leaves out the moves of resampled draws.
        added = {"tuning"} if self._content["version"] >= 5 else set()
        _fields(sampler, "sampler", SAMPLER_SETTINGS | records | {"terminations"}, {"initialStepSize"} | added)
        if sampler["method"] != "nuts":
            raise SavedDrawsError("UnknownType", "The sampling method is unknown.")
        _check_settings(sampler)
        words = sampler["terminations"]
        if not isinstance(words, list) or not all(isinstance(word, str) and word in TERMINATIONS for word in words):
            raise SavedDrawsError("UnknownType", "A reason to stop a transition is unknown.")
        if len(set(words)) != len(words):
            raise SavedDrawsError("RepeatedKey", "A reason to stop a transition is repeated.")

        shape = (self._chains, self._draws)
        codes = self._array(sampler["termination"], "U8", shape, "sampler.termination")
        _require(codes < len(words), "sampler.termination", "positions in the list of terminations")
        density = self._finite(sampler["logDensity"], shape, "sampler.logDensity")
        energy = self._finite(sampler["energy"], shape, "sampler.energy")
        acceptance = self._finite(sampler["meanAcceptance"], shape, "sampler.meanAcceptance")
        depth = self._array(sampler["depth"], "I32", shape, "sampler.depth")
        steps = self._array(sampler["leapfrogSteps"], "I32", shape, "sampler.leapfrogSteps")
        # This is infinite after a step that failed.
        increase = self._array(sampler["maximumEnergyIncrease"], "F64", shape, "sampler.maximumEnergyIncrease")
        diverging = np.array([word == "divergence" for word in words])[codes]
        _require((acceptance >= 0) & (acceptance <= 1), "sampler.meanAcceptance", "numbers from 0 to 1")
        _require((depth >= 0) & (depth <= sampler["maxDepth"]), "sampler.depth", "numbers from 0 to maxDepth")
        _require(steps >= 1, "sampler.leapfrogSteps", "numbers of 1 or more")
        at_limit = np.array([word == "maximumDepth" for word in words])[codes]
        _check_steps(depth, steps, sampler["maxDepth"], diverging, at_limit)
        _require(increase >= 0, "sampler.maximumEnergyIncrease", "numbers of 0 or more")
        _require(
            diverging == (increase > sampler["maxEnergyIncrease"]),
            "sampler.termination",
            "a divergence exactly where the energy increase is above maxEnergyIncrease",
        )
        _require(energy >= -density, "sampler.energy", "energies no lower than minus the log density")
        data = {
            "lp": density,
            "energy": energy,
            "acceptance_rate": acceptance,
            "tree_depth": depth,
            "n_steps": steps,
            "diverging": diverging,
        }
        axes = tuple(self._sample)
        data = {name: (axes, values) for name, values in data.items()}
        return xr.Dataset(data, self._sample_coordinates(), self._attributes)

    def _sample_coordinates(self):
        # Call this only after some array has shown that the file has this many draws.
        return {name: np.arange(size) for name, size in self._sample.items()}

    def _check_references(self):
        """Checks that the content uses each array exactly once."""
        used = []
        waiting = [self._content]
        while waiting:
            node = waiting.pop()
            if isinstance(node, dict):
                if "array" in node:
                    used.append(node["array"] if len(node) == 1 and isinstance(node["array"], str) else None)
                waiting.extend(node.values())
            elif isinstance(node, list):
                waiting.extend(node)
        if len(used) != len(self._arrays) or set(used) != self._arrays.keys():
            raise SavedDrawsError("InvalidReference", "The content must use each array exactly once.")

    def _array(self, reference, dtype, shape, where):
        if not isinstance(reference, dict) or "array" not in reference:
            raise SavedDrawsError("InvalidReference", f"{where} does not refer to an array.")
        actual, saved_shape, start = self._arrays[reference["array"]]
        if actual != dtype:
            raise SavedDrawsError("InvalidValue", f"The array of {where} has the type {actual}, not {dtype}.")
        if saved_shape != shape:
            raise SavedDrawsError("DimensionMismatch", f"The array of {where} should have the shape {shape}.")
        values = np.frombuffer(self._data, NUMPY_TYPES[dtype], math.prod(shape), start).reshape(shape)
        # A copy in the byte order of this machine, so that the caller can change it.
        return values.astype(NUMPY_TYPES[dtype].newbyteorder("="))

    def _finite(self, reference, shape, where):
        values = self._array(reference, "F64", shape, where)
        if not np.isfinite(values).all():
            raise SavedDrawsError("InvalidValue", f"The array of {where} holds NaN or infinity.")
        return values


def _response_arrays(arrays, group, sample_shape):
    if arrays is None:
        return {}
    if not isinstance(arrays, Mapping):
        raise ValueError(f"{group} needs a mapping from response names to arrays.")
    result = {}
    for name, array in arrays.items():
        _text(name, group)
        values = np.asarray(array)
        if values.ndim != len(sample_shape) + 1 or values.shape[:-1] != sample_shape or not values.shape[-1]:
            raise ValueError(f"{group} for {name!r} needs the shape {(*sample_shape, 'rows')} with at least one row.")
        # asarray drops a mask and would expose the values underneath it.
        if np.ma.is_masked(array) or values.dtype.kind not in ("b", "i", "u", "f") or not np.isfinite(values).all():
            raise ValueError(f"{group} for {name!r} needs finite real numbers.")
        result[name] = values.copy()
    return result


def _check_settings(sampler):
    """Checks the settings of the sampler. The tree does not hold them, but the records must agree with them."""
    _integer(sampler["warmup"], "sampler.warmup", 1, MAX_INT32)
    _integer(sampler["maxDepth"], "sampler.maxDepth", 1, 30)
    if not isinstance(sampler["adaptMass"], bool):
        raise SavedDrawsError("InvalidValue", "sampler.adaptMass must be true or false.")
    for name in ("targetAcceptance", "initialStepSize", "maxEnergyIncrease"):
        if name in sampler:
            limit = 1 if name == "targetAcceptance" else math.inf
            if not 0 < _number(sampler[name], f"sampler.{name}") < limit:
                raise SavedDrawsError("InvalidValue", f"sampler.{name} is not in its range.")
    if "initialStepSize" in sampler and sampler["initialStepSize"] * 0.5 == 0:
        raise SavedDrawsError("InvalidValue", "Half of sampler.initialStepSize must be positive.")


def _check_steps(depth, steps, max_depth, diverging, at_limit):
    """Checks the same completed and partial doublings as NutsTrajectory.IsValidWork in .NET."""
    completed = (1 << depth) - 1
    extra = steps - completed
    partial = (depth < max_depth) & (extra > 0) & (extra <= completed + 1)
    # A turn inside an unfinished doubling joins two complete subtrees, so it follows an even number of steps.
    turn = (depth > 0) & ((extra == 0) | (partial & (extra % 2 == 0)))
    limit = (depth == max_depth) & (extra == 0)
    valid = np.where(diverging, partial, np.where(at_limit, limit, turn))
    _require(valid, "sampler.leapfrogSteps", "step counts consistent with the depths and reasons for stopping")


def _require(valid, where, expected):
    if not valid.all():
        raise SavedDrawsError("InvalidValue", f"The array of {where} must hold {expected}.")


def _keys(group, where):
    _fields(group, where, {"name", "type", "comparer", "keys"})
    kind, keys = group["type"], group["keys"]
    if not isinstance(kind, str) or not isinstance(keys, list):
        raise SavedDrawsError("InvalidValue", f"{where} needs a type and a list of keys.")
    base = kind.removeprefix("na_")
    if base == "string":
        comparers = ("ordinal",) if kind == "na_string" else ("ordinal", "ordinalIgnoreCase")
        valid = all(isinstance(key, str) for key in keys)
    elif base == "bool":
        comparers = ("default",)
        valid = all(isinstance(key, bool) for key in keys)
    elif base in INTEGER_KEYS:
        comparers = ("default",)
        limits = np.iinfo(INTEGER_KEYS[base])
        valid = all(_is_integer(key, limits.min) and key <= limits.max for key in keys)
    else:
        raise SavedDrawsError("UnknownType", f"The type of the keys of {where} is unknown.")
    if group["comparer"] not in comparers:
        raise SavedDrawsError("UnsupportedComparer", f"The comparer of {where} does not fit the type of its keys.")
    if not valid:
        raise SavedDrawsError("InvalidValue", f"A key of {where} does not have the type of the group.")
    if base == "string":
        repeated = len(set(keys)) != len(keys)
    else:
        # Python does not randomize the hash of a number, so chosen keys can make a set very slow. Sort them instead.
        values = np.array(keys, dtype=bool if base == "bool" else INTEGER_KEYS[base])
        ordered = np.sort(values)
        repeated = bool((ordered[1:] == ordered[:-1]).any())
    if repeated:
        raise SavedDrawsError("RepeatedKey", f"{where} repeats a key.")
    return _text_labels(keys) if base == "string" else _labels(values)


def _text_labels(texts):
    # An array of fixed-width text would drop null characters at the end, and one long label would widen them all.
    labels = np.empty(len(texts), dtype=object)
    labels[:] = texts
    return _labels(labels)


def _column_labels(columns):
    """Returns the column names as labels. Names that are repeated get their positions, such as Intercept (0)."""
    counts = Counter(columns)
    if len(counts) == len(columns):
        return _text_labels(columns)
    taken = set(columns)
    labels = []
    for position, column in enumerate(columns):
        label = column
        while counts[column] > 1 and label in taken:
            label += f" ({position})"
        taken.add(label)
        labels.append(label)
    # The names in the file decide which dimensions are one.
    return _Labels(_text_labels(labels).values, columns, ("repeated", tuple(columns)))


def _labels(values):
    return _Labels(values, None, (values.dtype.kind, tuple(values.tolist())))


def _labeled(name, labels):
    # Dimensions with the same name and labels are one dimension.
    return _Dimension(name, len(labels.values), labels.values, labels.saved, (name, labels.identity))


def _free_name(name, taken, reserved, suffixes):
    """Returns the name, or the first of name_2, name_3 and so on that is free, and marks it as taken.

    A tree cannot hold a slash or a null character in a name, netCDF cannot hold the name ".", and ".." means the
    parent of a group. h5netcdf removes the text _nc4_non_coord_ from any part of a name. A reserved name is free only
    for the item that has it in the file.
    """
    clean = "_" if name in (".", "..") else name.replace("/", "_").replace("\0", "_")
    # The hyphen also keeps the letters around this text from making it again.
    clean = clean.replace("_nc4_non_coord_", "_nc4-non_coord_")
    candidate = clean
    if candidate in taken or (candidate != name and candidate in reserved):
        # Many names can give the same text. Each earlier suffix is still taken or reserved.
        number = suffixes.get(clean, 1)
        while True:
            number += 1
            candidate = f"{clean}_{number}"
            if candidate not in taken and candidate not in reserved:
                break
        suffixes[clean] = number
    taken.add(candidate)
    return candidate


def _parse(data, part):
    """Parses strict JSON whose top level is an object."""

    def unique(pairs):
        result = dict(pairs)
        if len(result) != len(pairs):
            raise SavedDrawsError("RepeatedField", f"The {part} repeats a field.")
        return result

    def real(text):
        value = float(text)
        if not math.isfinite(value):
            raise SavedDrawsError("InvalidValue", f"The {part} has a number that is too large.")
        return value

    def integer(text):
        if len(text) > MAX_DIGITS:
            raise SavedDrawsError("InvalidValue", f"The {part} has a number that is too large.")
        return int(text)

    def constant(text):
        raise SavedDrawsError("InvalidJson", f"The {part} is not valid JSON.")

    try:
        text = data.decode("utf-8")
    except UnicodeDecodeError as error:
        raise SavedDrawsError("InvalidText", f"The {part} is not valid UTF-8.") from error
    if not text.startswith("{"):
        raise SavedDrawsError("InvalidJson", f"The {part} is not a JSON object.")
    # The parser calls itself for each level, and how deep it can go depends on the machine. So check the depth first.
    too_deep = SavedDrawsError("LimitExceeded", f"The {part} has more than {MAX_NESTING} levels.")
    if _is_nested_deeper(text, MAX_NESTING):
        raise too_deep
    try:
        value = json.loads(text, object_pairs_hook=unique, parse_float=real, parse_int=integer, parse_constant=constant)
    except SavedDrawsError:
        raise
    except ValueError as error:
        raise SavedDrawsError("InvalidJson", f"The {part} is not valid JSON.") from error
    except RecursionError as error:
        # The caller can have used almost all of the stack.
        raise too_deep from error

    waiting = [value]
    while waiting:
        node = waiting.pop()
        if isinstance(node, (dict, list)):
            waiting.extend(node)
            if isinstance(node, dict):
                waiting.extend(node.values())
        elif node is None:
            raise SavedDrawsError("MissingField", f"The {part} has a null value.")
        elif isinstance(node, str) and not _is_unicode(node):
            raise SavedDrawsError("InvalidText", f"The {part} has half of a Unicode character.")
    return value


def _is_nested_deeper(text, levels):
    """Finds whether JSON text has more levels of objects and arrays, without calling itself.

    The count is right for valid JSON. After a syntax error it can be wrong. If it is too low, the parser stops at the
    error. If it is too high, the file is refused for its depth and not for the error.
    """
    depth = 0
    # The first choice takes a whole string, so that its brackets do not count. It also takes one with no end, because
    # another try from each quote inside it would take quadratic time.
    for token in re.finditer(r'"(?:[^"\\]++|\\.)*+"?|[\[{]|[\]}]', text, re.DOTALL):
        if token[0] in ("[", "{"):
            depth += 1
            if depth > levels:
                return True
        elif token[0] in ("]", "}"):
            depth -= 1
    return False


def _is_unicode(text):
    try:
        text.encode("utf-8")
    except UnicodeEncodeError:
        return False
    return True


def _fields(value, where, required, optional=frozenset()):
    if not isinstance(value, dict):
        raise SavedDrawsError("InvalidValue", f"{where} is not a JSON object.")
    if missing := required - value.keys():
        raise SavedDrawsError("MissingField", f"{where} has no field {min(missing)}.")
    if unknown := value.keys() - required - optional:
        raise SavedDrawsError("UnknownField", f"{where} has the unknown field {_shorten(min(unknown))}.")


def _items(value, name):
    items = value.get(name, [])
    if not isinstance(items, list):
        raise SavedDrawsError("InvalidValue", f"{name} is not a list.")
    return items


def _at(items, index, where):
    if not _is_integer(index) or index >= len(items):
        raise SavedDrawsError("InvalidReference", f"{where} refers to an item that does not exist.")
    return items[index]


def _is_integer(value, minimum=0):
    # In Python, True is also an integer.
    return isinstance(value, int) and not isinstance(value, bool) and value >= minimum


def _integer(value, where, minimum=0, maximum=(1 << 64) - 1):
    if not _is_integer(value, minimum) or value > maximum:
        raise SavedDrawsError("InvalidValue", f"{where} needs a whole number from {minimum} to {maximum}.")
    return value


def _number(value, where):
    # An integer in the file can be too large for a float64.
    if isinstance(value, bool) or not isinstance(value, (int, float)) or not abs(value) <= sys.float_info.max:
        raise SavedDrawsError("InvalidValue", f"{where} needs a finite number.")
    return float(value)


def _text(value, where):
    # Python counts four control characters as space, and .NET does not.
    if not isinstance(value, str) or all(letter.isspace() and not "\x1c" <= letter <= "\x1f" for letter in value):
        raise SavedDrawsError("InvalidText", f"{where} needs a name.")
    return value


def _shorten(value):
    # repr escapes control characters, which could change a terminal.
    text = repr(value) if isinstance(value, (str, int, float)) else "no such value"
    return text if len(text) <= 80 else text[:77] + "..."


def main():
    parser = argparse.ArgumentParser(description="Opens a file of draws that Axiotypic.Statistics.Bayesian saved.")
    parser.add_argument("draws", type=Path, help="the file of saved draws")
    parser.add_argument("--netcdf", type=Path, metavar="FILE", help="write the tree here, and replace any file")
    parser.add_argument(
        "--no-log-likelihood", action="store_true", help="omit saved log likelihoods, which can reveal responses"
    )
    arguments = parser.parse_args()
    # The encoding of a redirected output, such as cp1252 on Windows, may not have every letter of a name.
    sys.stdout.reconfigure(errors="backslashreplace")
    try:
        tree = read_draws(arguments.draws, include_log_likelihood=not arguments.no_log_likelihood)
        if arguments.netcdf:
            if arguments.netcdf.exists() and arguments.netcdf.samefile(arguments.draws):
                raise ValueError("The netCDF file would replace the saved draws.")
            write_netcdf(tree, arguments.netcdf)
    except (OSError, ValueError) as error:
        sys.exit(f"error: {error}")
    for name, group in tree.children.items():
        print(name)
        for variable in group.data_vars:
            sizes = ", ".join(f"{str(size)!r}: {length}" for size, length in group[variable].sizes.items())
            print(f"  {str(variable)!r} ({sizes})")


if __name__ == "__main__":
    main()
