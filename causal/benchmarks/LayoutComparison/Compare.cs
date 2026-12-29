#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Causal.Plot/Axiotypic.Causal.Plot.csproj
#:project ../../../commandline/src/Axiotypic.Processes/Axiotypic.Processes.csproj
#:property IsPackable=false
#:include Comparison.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// Counts the crossings in our diagrams of DAGitty's example graphs, and in the diagrams that dot draws of the same graphs.
// It needs R with the dagitty package, and Graphviz. Layout-performance.md records the results. An optional argument is
// a seed that shuffles the order in which each graph declares its variables and arrows.
await Axiotypic.Causal.Plot.Comparison.RunAsync(args).ConfigureAwait(false);
