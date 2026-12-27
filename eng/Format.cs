#!/usr/bin/env -S dotnet --
#:include SolutionFormatter.cs
#:property IsPackable=false
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using Axiotypic.Engineering;

var eng = (string)AppContext.GetData("EntryPointFileDirectoryPath")!;
var root = Path.GetFullPath(Path.Combine(eng, ".."));
return SolutionFormatter.Run(root, args, arguments =>
    Process.Run(new ProcessStartInfo("dotnet", arguments) { WorkingDirectory = root }).ExitCode);
