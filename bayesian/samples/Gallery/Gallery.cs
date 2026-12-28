#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Bayesian.Plot/Axiotypic.Bayesian.Plot.csproj
#:include GalleryFigures.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

GalleryFigures.Write(args.FirstOrDefault() ?? "artifacts/plots", Console.Out, CancellationToken.None);
