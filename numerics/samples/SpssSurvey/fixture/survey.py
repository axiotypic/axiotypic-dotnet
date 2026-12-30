"""Write survey.sav with pyreadstat, then record what pyreadstat reads from it.

Run `uv run survey.py` in this directory. The answers are invented.
"""

import json
from datetime import date
from importlib.metadata import version
from pathlib import Path

import pandas as pd
import pyreadstat

HERE = Path(__file__).parent
SAMPLE = HERE.parent

answers = pd.DataFrame(
    {
        "respondent": ["P01", "P02", "P03", "P04", "P05", "P06", "P07"],
        "clinic": ["A", "A", "A", "A", "B", "B", "B"],
        "satisfaction": [1, 5, 98, 99, 4, 3, None],
        "wait": [12, 30.5, 950, 999, 900, 45, None],
        "visit": [date(2024, 2, 29), date(2024, 3, 1), None, *(date(2024, 3, day) for day in (4, 5, 6, 7))],
        "größe": [171, 160.5, 182, None, 158, 165, 177],
    }
)
details = {
    "file_label": "Clinic survey",
    "column_labels": {
        "respondent": "Respondent number",
        "satisfaction": "How satisfied were you with your visit?",
        "wait": "How many minutes did you wait?",
        "größe": "Height in cm",
    },
    "variable_value_labels": {
        "satisfaction": {
            1: "Very poor",
            2: "Poor",
            3: "Fair",
            4: "Good",
            5: "Very good",
            98: "Don't know",
            99: "Refused",
        },
        "wait": {950: "Left before being seen", 999: "Not recorded"},
    },
    # Two separate codes, and every number from 900 to 999. The code 900 has no label.
    "missing_ranges": {"satisfaction": [98, 99], "wait": [{"lo": 900, "hi": 999}]},
    "variable_measure": {
        "respondent": "nominal",
        "clinic": "nominal",
        "satisfaction": "ordinal",
        "wait": "scale",
        "visit": "scale",
        "größe": "scale",
    },
}


def plain(value):
    """The value as JSON can hold it, with null for a missing one."""
    if pd.isna(value):
        return None
    return value.isoformat() if isinstance(value, date) else value


def describe(path):
    codes, meta = pyreadstat.read_sav(path, user_missing=True)
    values, _ = pyreadstat.read_sav(path)
    groups = values.groupby("clinic")["satisfaction"]
    return {
        "columns": [
            {
                "name": name,
                "question": meta.column_names_to_labels[name],
                "level": meta.variable_measure[name],
                "labels": [[code, label] for code, label in meta.variable_value_labels.get(name, {}).items()],
                "codes": [plain(value) for value in codes[name]],
                "values": [plain(value) for value in values[name]],
            }
            for name in values.columns
        ],
        "satisfactionByClinic": [
            {"clinic": clinic, "people": len(group), "answered": int(group.count()), "mean": group.mean()}
            for clinic, group in groups
        ],
    }


def write(path, **options):
    pyreadstat.write_sav(answers, path, **details, **options)
    # The header holds the time of writing in bytes 92 to 108. Fix it, so that each run writes the same file.
    data = bytearray(path.read_bytes())
    data[92:109] = b"29 Dec 2612:00:00"
    path.write_bytes(data)


# SPSS and most other programs compress a file unless told not to, so the main fixture is compressed.
write(SAMPLE / "survey.sav", row_compress=True)
write(SAMPLE / "survey-uncompressed.sav")
expected = describe(SAMPLE / "survey.sav")
assert expected == describe(SAMPLE / "survey-uncompressed.sav")

record = {"source": f"pyreadstat {version('pyreadstat')}", **expected}
text = json.dumps(record, ensure_ascii=False, indent=2) + "\n"
(HERE / "survey.json").write_text(text, encoding="utf-8", newline="\n")
