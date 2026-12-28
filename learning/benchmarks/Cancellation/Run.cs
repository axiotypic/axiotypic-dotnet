#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.MachineLearning.GaussianProcesses/Axiotypic.MachineLearning.GaussianProcesses.csproj
#:project ../../src/Axiotypic.MachineLearning.Trees/Axiotypic.MachineLearning.Trees.csproj
#:include Probe.cs
#:include Cases.cs
#:property IsPackable=false
#:property PublishAot=false
#:property AllowUnsafeBlocks=true

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.MachineLearning.Benchmarks;

if (args is not (["original" or "probe", _] or ["original" or "probe", _, "smoke"]))
{
    throw new ArgumentException("Usage: Run.cs <original|probe> <results directory> [smoke]");
}

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
AppContext.SetData("Learning.Mark", (Action<string>)Probe.Mark);
Directory.CreateDirectory(args[1]);
using var output = File.CreateText(Path.Combine(args[1], args[0] + ".csv"));
output.WriteLine(Probe.Header);
var cases = new Cases(args[1], output, args[0] == "probe", args.Length == 3);
cases.Predictions();
cases.Trees();
Console.WriteLine($"Verified {cases.Verified} results.");
