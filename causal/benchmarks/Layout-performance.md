# Causal diagram layout benchmarks

These measurements cover the layered layout in [Axiotypic.Causal.Plot](../src/Axiotypic.Causal.Plot/README.md). The
first part gives its time. The second compares its crossings with those of Graphviz.

## Time

`LayoutBenchmarks` measures one call to `DagDiagram.Layout`, which also draws the picture and writes the summary. The
graphs have about three arrows for every two variables. Between 15% and 36% of the arrows skip a layer.

| Variables | Arrows | Mean | StdDev | Allocated |
| ---: | ---: | ---: | ---: | ---: |
| 10 | 13 | 0.18 ms | 0.01 ms | 298 KB |
| 36 | 56 | 5.8 ms | 0.3 ms | 7,096 KB |
| 100 | 155 | 53 ms | 5.6 ms | 54,834 KB |

These measurements come from the [original benchmark][baseline] on .NET 11.0.1, on a shared x64 Linux virtual machine
with four 2.1 GHz Intel Xeon processors. The first call in a process took about 0.2 s, including compilation. To measure
the current layout, run this command from the repository root.

```shell
dotnet run --project causal/benchmarks/Axiotypic.Causal.Benchmarks -c Release -- --filter '*Layout*' --inProcess --iterationCount 15 --warmupCount 6
```

The time depends more on how many layers the arrows skip than on the number of variables. Of the graphs in the next
section, the one with 14 variables and 69 arrows took 73 ms. The one with 36 variables and 60 arrows took 7 ms. A graph
with 50 variables and 300 arrows took 0.5 s with the search limit. Without it, that graph did not finish in 30 s.

## Crossings

[Compare.cs](LayoutComparison/Compare.cs) draws the example graphs that come with
[DAGitty](https://github.com/jtextor/dagitty) and counts the points where two arrows cross. It draws each graph on the
page our layout chooses. It gives `dot` the same graph, node sizes and gaps. It approximates each cubic segment of
the curves from `dot` with 16 straight lines before counting crossings. One of DAGitty's eleven examples has
two-headed arrows, so the script leaves it out.

The table is for DAGitty 0.3-4 and Graphviz 2.43.0, with the variables declared in the order of DAGitty's file.

| Graph | Variables | Arrows | Our crossings | `dot` crossings |
| --- | ---: | ---: | ---: | ---: |
| Extended confounding triangle | 5 | 7 | 0 | 0 |
| Small model with mediator | 4 | 5 | 0 | 0 |
| Many variables but few paths | 17 | 19 | 0 | 0 |
| Sebastiani et al., 2005 | 36 | 60 | 13 | 31 |
| Polzer et al., 2012 | 14 | 69 | 180 | 207 |
| Schipf et al., 2010 | 7 | 14 | 3 | 3 |
| Shrier & Platt, 2008 | 13 | 19 | 0 | 0 |
| Acid & de Campos, 1996 | 18 | 22 | 0 | 0 |
| Thoemmes, 2013 | 13 | 14 | 0 | 0 |
| van Kampen, 2014 | 12 | 24 | 3 | 2 |
| Total | 139 | 253 | 199 | 243 |

Both programs start from the declaration order, so another order gives other totals. Over eight random orders, our total
ranged from 194 to 210 and that of `dot` from 217 to 246. Ours was lower in each order.

To repeat the comparison, install R, its `dagitty` package and Graphviz. The script reads the graphs from the installed
package. This repository holds no copy of them, because DAGitty uses the GPL.

```shell
dotnet run --file causal/benchmarks/LayoutComparison/Compare.cs -c Release --
```

Add a whole number, such as `1`, to shuffle the order in which each graph declares its variables and arrows. The range
above is for the numbers 1 to 8.

[baseline]: https://github.com/axiotypic/axiotypic-dotnet/tree/016032d87a00342ddd2daca35b48fe301801159816fb040587c3c05ff20f0055/causal/benchmarks
