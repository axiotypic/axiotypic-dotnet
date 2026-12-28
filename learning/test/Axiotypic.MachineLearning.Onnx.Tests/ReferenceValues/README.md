# ONNX reference files

`check.py` checks our exported graphs with the [`onnx` package](https://pypi.org/project/onnx/). That package shares no
code with ONNX Runtime, which the .NET tests use, or with our exporter.

[`ReferenceFileTests`](../ReferenceFileTests.cs) loads each `.pipeline` file, exports it, and compares the bytes with the
`.onnx` file. What the script finds therefore holds for the current exporter. The .NET build and tests do not need Python.

## Run the check

Install [uv](https://docs.astral.sh/uv/), then run the script from this directory:

```shell
uv run --locked check.py
```

It fails if a file breaks the ONNX specification, has another version, shape or operator than we expect, or gives a
prediction outside the limit in `predictions.json`.

## Files

| Pipeline | Data |
| --- | --- |
| `ordinary.pipeline` | Three columns, one of them constant. Exported in both precisions. |
| `extreme.pipeline` | A mean of 2⁵³ + 1, which no `double` can hold, and a subnormal scale. Exported in double precision only, because single precision cannot hold that scale. |

`predictions.json` holds new rows and the predictions of our library. The data is made up.

If a change to the exporter should change the graphs, write the files again from the root of the repository. Then run
the check.

```shell
dotnet test --project learning/test/Axiotypic.MachineLearning.Onnx.Tests --explicit only --filter-method "*WriteTheFiles"
```
