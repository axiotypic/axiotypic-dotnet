#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:property PublishAot=false
#:property AssemblyName=Axiotypic.Numerics.SciPyComparison
#:project ../../src/Axiotypic.Numerics/Axiotypic.Numerics.csproj
#:project ../../src/Axiotypic.Statistics/Axiotypic.Statistics.csproj
#:include ../../../eng/benchmarks/*.cs
#:include ../../../eng/benchmarks/suite/*.cs
#:include Cases/*.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Benchmarking.Suite;

var directory = (string)AppContext.GetData("EntryPointFileDirectoryPath")!;
return new SuiteProgram(directory, "SciPy").Run(args);
