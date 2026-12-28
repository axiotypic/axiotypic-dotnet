#!/usr/bin/env -S dotnet --
#:project ../../../src/Axiotypic.Bayesian.Plot/Axiotypic.Bayesian.Plot.csproj
#:include BatchFigures.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

var source = (string)AppContext.GetData("EntryPointFileDirectoryPath")!;
BatchFigures.Write(Path.Combine(source, "..", "Batches.csv"), args.FirstOrDefault() ?? "artifacts/batches",
    CancellationToken.None);
