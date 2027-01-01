#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Regression/Axiotypic.Statistics.Regression.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

using var page = new ConsoleContentWriter(Console.Out);

// Each of three groups makes ten attempts at each of three ages.
var age = Series.Create([8d, 10, 12, 8, 10, 12, 8, 10, 12], name: "age");
var group = Series.Create(["A", "A", "A", "B", "B", "B", "C", "C", "C"],
    name: "group", categories: new CategorySet<string>(["A", "B", "C"]));
var hits = Series.Create([2, 3, 4, 3, 5, 7, 4, 6, 8], name: "hits");
var counts = Binomial(hits, 10).On(Intercept + (Continuous(age, Center.Mean) * Categorical(group)));
var fit = GeneralizedLinearModel.FitBinomial(counts).GetFitOrThrow();
var check = new LogitDiagnostics(fit);
page.WriteLine($"Area under the ROC curve: {check.Association.Auc:F3}");
page.WriteLine($"First row: leverage {check.Rows[0].Leverage:F3}, standardized Pearson residual {check.Rows[0].StandardizedPearson:F3}");

// Expected successes in five trials instead of ten.
var predictions = check.Predict(counts.Design, [5, 5, 5, 5, 5, 5, 5, 5, 5]);
page.WriteLine($"Expected successes of row 0 in five trials: {predictions[0].Expected:F2}");

// Compare observed and expected successes in five intervals of the predicted probability.
var calibration = Calibration.FixedBins(fit, 5);
page.WriteTable(calibration.Bins.Where(bin => bin.Trials > 0),
    new("From", bin => bin.Lower),
    new("To", bin => bin.Upper),
    new("Trials", bin => bin.Trials),
    new("Observed", bin => bin.Observed),
    new("Fitted", bin => $"{bin.Fitted:F2}"),
    new("Midpoint", bin => $"{bin.Midpoint:F2}"));
page.WriteLine($"Discrepancy: fitted {calibration.FittedDiscrepancy:F3}, midpoint {calibration.MidpointDiscrepancy:F3}");

// Leave out the first row, by one scoring step and by a new fit. Without a success, there are no changes to read.
foreach (var deletion in new[] { CaseDeletion.OneStep(fit, 0), CaseDeletion.Refit(fit, 0) })
{
    var method = deletion.IsOneStep ? "One step" : "Refit";
    if (deletion.Status == FitStatus.Success)
    {
        page.WriteLine($"{method}: the coefficient of age changes by {deletion.CoefficientChanges[1]:F5}");
    }
    else
    {
        page.WriteLine($"{method}: {deletion.Status}");
    }
}
