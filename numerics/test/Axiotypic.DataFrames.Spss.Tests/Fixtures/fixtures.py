"""Write SPSS files with pyreadstat, then record what pyreadstat reads from these files and others.

Run `uv run fixtures.py` in this directory. The files in `haven` come from the tests of that R package.
SPSS wrote them.
"""

import json
from datetime import date, datetime, time, timedelta
from importlib.metadata import version
from pathlib import Path

import pandas as pd
import pyreadstat

HERE = Path(__file__).parent
SURVEY = HERE.parents[2] / "samples" / "SpssSurvey"

# Compressed files hold 8 cells in each block, so 8 columns put every row at the start of a block. Curiosity.SPSS 1.3.2
# then moves answers between columns.
WIDE = pd.DataFrame(
    {
        f"q{column}": [float(column + row) if (column + row) % 3 else column + row / 7 for row in range(9)]
        for column in range(8)
    }
)

# SPSS stores a long text in parts of 255 bytes. These letters take 2, 3 and 4 bytes, so some letters are split.
TEXTS = pd.DataFrame(
    {
        "short": ["a", " b", "", "ß"],
        "nine": ["123456789", "1234567", "", "12345678"],
        "full": ["f" * 255, "é" * 127, "", " f"],
        "long": ["é" * 200, "x" + "漢" * 150, "", "y" * 255],
        "longest": ["z" * 999 + "😀", "ab" + "😀" * 240, "", "z" * 254],
        "after": [1.0, 2.0, 3.0, None],
    }
)

MOMENTS = pd.DataFrame(
    {
        "day": [date(1582, 10, 15), None, date(9999, 12, 31)],
        "american": [date(2024, 2, 29), date(1899, 12, 31), None],
        "moment": [datetime(1582, 10, 15, 0, 0, 1), datetime(2024, 2, 29, 23, 59, 59), None],
        "iso": [datetime(9999, 12, 31, 23, 59, 59), None, datetime(1970, 1, 1)],
        "clock": [time(0, 0, 1), time(23, 59, 59), None],
    }
)

# SPSS stores the codes of a text of more than 8 bytes in records of their own.
CODES = pd.DataFrame(
    {
        "answer": [1.0, 5.0, 98.0, 99.0, None, 2.5],
        "same": [1.0, 2.0, 97.0, 98.0, 1.0, 2.0],
        "wait": [899.0, 900.0, 999.0, -1.0, 1000.0, 12.0],
        "low": [-5.0, 0.0, -0.5, 1.0, -1e300, None],
        "short": ["yes", "no", "ref", "", "yes", "dk"],
        "nine": ["refused", "other", "", "refused x", "123456789", "é"],
        "wide": ["refused" + "x" * 20, "refused", "", "don't", "refused", "no"],
        "longest": ["refused", "é" * 150, "x" * 252, "x", "", "refused" + "é" * 130],
    }
)

FILES = {
    "survey.sav": SURVEY / "survey.sav",
    "survey-uncompressed.sav": SURVEY / "survey-uncompressed.sav",
    "wide.sav": HERE / "wide.sav",
    "texts.sav": HERE / "texts.sav",
    "moments.sav": HERE / "moments.sav",
    "codes.sav": HERE / "codes.sav",
    # numerics/eng/WriteSpss.cs writes this one with the library.
    "written.sav": HERE / "written.sav",
    # pyreadstat cannot read haven/datetime.sav, because a date in it is out of range.
    **{f"haven/{path.name}": path for path in sorted((HERE / "haven").glob("*.sav")) if path.stem != "datetime"},
}


def write(name, frame, **options):
    path = HERE / name
    pyreadstat.write_sav(frame, path, row_compress=True, **options)
    # The header holds the time of writing in bytes 92 to 108. Fix it, so that each run writes the same file.
    data = bytearray(path.read_bytes())
    data[92:109] = b"29 Dec 2612:00:00"
    path.write_bytes(data)


def plain(value, display):
    """The value as JSON can hold it, with null for a missing one."""
    if pd.isna(value):
        return None
    if display.startswith(("MOYR", "QYR", "WKYR")):
        # pyreadstat leaves these as seconds from the start of the calendar of SPSS.
        return (datetime(1582, 10, 14) + timedelta(seconds=value)).date().isoformat()
    if isinstance(value, time):
        return value.hour * 3600.0 + value.minute * 60 + value.second
    return value.isoformat() if isinstance(value, date) else value


def end(value):
    """One end of a range of missing codes. JSON has no infinity and no dates."""
    if isinstance(value, date):
        return value.isoformat()
    return str(value) if value in (float("inf"), float("-inf")) else value


def describe(path):
    frame, _ = pyreadstat.read_sav(path)
    kept, meta = pyreadstat.read_sav(path, user_missing=True)
    return {
        "label": meta.file_label or None,
        "rows": len(frame),
        "columns": [
            {
                "name": name,
                "label": meta.column_names_to_labels[name] or None,
                "level": meta.variable_measure[name],
                "format": meta.original_variable_types[name],
                "values": [plain(value, meta.original_variable_types[name]) for value in frame[name]],
                # The same with each missing code as a value.
                "kept": [plain(value, meta.original_variable_types[name]) for value in kept[name]],
                "labels": [[value, label] for value, label in meta.variable_value_labels.get(name, {}).items()],
                "missing": [[end(part["lo"]), end(part["hi"])] for part in meta.missing_ranges.get(name, [])],
            }
            for name in frame.columns
        ],
    }


write("wide.sav", WIDE)
write(
    "texts.sav",
    TEXTS,
    # pyreadstat cuts these to 64 and 256 bytes, in the middle of a letter.
    file_label="x" + "é" * 40,
    column_labels={"nine": "x" + "é" * 200},
    variable_measure={"short": "ordinal", "after": "scale"},
)
write(
    "moments.sav",
    MOMENTS,
    variable_format={"american": "ADATE10", "moment": "DATETIME20", "iso": "YMDHMS19", "clock": "TIME8"},
)
write(
    "codes.sav",
    CODES,
    variable_value_labels={
        "answer": {1: "Bad", 5: "Good", 98: "Don't know", 99: "Refused"},
        "same": {1: "One", 97: "No answer", 98: "No answer"},
        "wait": {999: "Not recorded"},
        "short": {"yes": "Yes", "ref": "Refused"},
        "nine": {"refused": "Would not say", "other": "Something else"},
        "wide": {"refused": "Would not say", "refused" + "x" * 20: "Twenty"},
        # pyreadstat cuts this to 120 bytes, in the middle of a letter.
        "longest": {"refused": "x" + "é" * 100},
    },
    missing_ranges={
        "answer": [98, 99],
        "same": [97, 98],
        "wait": [{"lo": 900, "hi": 999}, -1],
        "low": [{"lo": float("-inf"), "hi": -0.5}],
        "short": ["ref", "dk"],
        "nine": ["refused"],
        "wide": ["refused", "don't"],
        "longest": ["refused"],
    },
)

record = {
    "source": f"pyreadstat {version('pyreadstat')}",
    "files": {name: describe(path) for name, path in FILES.items()},
}
text = json.dumps(record, ensure_ascii=False, indent=1) + "\n"
(HERE / "expected.json").write_text(text, encoding="utf-8", newline="\n")
