"""Reads and writes the layout of a saved file, so that a test can change one part and keep the checksum correct."""

import hashlib
import json
from pathlib import Path

import numpy as np
import pytest

FILES = Path(__file__).parent / "files"
EXPECTED = json.loads((FILES / "expected.json").read_text(encoding="utf-8"))


def pytest_addoption(parser):
    parser.addoption("--sampling-grid", help="Directory written by SamplingWarnings.cs --grid")


class SavedFile:
    """The parts of a file. This is separate from the code under test, and it checks nothing."""

    def __init__(self, name):
        data = (FILES / f"{name}.axiotypic").read_bytes()
        length = int.from_bytes(data[:8], "little")
        header = json.loads(data[8 : 8 + length])
        self.metadata = header.pop("__metadata__")
        self.arrays = {
            key: [entry["dtype"], entry["shape"], data[8 + length :][slice(*entry["data_offsets"])]]
            for key, entry in header.items()
        }
        self.manifest = json.loads(self.arrays.pop("manifest")[2])
        del self.arrays["sha256"]

    @property
    def content(self):
        return self.manifest["content"]

    def values(self, name):
        """Returns a copy of the values of an array of numbers with 64 bits."""
        return np.frombuffer(self.arrays[name][2], "<f8").copy()

    def body(self, manifest=None, change_header=None):
        manifest = _pad(json.dumps(self.manifest).encode() if manifest is None else manifest)
        arrays = {"manifest": ["U8", [len(manifest)], manifest], **self.arrays, "sha256": ["U8", [32], bytes(32)]}
        header = {"__metadata__": self.metadata}
        position = 0
        for name, (dtype, shape, data) in arrays.items():
            header[name] = {"dtype": dtype, "shape": shape, "data_offsets": [position, position + len(data)]}
            position += len(data)
        if change_header:
            header = change_header(header) or header
        text = _pad(header if isinstance(header, bytes) else json.dumps(header).encode())
        return len(text).to_bytes(8, "little") + text + b"".join(data for _, _, data in arrays.values())[:-32]

    def write(self, path, **changes):
        write_with_checksum(path, self.body(**changes))
        return path


def _pad(data):
    return data + b" " * (-len(data) % 8)


def write_with_checksum(path, body):
    path.write_bytes(body + hashlib.sha256(body).digest())


@pytest.fixture
def path(tmp_path):
    return tmp_path / "changed.axiotypic"
