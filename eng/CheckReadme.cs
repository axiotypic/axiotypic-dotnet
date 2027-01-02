#!/usr/bin/env -S dotnet --
#:include ReadmeExample.cs
#:property IsPackable=false
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// Checks that the C# code in the repository's README is the code of the sample that the tests run. The lint workflow
// runs this, because CI does not start a build when only Markdown changes.

using Axiotypic.Engineering;

var eng = (string)AppContext.GetData("EntryPointFileDirectoryPath")!;
var root = Path.GetFullPath(Path.Combine(eng, ".."));
var readme = Path.Combine(root, "README.md");
var sample = Path.Combine(root, "causal", "samples", "TutoringTrial", "TutoringTrial.cs");
var difference = ReadmeExample.FindDifference(File.ReadAllLines(readme), File.ReadAllLines(sample));
if (difference is not null)
{
    Console.Error.WriteLine($"error: The C# code in {readme} differs from {sample}. {difference}");
    return 1;
}

Console.WriteLine($"The C# code in {readme} is the code of {sample}.");
return 0;
