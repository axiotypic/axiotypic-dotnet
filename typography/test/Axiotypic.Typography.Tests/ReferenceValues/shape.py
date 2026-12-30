"""Check or regenerate the glyph runs, advances and outlines that HarfBuzz gives for the test fonts.

Run from this directory:

    uv run --locked shape.py            # compare, exit 1 on any difference
    uv run --locked shape.py --write    # rewrite the recorded values in place

Each case keeps its authored text, script, direction, language and features. Only its
"glyphs" array is computed. A row is glyph ID, UTF-16 cluster start, x advance, x offset
and y offset in font design units, in HarfBuzz output order.

README.md describes the other two files, glyphs.json and outlines.json.
"""

import argparse
import hashlib
import json
import re
import sys
from itertools import zip_longest
from pathlib import Path

import uharfbuzz as hb

HARFBUZZ = "15.0.0"
REFERENCE = "HarfBuzz 15.0.0 via uharfbuzz 0.57.0"
HERE = Path(__file__).resolve().parent
FONTS = HERE.parent / "Fonts"
CASES = [HERE / "shaping-cases.json", HERE / "feature-cases.json"]
GROUPS = ("cases", "additionalCases")
GLYPHS = re.compile(r'"glyphs":\[(?:\[[0-9, -]+\](?:, *)?)*\]')

# The outlines to record in full. They include a space, a letter with a hole, an accented letter, a letter whose first
# point is off the curve (506), other scripts and a script N from the mathematical font.
FULL = {
    "DejaVuSans.ttf": [3, 36, 506],
    "Inter-Regular.ttf": [2],
    "NotoSans-Regular.ttf": [3, 36, 171],
    "NotoSansArabic-Regular.ttf": [100],
    "NotoSansDevanagari-Regular.ttf": [100],
    "NotoSansHebrew-Regular.ttf": [20],
    "NotoSansMath-Regular.ttf": [1347],
}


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


def load_fonts():
    """Open every test font after checking its recorded hash and number of glyphs."""
    fonts = {}
    for entry in json.loads((FONTS / "fonts.json").read_text(encoding="utf-8"))["fonts"]:
        # The library that ships a font holds the only copy, so its entry has a path.
        data = (FONTS / entry.get("path", entry["file"])).read_bytes()
        digest = hashlib.sha256(data).hexdigest().upper()
        if digest != entry["sha256"]:
            sys.exit(f"{entry['file']} has SHA-256 {digest}, expected {entry['sha256']}.")
        face = hb.Face(data)
        if face.glyph_count != entry["glyphs"]:
            sys.exit(f"{entry['file']} has {face.glyph_count} glyphs, expected {entry['glyphs']}.")
        # The default scale is the em size, so results stay in design units.
        fonts[entry["file"]] = (digest, hb.Font(face))
    return fonts


def process_cases(path, fonts, write):
    """Compare one case file with HarfBuzz. Return the number of differing cases."""
    source = path.read_text(encoding="utf-8")
    document = json.loads(source)
    default_language = document.get("language", "und")
    computed = []
    differences = 0
    for entry in document["fonts"]:
        digest, font = fonts[entry["file"]]
        if entry["sha256"] != digest:
            sys.exit(f"{path.name} records another SHA-256 for {entry['file']}.")
        if "unitsPerEm" in entry and font.face.upem != entry["unitsPerEm"]:
            sys.exit(f"{entry['file']} has {font.face.upem} units per em, expected {entry['unitsPerEm']}.")
        # Keep file order so each computed row goes back to the case that supplied it.
        for group, cases in entry.items():
            if group not in GROUPS:
                continue
            for case in cases:
                rows = shape(font, case, default_language)
                computed.append(rows)
                if rows != case["glyphs"]:
                    differences += 1
                    print(f"{path.name}: {entry['file']} {json.dumps(case['text'])} "
                          f"{case.get('language', default_language)} {case.get('features', [])}")
                    print(f"  recorded {case['glyphs']}")
                    print(f"  HarfBuzz {rows}")
                    case["glyphs"] = rows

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
        updated = "\n".join(lines)
        if json.loads(updated) != document:
            sys.exit(f"Cannot update {path} without changing the authored inputs or misplacing a glyph array.")
        path.write_text(updated, encoding="utf-8", newline="\n")

    print(f"{path.name}: {len(computed)} runs, {differences} differing")
    return differences


def outline(font, glyph):
    """Write the outline of a glyph as text that does not depend on where a reader starts each contour."""
    contours = []

    def half_units(*values):
        # A point between two others, and a glyph scaled by a half, can fall on half a unit.
        doubled = [value * 2 for value in values]
        if any(value != int(value) for value in doubled):
            sys.exit(f"Glyph {glyph} has a coordinate that is not a multiple of half a unit.")
        return tuple(int(value) for value in doubled)

    def move(x, y, _):
        contours.append([half_units(x, y)])

    def line(x, y, _):
        contours[-1].append(half_units(x, y))

    def quadratic(control_x, control_y, x, y, _):
        contours[-1].append(half_units(control_x, control_y, x, y))

    def cubic(*_):
        sys.exit(f"Glyph {glyph} has a cubic curve, which a TrueType outline cannot hold.")

    functions = hb.DrawFuncs()
    functions.set_move_to_func(move)
    functions.set_line_to_func(line)
    functions.set_quadratic_to_func(quadratic)
    functions.set_cubic_to_func(cubic)
    functions.set_close_path_func(lambda _: None)
    font.draw_glyph(glyph, functions, None)

    written = []
    for start, *steps in contours:
        # The line that closes a contour is a step like any other. A line with no length is not a step.
        steps.append(start)
        ends = [start] + [step[-2:] for step in steps]
        steps = [step for step, before in zip(steps, ends, strict=False) if step != before]
        turned = (steps[index:] + steps[:index] for index in range(len(steps)))
        first = min(turned, default=[])
        written.append(" ".join(f"{'L' if len(step) == 2 else 'Q'}{','.join(map(str, step))}" for step in first))
    return "\n".join(written)


def join(values, count):
    """Write a JSON array with the same number of values on each line."""
    items = [json.dumps(value) for value in values]
    lines = [", ".join(items[index:index + count]) for index in range(0, len(items), count)]
    return "[\n        " + ",\n        ".join(lines) + "\n      ]"


def digest_of(text):
    """Shorten a text to 64 bits. They are plenty to notice a change, but no defense against someone who hides one."""
    return hashlib.sha256(text.encode("ascii")).hexdigest()[:16]


def character_map(font):
    """Write the glyph of every Unicode character that the font has, one on each line."""
    scalars = (scalar for scalar in range(0x110000) if not 0xD800 <= scalar <= 0xDFFF)
    return [f"{scalar:X} {glyph}" for scalar in scalars if (glyph := font.get_nominal_glyph(scalar))]


def process_glyphs(fonts, write):
    """Compare the character maps and every advance and outline. Return the number of differing glyphs."""
    tables, full = [], []
    glyphs = {}
    for file, (digest, font) in fonts.items():
        outlines = [outline(font, glyph) for glyph in range(font.face.glyph_count)]
        advances = [font.get_glyph_h_advance(glyph) for glyph in range(font.face.glyph_count)]
        digests = [digest_of(text) for text in outlines]
        characters = character_map(font)
        glyphs[file] = list(zip(advances, digests, strict=True))
        tables.append(f'    {{\n      "file": "{file}",\n      "sha256": "{digest}",\n'
                      f'      "characters": {len(characters)},\n'
                      f'      "characterMap": "{digest_of("\n".join(characters))}",\n'
                      f'      "advances": {join(advances, 20)},\n      "outlines": {join(digests, 5)}\n    }}')
        full += [{"file": file, "glyph": glyph, "contours": outlines[glyph].split("\n") if outlines[glyph] else []}
                 for glyph in FULL.get(file, [])]

    table = f'{{\n  "reference": "{REFERENCE}",\n  "fonts": [\n' + ",\n".join(tables) + "\n  ]\n}\n"
    outlines = json.dumps({"reference": REFERENCE, "outlines": full}, indent=2) + "\n"
    table_path, outlines_path = HERE / "glyphs.json", HERE / "outlines.json"

    differences = 0
    recorded = {}
    if table_path.is_file():
        for entry in json.loads(table_path.read_text(encoding="utf-8"))["fonts"]:
            # If one list is shorter, the glyphs it lacks count as different. --write can then repair the table.
            recorded[entry["file"]] = list(zip_longest(entry["advances"], entry["outlines"]))
    for file, values in glyphs.items():
        old = recorded.get(file, [])
        changed = [glyph for glyph, value in enumerate(values) if glyph >= len(old) or old[glyph] != value]
        changed += range(len(values), len(old))
        if changed:
            print(f"glyphs.json: {file} has {len(changed)} differing glyphs, starting with {changed[:10]}")
            differences += len(changed)

    # The files must match as text too. That covers the outlines in full and any font that is no longer listed.
    for path, text in ((table_path, table), (outlines_path, outlines)):
        if path.is_file() and path.read_text(encoding="utf-8") == text:
            continue
        if write:
            path.write_text(text, encoding="utf-8", newline="\n")
        elif not differences:
            print(f"{path.name} differs from what this script writes.")
            differences = 1

    print(f"glyphs.json: {sum(map(len, glyphs.values()))} glyphs, {differences} differing")
    return differences


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--write", action="store_true", help="rewrite the recorded values that differ")
    arguments = parser.parse_args()
    if hb.version_string() != HARFBUZZ:
        sys.exit(f"Expected HarfBuzz {HARFBUZZ}, found {hb.version_string()}.")
    fonts = load_fonts()
    differences = sum(process_cases(path, fonts, arguments.write) for path in CASES)
    differences += process_glyphs(fonts, arguments.write)
    if differences and not arguments.write:
        sys.exit(1)


if __name__ == "__main__":
    main()
