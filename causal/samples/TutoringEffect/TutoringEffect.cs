#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Causal.Regression/Axiotypic.Causal.Regression.csproj
#:include ../TutoringStudy.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Causal.Regression;

var result = TutoringStudy.Compare().FitGlm();
result.Fit.GetFitOrThrow();

foreach (var row in result.Summary)
{
    Console.WriteLine(FormattableString.Invariant($"{row.Measure} {row.Value:F2}"));
}

var difference = result.Summary[2];
Console.WriteLine(FormattableString.Invariant($"Standard error {result.StandardError:F7}"));
Console.WriteLine(FormattableString.Invariant($"95% confidence interval [{difference.Lower:F7}, {difference.Upper:F7}]"));
