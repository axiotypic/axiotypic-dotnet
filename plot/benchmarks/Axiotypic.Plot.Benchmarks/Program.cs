// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Plot.Benchmarks;
using BenchmarkDotNet.Running;

if (args is ["--cancellation"])
{
    CancellationMeasurements.Run();
    return;
}

BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args);
