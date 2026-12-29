#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Bayesian.Plot/Axiotypic.Statistics.Bayesian.Plot.csproj
#:include BatchFigures.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// The tests publish the program and keep the layout of the checkout, so the batches are in the same place.
var source = AppContext.GetData("EntryPointFileDirectoryPath") as string ?? AppContext.BaseDirectory;
BatchFigures.Write(Path.Combine(source, "..", "Workflow", "Batches.csv"), args.FirstOrDefault() ?? "artifacts/batches",
    CancellationToken.None);
