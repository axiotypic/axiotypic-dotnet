# Draw a common cause, an adjustment and an intervention

Why might students who study more get higher exam scores? Interest in the subject could affect both study time
and exam results. The first diagram shows that link. The next three use tutoring to show what changes when
we account for a common cause or give everyone the same treatment. The last one draws the tutoring graph across the page.

## Run the sample

Run [Diagram.cs](Diagram.cs) or [Diagram.fsx](Diagram.fsx) from the repository root with the SDK in `global.json`.
Both commands build the local libraries as needed.

```shell
dotnet run --file causal/samples/Diagram/Diagram.cs -c Release --
dotnet fsi causal/samples/Diagram/Diagram.fsx
```

Each program writes five SVG files to `artifacts/causal`, replacing files with the same names. It prints a description
of each and explains why the unadjusted comparison fails. To choose another directory, pass its path after `--` in the
C# command or after the script name in the F# command.

## Read the diagrams

In `interest.svg`, the dashed outline means we did not measure interest. Follow the highlighted trail from
study time back to interest, then forward to the exam result. The arrows point from cause to effect. This
path can explain an association even without a direct effect of study time on the result.

In the tutoring example, prior attainment affects both the choice of tutoring and the chance of passing.
We can measure prior attainment. Compare the three views with the nodes in the same positions.

| File | What to look for |
| --- | --- |
| `unadjusted.svg` | The highlighted path `tutoring <- prior -> passed` connects tutoring and passing through prior attainment. |
| `adjustment.svg` | The check hides `tutoring -> passed` to look for other paths. The double outline marks prior attainment, which blocks the remaining path. |
| `intervention.svg` | Giving everyone tutoring removes the influence of prior attainment on who gets tutoring. The arrow `prior -> tutoring` disappears. |

Those three views all have the same page size, which keeps their nodes in place. The layout chose the page for
`across.svg`. That diagram runs from left to right and has longer labels. The label for tutoring has a line break, and
the label for prior attainment breaks at spaces to stay within 110 units.

The adjustment check hides an arrow only for the check. It leaves the model of how tutoring affects passing
intact. The [TutoringEffect sample](../TutoringEffect/README.md) uses this graph to estimate the change in
pass probability for 200 students.
