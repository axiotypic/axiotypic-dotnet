// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.Benchmarks;
using BenchmarkDotNet.Running;

if (args is ["--pearson-pairings"])
{
    PearsonPairingsComparison.Run();
    return;
}

BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args);
