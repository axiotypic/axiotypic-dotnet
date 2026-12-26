#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:property PublishAot=false
#:include Comparison.cs
#:include Results.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using FilePerformance;

var root = (string)AppContext.GetData("EntryPointFileDirectoryPath")!;
foreach (var profile in args.Length == 0 ? ["observations"] : args)
{
    Comparison.Measure(Path.Combine(root, "artifacts"), profile);
}
