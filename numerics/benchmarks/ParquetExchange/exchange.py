"""The Python half of the Parquet study. README.md gives the order of the commands."""

import csv
import hashlib
import json
import re
import sys
from datetime import date
from decimal import Decimal
from itertools import product
from pathlib import Path

import pandas as pd
import pyarrow as pa
import pyarrow.parquet as pq
from pyarrow import ipc

HERE = Path(__file__).parent
FIXTURE = json.loads((HERE / "fixture.json").read_text(encoding="utf-8"))
GROUP_SIZE = FIXTURE["rowGroups"]["size"]
LABELS_KEY = b"axiotypic.labels.v1"
# pandas uses its defaults. pandas_schema keeps Arrow types and applies the schema of the file that it read.
TOOLS = ["pyarrow", "pandas", "pandas_schema"]
# The directories of the smaller checks.
CHECKS = ["reserved_int32", "reserved_int64", "levels", "pandas_file"]
CASES = ["fixture", "empty", "groups"]
PARSE = {
    "int32": int,
    "int64": int,
    "float64": float,
    "decimal": Decimal,
    "date": date.fromisoformat,
    "text": str,
    "category": str,
}
# The two columns of the reserved values, with the value that NaInt keeps for NA.
RESERVED = {"int32": 2**31 - 1, "int64": 2**63 - 1}


def fixture_rows(case):
    """Return the rows of a case as text. Run.cs has the same rule."""
    rows = FIXTURE["rows"]
    if case == "empty":
        return []
    if case != "groups":
        return rows
    groups = FIXTURE["rowGroups"]
    result = []
    for i in range(groups["rows"]):
        row = list(rows[i % len(rows)])
        # Neither ascending nor descending, so sorting would show.
        row[0] = str(i * 4099 % groups["rows"])
        grades = groups["grades"][i // groups["size"]]
        row[-1] = grades[i % len(grades)]
        result.append(row)
    return result


def arrow_type(column):
    match column["kind"]:
        case "decimal":
            return pa.decimal128(column["precision"], column["scale"])
        case "category":
            return pa.dictionary(pa.int32(), pa.string(), ordered=column["ordered"])
        case kind:
            return {
                "int32": pa.int32(),
                "int64": pa.int64(),
                "float64": pa.float64(),
                "date": pa.date32(),
                "text": pa.string(),
            }[kind]


def fixture_table(case):
    fields, arrays = [], []
    for i, column in enumerate(FIXTURE["columns"]):
        cells = [None if row[i] is None else PARSE[column["kind"]](row[i]) for row in fixture_rows(case)]
        kind, metadata = arrow_type(column), None
        if column["kind"] == "category":
            levels = column["levels"]
            codes = pa.array([None if cell is None else levels.index(cell) for cell in cells], pa.int32())
            array = pa.DictionaryArray.from_arrays(codes, pa.array(levels), ordered=column["ordered"])
            labels = {label: level for level, label in column["labels"].items()}
            # The key and format that the Arrow adapter documents for value labels.
            metadata = {LABELS_KEY: json.dumps({"d": "na_string", "l": len(labels), "v": labels})}
        elif column["kind"] == "decimal":
            array = pa.array([None if cell is None else cell.quantize(Decimal("0.01")) for cell in cells], kind)
        else:
            array = pa.array(cells, kind)
        fields.append(pa.field(column["name"], kind, nullable=column["nullable"], metadata=metadata))
        arrays.append(array)
    return pa.table(arrays, schema=pa.schema(fields))


def text(value):
    if value is None:
        return None
    if isinstance(value, float):
        return repr(value).removesuffix(".0")
    return str(value)


def kind_of(kind):
    if pa.types.is_dictionary(kind):
        return "category"
    if pa.types.is_decimal(kind):
        return "decimal"
    if pa.types.is_date(kind):
        return "date"
    if pa.types.is_string(kind) or pa.types.is_large_string(kind):
        return "text"
    return {"double": "float64"}.get(str(kind), str(kind))


def describe(table, row_groups=None):
    columns = []
    for field in table.schema:
        data = table[field.name]
        column = {
            "name": field.name,
            "kind": kind_of(field.type),
            "native": str(field.type) + ("" if field.nullable else " not null"),
            "nullable": field.nullable,
            "values": [text(value) for value in data.to_pylist()],
        }
        if pa.types.is_decimal(field.type):
            column["precision"], column["declaredScale"] = field.type.precision, field.type.scale
        if pa.types.is_dictionary(field.type):
            column["ordered"] = field.type.ordered
            # A table keeps one dictionary per chunk. Report them all if they differ.
            levels = []
            for chunk in data.chunks:
                if (own := chunk.dictionary.to_pylist()) not in levels:
                    levels.append(own)
            column["levels"] = levels[0] if len(levels) == 1 else levels
        if field.metadata and LABELS_KEY in field.metadata:
            labels = json.loads(field.metadata[LABELS_KEY])["v"]
            column["labels"] = {level: label for label, level in labels.items()}
        columns.append(column)
    return {"columns": columns, "rowGroups": row_groups}


class Chain:
    """One directory of files and step descriptions."""

    def __init__(self, folder):
        self.folder = folder
        folder.mkdir(parents=True, exist_ok=True)

    def path(self, name):
        return self.folder / name

    def record(self, step, content):
        number = len(list(self.folder.glob("*.json")))
        self.path(f"{number:02}.json").write_text(
            json.dumps({"step": step, **content}, indent=1, ensure_ascii=False), encoding="utf-8"
        )

    def attempt(self, step, action):
        """Record what the action returns, or the error that stopped it."""
        try:
            result = action()
            if isinstance(result, tuple):
                self.record(step, describe(*result))
                return result[0]
            self.record(step, describe(result))
            return result
        except (pa.ArrowException, TypeError, ValueError) as error:
            self.record(step, {"rejected": f"{type(error).__name__}: {error}"})
            return None


def read_parquet(path):
    with pq.ParquetFile(path) as file:
        return file.read(), file.num_row_groups


def read_arrow(path):
    with ipc.open_file(path) as file:
        return file.read_all()


def write_arrow(table, path):
    try:
        # Open the file here, because pyarrow leaves it open after an error and Windows then cannot delete it.
        with path.open("wb") as sink, ipc.new_file(sink, table.schema) as writer:
            writer.write_table(table)
    except pa.ArrowException:
        path.unlink()
        raise
    return read_arrow(path)


def write_parquet(table, path):
    pq.write_table(table, path, row_group_size=GROUP_SIZE)
    return read_parquet(path)


def with_string(kind):
    """Use 32-bit offsets for text. pandas 3 writes 64-bit ones, which ArrowFrame does not read."""
    if pa.types.is_dictionary(kind):
        return pa.dictionary(kind.index_type, with_string(kind.value_type), kind.ordered)
    return pa.string() if pa.types.is_large_string(kind) else kind


def write_pandas_file(root):
    """Write a file with the defaults of pandas, then an Arrow file with its own schema and one with string."""
    folder = root / "pandas_file"
    folder.mkdir(parents=True, exist_ok=True)
    pd.DataFrame({"site": ["A", None, "café"]}).to_parquet(folder / "visits.parquet")
    schema = pq.read_schema(folder / "visits.parquet")
    text = pa.schema([field.with_type(with_string(field.type)) for field in schema], metadata=schema.metadata)
    frame = pd.read_parquet(folder / "visits.parquet", dtype_backend="pyarrow")
    write_arrow(pa.Table.from_pandas(frame, schema=schema), folder / "own.arrow")
    write_arrow(pa.Table.from_pandas(frame, schema=text), folder / "string.arrow")


def through_pandas(source, tool):
    """Read a Parquet file into pandas. Return the frame and the schema to write it with."""
    if tool == "pandas_schema":
        return pd.read_parquet(source, dtype_backend="pyarrow"), pq.read_schema(source)
    return pd.read_parquet(source), None


def parquet_leg(chain, source, target, tool):
    """Read a Parquet file, then write it again with one of the Python tools."""

    def rewrite():
        if tool == "pyarrow":
            return write_parquet(read_parquet(source)[0], target)
        frame, schema = through_pandas(source, tool)
        frame.to_parquet(target, schema=schema, row_group_size=GROUP_SIZE)
        return read_parquet(target)

    chain.attempt(f"{tool} reads and writes Parquet", rewrite)


def arrow_leg(chain, source, target, tool):
    """Turn a Parquet file into an Arrow file with one of the Python tools."""

    def convert():
        if tool == "pyarrow":
            return write_arrow(read_parquet(source)[0], target)
        frame, schema = through_pandas(source, tool)
        return write_arrow(pa.Table.from_pandas(frame, schema=schema), target)

    chain.attempt(f"{tool} reads Parquet and writes Arrow", convert)


def reply(root):
    for folder in sorted(root.glob("*.net.*")):
        chain, tool = Chain(folder), folder.name.split(".")[3]
        if "duckdb" in folder.name:
            chain.attempt("pyarrow reads Parquet", lambda c=chain: read_parquet(c.path("1.parquet")))
            parquet_leg(chain, chain.path("1.parquet"), chain.path("2.parquet"), tool)
        else:
            table = chain.attempt("pyarrow reads Arrow", lambda c=chain: read_arrow(c.path("1.arrow")))
            chain.attempt("pyarrow writes Parquet", lambda c=chain, t=table: write_parquet(t, c.path("1.parquet")))
            arrow_leg(chain, chain.path("1.parquet"), chain.path("2.arrow"), tool)

    for case in CASES:
        for tool in TOOLS:
            for route in ["duckdb", "arrow"]:
                chain = Chain(root / f"{case}.python.{route}.{tool}")
                table = chain.attempt("Python table", lambda c=case: fixture_table(c))
                first = chain.path("1.parquet")
                chain.attempt("pyarrow writes Parquet", lambda t=table, p=first: write_parquet(t, p))
                if route == "arrow":
                    arrow_leg(chain, first, chain.path("2.arrow"), tool)
                elif tool == "pyarrow":
                    first.rename(chain.path("2.parquet"))
                else:
                    parquet_leg(chain, first, chain.path("2.parquet"), tool)
    write_reserved(root)
    write_levels(root)
    write_pandas_file(root)


def write_levels(root):
    """Write one ordered category in several ways, and record the levels that come back."""
    folder = root / "levels"
    folder.mkdir(parents=True, exist_ok=True)

    def grades(values, levels):
        codes = pa.array([None if value is None else levels.index(value) for value in values], pa.int32())
        return pa.table({"grade": pa.DictionaryArray.from_arrays(codes, pa.array(levels), ordered=True)})

    def several(path):
        batches = [grades(["high", None], ["high"]), grades(["low"], ["low"]), grades(["medium"], ["medium"])]
        with pq.ParquetWriter(path, batches[0].schema) as writer:
            for batch in batches:
                writer.write_table(batch)

    levels = FIXTURE["columns"][-1]["levels"]
    defaults = grades(["high", "low"], levels)
    writers = {
        "defaults": lambda path: pq.write_table(defaults, path),
        "every value missing": lambda path: pq.write_table(grades([None, None], levels), path),
        "no rows": lambda path: pq.write_table(grades([], levels), path),
        "use_dictionary=False": lambda path: pq.write_table(defaults, path, use_dictionary=False),
        "own levels per row group": several,
    }
    results = []
    for i, (name, write) in enumerate(writers.items()):
        path = folder / f"{i}.parquet"
        write(path)
        table = pq.read_table(path)
        read = describe(table)["columns"][0]
        results.append({"attempt": name, "levels": read["levels"], "ordered": read["ordered"]})
        if name == "own levels per row group":
            try:
                write_arrow(table, folder / "several.arrow")
            except pa.ArrowException as error:
                results.append({"attempt": f"{name}, as an Arrow file", "rejected": str(error)})
            read = describe(table.unify_dictionaries())["columns"][0]
            results.append(
                {"attempt": f"{name}, after unify_dictionaries", "levels": read["levels"], "ordered": read["ordered"]}
            )
    (folder / "results.json").write_text(json.dumps(results, indent=1), encoding="utf-8")


def write_reserved(root):
    for kind, largest in RESERVED.items():
        folder = root / f"reserved_{kind}"
        folder.mkdir(parents=True, exist_ok=True)
        own = pa.int32() if kind == "int32" else pa.int64()
        # A present value that .NET reserves, beside a real gap.
        gaps = pa.table({"n": pa.array([1, None, largest], own)})
        whole = pa.table([pa.array([1, 0, largest], own)], schema=pa.schema([pa.field("n", own, nullable=False)]))
        wide = gaps.cast(pa.schema([("n", pa.int64() if kind == "int32" else pa.decimal128(19, 0))]))
        for name, table in [("gaps", gaps), ("whole", whole), ("wide", wide)]:
            write_parquet(table, folder / f"{name}.parquet")
            write_arrow(read_parquet(folder / f"{name}.parquet")[0], folder / f"{name}.arrow")
        # The files that start in .NET go through pyarrow once.
        write_parquet(read_parquet(folder / "net.parquet")[0], folder / "net2.parquet")
        write_arrow(write_parquet(read_arrow(folder / "net.arrow"), folder / "step.parquet")[0], folder / "net2.arrow")
        frame = pd.read_parquet(folder / "gaps.parquet")
        write_arrow(pa.Table.from_pandas(frame), folder / "pandas.arrow")
        frame.to_parquet(folder / "pandas.parquet")


def canonical(column, name):
    """Return one property of a column in a form that every tool shares, or None if the tool cannot say."""
    values = column["values"]
    match name:
        case "gaps":
            return [value is None for value in values]
        case "values":
            # 1.2 and 1.20 are the same number. The scale property tells them apart.
            number = column["kind"] in ("int32", "int64", "decimal", "float64")
            return [value if value is None or not number else Decimal(value) for value in values]
        case "scale":
            return values if column["kind"] == "decimal" else None
        case _:
            return column.get(name)


# In this order, a lost row or gap is reported once and not again as a changed value.
PROPERTIES = ["gaps", "kind", "nullable", "precision", "declaredScale", "values", "scale", "levels", "ordered"]
PROPERTIES += ["labels"]
# A tool that does not report these has not lost them. The other properties are lost if they are absent.
OPTIONAL = {"nullable", "precision", "declaredScale", "scale"}


def brief(value):
    return value if isinstance(value, str) else json.dumps(value, ensure_ascii=False)


def check_rounding(name, step, values, column, changed):
    """Raise unless each changed value is the nearest double. The study knows no other cause of a new value."""
    for row in changed:
        value, new = values[row], column["values"][row]
        # A lost or invented gap already counts as a change of its own.
        gap = value is None or new is None
        if not gap and (column["kind"] != "float64" or Decimal(new) != Decimal(float(value))):
            raise ValueError(f"{step['step']}: rounding does not turn {name} in row {row} from {value} into {new}.")


def check_start(case, start, step):
    """Raise unless the first step holds the fixture, so that both languages start from the same values."""
    rows = fixture_rows(case)
    if [column["name"] for column in step["columns"]] != [column["name"] for column in FIXTURE["columns"]]:
        raise ValueError(f"{case} from {start} starts with other columns.")
    for i, (column, expected) in enumerate(zip(step["columns"], FIXTURE["columns"], strict=True)):
        values = [row[i] for row in rows]
        if start == "python" and "scale" in expected:
            values = [None if value is None else f"{Decimal(value):.{expected['scale']}f}" for value in values]
        same = column["values"] == values and all(
            column.get(key) == expected.get(key) for key in ("kind", "nullable", "levels", "ordered", "labels")
        )
        if not same:
            raise ValueError(f"{case} from {start} starts with another {column['name']}.")


def digest(content):
    """Return a short hash of everything that a step recorded."""
    # A message can hold the line ends of the system that wrote it.
    text = json.dumps(content, ensure_ascii=False, sort_keys=True).replace("\\r\\n", "\\n")
    return hashlib.sha256(text.encode()).hexdigest()[:16]


def differences(steps):
    """Yield each change to a property of a column: the step, the number of rows and the first example."""
    names = [column["name"] for column in steps[0]["columns"]]
    if any([column["name"] for column in step["columns"]] != names for step in steps):
        raise ValueError("The study needs the same columns in the same order.")
    for i, name in enumerate(names):
        for prop in PROPERTIES:
            origin = steps[0]["columns"][i]
            before = canonical(origin, prop)
            for step in steps[1:]:
                column = step["columns"][i]
                after = canonical(column, prop)
                if after == before or (after is None and prop in OPTIONAL):
                    continue
                if before is None and prop in OPTIONAL:
                    # .NET decimals have no declared precision or scale, so the first declared ones are the start.
                    origin, before = column, after
                    continue
                if prop not in ("gaps", "values", "scale"):
                    yield name, prop, step["step"], "", brief(before), brief(after)
                elif len(before) != len(after):
                    yield name, prop, step["step"], "", f"{len(before)} rows", f"{len(after)} rows"
                else:
                    changed = [k for k, pair in enumerate(zip(before, after, strict=True)) if pair[0] != pair[1]]
                    if prop == "values":
                        check_rounding(name, step, origin["values"], column, changed)
                    old, new = origin["values"][changed[0]], column["values"][changed[0]]
                    yield name, prop, step["step"], len(changed), old or "missing", new or "missing"
                origin, before = column, after


def expected_steps(case, start, route, tool):
    """Return the steps that a chain must record. Only a rejected step may end it early."""
    reader = "Import reads DuckDB" if route == "duckdb" else "ArrowFrame reads Arrow"
    to_arrow = f"{tool} reads Parquet and writes Arrow"
    rewrite = f"{tool} reads and writes Parquet"
    match start, route:
        case "net", "duckdb":
            return [".NET frame", "DuckDB table", "pyarrow reads Parquet", rewrite, "DuckDB reads Parquet", reader]
        case "net", "arrow":
            return [".NET frame", "pyarrow reads Arrow", "pyarrow writes Parquet", to_arrow, reader]
        case "python", "duckdb":
            first = ["Python table", "pyarrow writes Parquet", *([] if tool == "pyarrow" else [rewrite])]
            return [*first, "DuckDB reads Parquet", reader, "DuckDB table", "pyarrow reads Parquet"]
        case _:
            first = ["Python table", "pyarrow writes Parquet", to_arrow]
            return [*first, reader, "pyarrow reads Arrow", "pyarrow writes Parquet again"]


def check_steps(name, steps):
    """Raise if a chain is missing, or stops without a rejection, so that lost work cannot pass."""
    expected = expected_steps(*name.split("."))
    found = [step["step"] for step in steps]
    stopped = bool(steps) and "rejected" in steps[-1]
    if found != (expected[: len(found)] if stopped else expected) or any("rejected" in step for step in steps[:-1]):
        raise ValueError(f"{name} recorded {found}. It should record {expected}, or stop at a rejected step.")


def load(path):
    return json.loads(path.read_text(encoding="utf-8"))


def compare_chain(root, key):
    """Return the changes of one chain, its schemas and the digest of each step."""
    case, start, route, tool = key
    folder = root / ".".join(key)
    records = [load(path) for path in sorted(folder.glob("[0-9]*.json"))]
    check_steps(folder.name, records)
    steps = [step for step in records if "rejected" not in step]
    check_start(case, start, steps[0])
    changes = [[*key, *difference] for difference in differences(steps)]
    changes += [
        [*key, "", "rejected", step["step"], "", "", re.sub(r"\s*\n\s*", " ", step["rejected"])]
        for step in records
        if "rejected" in step
    ]
    if case == "groups" and any(step.get("rowGroups", 3) not in (3, None) for step in steps):
        raise ValueError(f"{folder.name} does not have three row groups.")
    shown = case == "fixture" and tool == "pyarrow"
    schemas = [[start, route, step["step"], *[column["native"] for column in step["columns"]]] for step in steps]
    digests = [[folder.name, step["step"], digest(step)] for step in records]
    return changes or [[*key, "", "same", "", "", "", ""]], schemas if shown else [], digests


def compare(root):
    """Write the three CSV files, and fail if one differs from the committed copy."""
    finish(root)
    results = [["case", "start", "route", "python", "column", "property", "step", "rows", "before", "after"]]
    schemas = [["start", "route", "step", *[column["name"] for column in FIXTURE["columns"]]]]
    digests = [["chain", "step", "sha256"]]
    for key in sorted(product(CASES, ["net", "python"], ["duckdb", "arrow"], TOOLS), key=".".join):
        for rows, more in zip((results, schemas, digests), compare_chain(root, key), strict=True):
            rows += more
    results += checks(root)
    digests += [[name, "results", digest(load(root / name / "results.json"))] for name in CHECKS]
    declared = [load(path) for path in sorted((root / "declared").glob("*.json"))]
    digests += [["declared", step["step"], digest(step)] for step in declared]
    failed = False
    for name, rows in [("results.csv", results), ("schemas.csv", schemas), ("steps.csv", digests)]:
        with (root / name).open("w", encoding="utf-8", newline="") as file:
            csv.writer(file, lineterminator="\n").writerows(rows)
        committed = HERE / name
        same = committed.exists() and committed.read_text(encoding="utf-8") == (root / name).read_text(encoding="utf-8")
        print(f"{name}: {len(rows) - 1} rows, {'as expected' if same else 'DIFFERENT from the committed file'}")
        failed |= not same
    return 1 if failed else 0


def finish(root):
    """Read what .NET wrote for the chains that started in Python. A repeated run keeps what the first one recorded."""
    for folder in sorted(root.glob("*.python.*")):
        chain = Chain(folder)
        done = {load(path)["step"] for path in folder.glob("[0-9]*.json")}
        if chain.path("3.parquet").exists() and "pyarrow reads Parquet" not in done:
            chain.attempt("pyarrow reads Parquet", lambda c=chain: read_parquet(c.path("3.parquet")))
        if chain.path("3.arrow").exists() and "pyarrow writes Parquet again" not in done:
            arrow = read_arrow(chain.path("3.arrow"))
            if "pyarrow reads Arrow" not in done:
                chain.attempt("pyarrow reads Arrow", lambda t=arrow: t)
            target = chain.path("4.parquet")
            chain.attempt("pyarrow writes Parquet again", lambda t=arrow, p=target: write_parquet(t, p))


def checks(root):
    """Yield the checks of reserved values, of levels and of a schema that declares them."""
    for kind, largest in RESERVED.items():
        for result in load(root / f"reserved_{kind}" / "results.json"):
            start = "net" if "by .NET" in result["attempt"] else "python"
            row = [f"reserved_{kind}", start, result["route"], result["attempt"], "n"]
            if "rejected" in result:
                yield [*row, "rejected", "", "", str(largest), result["rejected"]]
                continue
            middle, last = result["values"][1:]
            if last in ("NA", "NaN"):
                raise ValueError(f"{row}: a present value became missing.")
            gap = middle in ("NA", "NaN") if result["attempt"].startswith("gaps") else middle == "0"
            same = gap and Decimal(last) == largest
            yield [*row, "same" if same else "values", "", "", str(largest), f"{last} as {result['type']}"]
    levels = f"{brief(FIXTURE['columns'][-1]['levels'])}, ordered"
    for result in load(root / "levels" / "results.json"):
        row = ["levels", "python", "pyarrow", result["attempt"], "grade"]
        after = result.get("rejected")
        if after is None:
            after = f"{brief(result['levels'])}, {'ordered' if result['ordered'] else 'not ordered'}"
        outcome = "rejected" if "rejected" in result else "same" if after == levels else "levels"
        yield [*row, outcome, "", "", levels, after]
    for result in load(root / "pandas_file" / "results.json"):
        row = ["pandas_file", "python", "arrow", result["attempt"], "site"]
        after = result.get("rejected") or brief(result["values"])
        same = after == brief(["A", "NA", "café"])
        yield [*row, "rejected" if "rejected" in result else "same" if same else "values", "", "", "", after]
    steps = [load(path) for path in sorted((root / "declared").glob("*.json"))]
    key = ["fixture", "net", "duckdb", "pyarrow, levels declared in .NET"]
    if len(steps) != 2 or "rejected" in steps[1]:
        raise ValueError("The frame with declared levels is missing.")
    yield from ([*key, *difference] for difference in differences(steps))


if __name__ == "__main__":
    if len(sys.argv) != 3 or sys.argv[1] not in ("reply", "compare"):
        sys.exit("Usage: exchange.py reply|compare DIRECTORY")
    sys.exit({"reply": reply, "compare": compare}[sys.argv[1]](Path(sys.argv[2])))
