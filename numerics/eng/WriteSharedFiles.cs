#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:property PublishAot=false
#:project ../src/Axiotypic.DataFrames.Arrow/Axiotypic.DataFrames.Arrow.csproj
#:project ../src/Axiotypic.DataFrames.Spss/Axiotypic.DataFrames.Spss.csproj
#:include ../test/Axiotypic.DataFrames.Arrow.Tests/SharedFiles.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames.Arrow;
using Axiotypic.DataFrames.Arrow.Tests;

// Write the Arrow files that the tests of .NET and of axiotypic-python both read, in the folder of the first argument.
if (args.Length != 1)
{
    Console.Error.WriteLine("Give the folder for the files, such as "
        + "numerics/test/Axiotypic.DataFrames.Arrow.Tests/Fixtures.");
    return 2;
}

var here = (string)AppContext.GetData("EntryPointFileDirectoryPath")!;
var survey = Path.Combine(here, "../samples/SpssSurvey/survey.sav");
foreach (var name in new[] { "survey", "typed", "empty", "precise" })
{
    using var file = File.Create(Path.Combine(args[0], name + ".arrow"));
    ArrowFrame.WriteFile(SharedFiles.Create(name, survey), file);
}

return 0;
