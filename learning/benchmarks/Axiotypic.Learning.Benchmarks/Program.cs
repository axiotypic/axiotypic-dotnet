// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Learning.Benchmarks;
using BenchmarkDotNet.Running;

if (args is ["--tree", ..])
{
    TreeComparison.Run(args);
    return;
}

BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args);
