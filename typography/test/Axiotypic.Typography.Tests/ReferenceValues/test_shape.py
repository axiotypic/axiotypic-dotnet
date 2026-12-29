"""Checks for the optional reference writer. Run with uv run --locked python -m unittest."""

import json
import tempfile
import unittest
from pathlib import Path

import shape


class ReferenceWriterTests(unittest.TestCase):
    def test_glyph_arrays_follow_their_cases_in_either_group_order(self):
        fonts = shape.load_fonts()
        name = "DejaVuSans.ttf"
        digest, _ = fonts[name]
        source = f"""{{"fonts":[{{"file":"{name}","sha256":"{digest}",
"additionalCases":[{{"text":"AB","script":"latn","direction":"ltr","glyphs":[[0,0,0,0,0]]}}],
"cases":[{{"text":"A","script":"latn","direction":"ltr","glyphs":[[0,0,0,0,0]]}}]}}]}}"""

        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "cases.json"
            path.write_text(source, encoding="utf-8")
            self.assertEqual(2, shape.process_cases(path, fonts, write=True))
            entry = json.loads(path.read_text(encoding="utf-8"))["fonts"][0]
            self.assertEqual(2, len(entry["additionalCases"][0]["glyphs"]))
            self.assertEqual(1, len(entry["cases"][0]["glyphs"]))
            self.assertEqual(0, shape.process_cases(path, fonts, write=False))
