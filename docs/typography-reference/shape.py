"""Check or regenerate the recorded HarfBuzz glyph runs.

Run from this directory, with the pinned font files in one local directory:

    uv run --locked shape.py <fonts>            # compare, exit 1 on any difference
    uv run --locked shape.py <fonts> --write    # rewrite the glyph arrays in place

Each case keeps its authored text, script, direction, language and features. Only its
"glyphs" array is computed. A row is glyph ID, UTF-16 cluster start, x advance, x offset
and y offset in font design units, in HarfBuzz output order.
"""

import argparse
import hashlib
import json
import re
import sys
from pathlib import Path

import uharfbuzz as hb

HARFBUZZ = "15.0.0"
DOCS = Path(__file__).resolve().parent.parent
FILES = [DOCS / "typography-shaping-cases.json", DOCS / "typography-hybrid" / "cases.json"]
GROUPS = ("cases", "additionalCases")
GLYPHS = re.compile(r'"glyphs":\[\[.*\]\]')


def shape(font, case, default_language):
    """Shape one run and return its rows with UTF-16 cluster starts."""
    text = case["text"]
    starts, offset = [], 0
    for character in text:
        starts.append(offset)
        offset += 2 if ord(character) > 0xFFFF else 1

    buffer = hb.Buffer()
    # Clusters are scalar indices here. They map to UTF-16 offsets below.
    buffer.add_codepoints([ord(character) for character in text])
    buffer.direction = case["direction"]
    buffer.script = case["script"]
    buffer.language = case.get("language", default_language)
    features = {}
    for setting in case.get("features", []):
        tag, value = setting.split("=")
        features[tag] = int(value)
    hb.shape(font, buffer, features)
    return [
        [info.codepoint, starts[info.cluster], position.x_advance, position.x_offset, position.y_offset]
        for info, position in zip(buffer.glyph_infos, buffer.glyph_positions, strict=True)
    ]


def load_font(directory, entry):
    """Open a pinned face after checking the recorded hash and em size."""
    path = directory / entry["file"]
    if not path.is_file():
        sys.exit(f"Missing pinned font {path}.")
    data = path.read_bytes()
    digest = hashlib.sha256(data).hexdigest().upper()
    if digest != entry["sha256"]:
        sys.exit(f"{path} has SHA-256 {digest}, expected {entry['sha256']}.")
    face = hb.Face(data)
    if "unitsPerEm" in entry and face.upem != entry["unitsPerEm"]:
        sys.exit(f"{path} has {face.upem} units per em, expected {entry['unitsPerEm']}.")
    # The default scale is the em size, so results stay in design units.
    return hb.Font(face)


def process(path, directory, write):
    """Compare one file with HarfBuzz. Return the number of differing cases."""
    source = path.read_text(encoding="utf-8")
    document = json.loads(source)
    default_language = document.get("language", "und")
    computed = []
    differences = 0
    for entry in document["fonts"]:
        font = load_font(directory, entry)
        for group in GROUPS:
            for case in entry.get(group, []):
                rows = shape(font, case, default_language)
                computed.append(rows)
                if rows != case["glyphs"]:
                    differences += 1
                    print(f"{path.name}: {entry['file']} {json.dumps(case['text'])} "
                          f"{case.get('language', default_language)} {case.get('features', [])}")
                    print(f"  recorded {case['glyphs']}")
                    print(f"  HarfBuzz {rows}")

    if write and differences:
        # Every case sits on one line. Replace only its glyph array, so the authored
        # inputs, their escapes and the layout stay as they are.
        lines = source.split("\n")
        targets = [index for index, line in enumerate(lines) if GLYPHS.search(line)]
        if len(targets) != len(computed):
            sys.exit(f"{path} has {len(targets)} case lines for {len(computed)} cases.")
        for index, rows in zip(targets, computed, strict=True):
            # The replacement holds only digits, signs and punctuation, so it needs no escaping.
            compact = json.dumps(rows, separators=(",", ":"))
            lines[index] = GLYPHS.sub(f'"glyphs":{compact}', lines[index])
        path.write_text("\n".join(lines), encoding="utf-8", newline="\n")
        if json.loads(path.read_text(encoding="utf-8")) == document:
            sys.exit(f"{path} did not change after rewriting.")

    print(f"{path.name}: {len(computed)} cases, {differences} differing")
    return differences


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("fonts", type=Path, help="directory holding the pinned font files")
    parser.add_argument("--write", action="store_true", help="rewrite differing glyph arrays")
    parser.add_argument("files", nargs="*", type=Path, default=FILES, help=argparse.SUPPRESS)
    arguments = parser.parse_args()
    if hb.version_string() != HARFBUZZ:
        sys.exit(f"Expected HarfBuzz {HARFBUZZ}, found {hb.version_string()}.")
    differences = sum(process(path, arguments.fonts, arguments.write) for path in arguments.files)
    if differences and not arguments.write:
        sys.exit(1)


if __name__ == "__main__":
    main()
