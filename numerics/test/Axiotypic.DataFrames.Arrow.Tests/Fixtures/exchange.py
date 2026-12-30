"""Write the fixtures, or check a file written by the .NET package consumer."""

import json
import sys
from datetime import date
from decimal import Decimal
from pathlib import Path

import pandas as pd
import pyarrow as pa
from pyarrow import ipc


def write_fixture():
    levels = pa.array(["low", "medium", "high"])
    grade = pa.DictionaryArray.from_arrays(pa.array([2, None, 0], type=pa.int8()), levels, ordered=True)
    batch = pa.record_batch(
        [
            pa.array([1, None, -2], type=pa.int64()),
            pa.array([0.25, None, -1.5]),
            pa.array(["café", "", None]),
            pa.array([date(1960, 1, 1), None, date(2024, 2, 29)], type=pa.date32()),
            pa.array([Decimal("1.20"), None, Decimal("-3.40")], type=pa.decimal128(12, 2)),
            pa.array([-100, None, 1200], type=pa.timestamp("ns", tz="UTC")),
            grade,
        ],
        names=["id", "score", "name", "visit", "amount", "instant", "grade"],
    )
    with ipc.new_file("python.arrow", batch.schema) as writer:
        writer.write_batch(batch.slice(0, 1))
        writer.write_batch(batch.slice(1))


def write_pandas_fixtures():
    """Write text as pandas does by default, and the same data with 32-bit offsets."""
    levels = pd.CategoricalDtype(["low", "medium", "high", "top"], ordered=True)
    frame = pd.DataFrame(
        {
            "site": ["A", None, "", "café", "東京"],
            "grade": pd.Categorical(["high", None, "low", "low", "medium"], dtype=levels),
        }
    )
    large = pa.Table.from_pandas(frame)
    assert large.schema.types == [pa.large_string(), pa.dictionary(pa.int8(), pa.large_string(), ordered=True)]
    small = large.cast(
        pa.schema(
            [("site", pa.string()), ("grade", pa.dictionary(pa.int8(), pa.string(), ordered=True))],
            metadata=large.schema.metadata,
        )
    )
    for name, table in [("pandas.arrow", large), ("pandas-string.arrow", small)]:
        with ipc.new_file(name, table.schema) as writer:
            batch = table.combine_chunks().to_batches()[0]
            # The batch in the middle has no rows.
            for start, length in [(0, 2), (2, 0), (2, 3)]:
                writer.write_batch(batch.slice(start, length))


def check_file(path):
    table = ipc.open_file(path).read_all()
    assert table.column_names == ["id", "visit", "grade"]
    assert table["id"].type == pa.int64()
    assert table["id"].to_pylist() == [42, None, -1]
    assert table["visit"].type == pa.date32()
    assert table["visit"].to_pylist() == [date(2024, 2, 29), None, date(1960, 1, 1)]
    assert table["grade"].type == pa.dictionary(pa.int32(), pa.string(), ordered=True)
    assert table["grade"].chunk(0).dictionary.to_pylist() == ["low", "medium", "high"]
    assert table["grade"].to_pylist() == ["low", None, "high"]
    labels = json.loads(table.schema.field("grade").metadata[b"axiotypic.labels.v1"])
    assert labels == {"d": "na_string", "l": 1, "v": {"Below target": "low"}}


if __name__ == "__main__":
    if len(sys.argv) == 1:
        write_fixture()
        write_pandas_fixtures()
    else:
        check_file(Path(sys.argv[1]))
