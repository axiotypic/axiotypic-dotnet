#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:property PublishAot=false
#:property AssemblyName=Axiotypic.Numerics.SciPyComparison
#:project ../../src/Axiotypic.Statistics/Axiotypic.Statistics.csproj
#:include ../../../eng/benchmarks/*.cs
#:include ../../../eng/benchmarks/suite/*.cs
#:include Cases/*.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Benchmarking.Suite;
using Axiotypic.Numerics.LinearAlgebra;

var directory = (string)AppContext.GetData("EntryPointFileDirectoryPath")!;
return new SuiteProgram(directory, "SciPy", typeof(LeastSquares).Assembly).Run(args);
