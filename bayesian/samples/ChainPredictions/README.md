# Trace an expected response

The [C#](ChainPredictions.cs) and [F#](ChainPredictions.fsx) programs use a
[fixed record](../../test/Axiotypic.Statistics.Bayesian.Tests/ReferenceValues/netmc/shifted.json) so you can check the
location of one divergence by hand.

## Run the sample

Run either command from the repository root with the SDK in `global.json`. Both build the local libraries as needed.

```shell
dotnet run --file bayesian/samples/ChainPredictions/ChainPredictions.cs -c Release --
dotnet fsi --exec bayesian/samples/ChainPredictions/ChainPredictions.fsx
```

Both programs print the retained transitions and write `artifacts/plots/ChainPredictions.svg`. To use another
directory, pass its path after `--` in the C# command or after the script name in the F# command.

## Read the trace

Chain and draw numbers start at zero. The expected response is twice the recorded level plus one. At draw 3 in
chain 1, the level is 14, so the point belongs at 29. The largest response is 35 at draw 7. Only the transition
at draw 3 in chain 1 diverged.

![Two shifted traces with one divergence at retained draw 3 in chain 1](ChainPredictions.png)

| Chain | Retained draw | Expected response | Diverged | Energy | Termination |
| ---: | ---: | ---: | --- | --- | --- |
| 0 | 3 | 9 | no | unavailable | unavailable |
| 1 | 3 | 29 | yes | unavailable | unavailable |
| 1 | 7 | 35 | no | unavailable | unavailable |

Read `fit.Trace(next).Rows` without Plot, or pass the trace to `BayesPlots.Trace`. The panels share axes and exclude
initialization and warm-up. The SVG description gives the draw and response for an isolated divergence. The marker
follows the recorded transition even if you relax the limit on divergences.

The sampling check below the table gives nine warnings of two kinds. Read them separately.

- **Seven warnings report a problem.** With the default limits, the divergence accounts for one warning. The
  shifted chains also raise rank R-hat, bulk ESS and tail ESS warnings for both the fitted level and the expected
  response. These six warnings describe the chains as a whole.
- **Two warnings say that a check could not run.** The file lacks the energies and termination reasons that the energy
  and depth-limit checks need. The sampling check cannot pass even if you relax every limit.

Inspect the original fit before any importance selection loses the time order.
