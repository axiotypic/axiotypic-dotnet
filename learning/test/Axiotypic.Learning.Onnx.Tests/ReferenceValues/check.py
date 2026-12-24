"""Checks the exported graphs with the onnx package, which shares no code with ONNX Runtime or with our exporter.

The package reads each file, checks it against the ONNX specification and infers every shape. Its reference evaluator
then runs the graph in NumPy, and this script compares the results with the predictions that our library recorded.
"""

import json
from importlib.metadata import version
from pathlib import Path

import numpy as np
import onnx
from onnx.reference import ReferenceEvaluator

FOLDER = Path(__file__).parent
OPERATORS = {"Sub", "Div", "MatMul", "Add"}


def shape(value):
    return [dim.dim_param or dim.dim_value for dim in value.type.tensor_type.shape.dim]


def expect(condition, message):
    if not condition:
        raise SystemExit(f"Failed: {message}")


print(f"onnx {version('onnx')}, numpy {version('numpy')}")
cases = json.loads((FOLDER / "predictions.json").read_text(encoding="utf-8"))
expect({case["graph"] for case in cases} == {path.name for path in FOLDER.glob("*.onnx")}, "the list of files")
for case in cases:
    name = case["graph"]
    model = onnx.load(FOLDER / name)
    onnx.checker.check_model(model, full_check=True)
    expect(model.ir_version == 8, f"the IR version of {name}")
    expect([(item.domain, item.version) for item in model.opset_import] == [("", 13)], f"the operator set of {name}")
    expect(all(node.domain == "" and node.op_type in OPERATORS for node in model.graph.node), f"an operator of {name}")
    rows = np.array(case["rows"], dtype=np.float32 if ".single." in name else np.float64)
    expect(shape(model.graph.input[0]) == ["N", rows.shape[1]], f"the input of {name}")
    expect(shape(model.graph.output[0]) == ["N", 1], f"the output of {name}")

    evaluator = ReferenceEvaluator(model)
    expected = np.array(case["predictions"])
    worst = 0.0
    # All rows together, then the first one alone.
    for count in (len(rows), 1):
        (actual,) = evaluator.run(None, {"features": rows[:count]})
        expect(actual.shape == (count, 1) and actual.dtype == rows.dtype, f"the result of {name}")
        errors = np.abs(actual[:, 0].astype(np.float64) - expected[:count]) / (1 + np.abs(expected[:count]))
        # Python's max can drop NaN, so check each batch before it.
        expect(np.isfinite(errors).all(), f"{name} gives a result that is not finite")
        worst = max(worst, float(errors.max()))

    expect(worst <= case["limit"], f"{name} has an error of {worst:.2e}, above {case['limit']:.0e}")
    operators = " ".join(node.op_type for node in model.graph.node)
    print(f"{name}: {operators}. Largest error {worst:.2e}, limit {case['limit']:.0e}")
