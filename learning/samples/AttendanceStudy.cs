// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.MachineLearning;
using Axiotypic.MachineLearning.Modeling;

internal static class AttendanceStudy
{
    public static ReadOnlyDataFrame Visits =>
    [
        ReadOnlySeries.Create([0d, 2, 0, 2, double.NaN], "hours"),
        ReadOnlySeries.Create([" A ", " B ", "B", "A", "A"], "site"),
        ReadOnlySeries.Create([5d, 8, 6, 7, 6], "score"),
    ];

    // SavedAttendance and ScoreBatches learn the site levels and fit the model on all five visits.
    public static FittedFrameRidge FitRidge()
    {
        var features = Features.Combine(
            Col.Named<double>("hours").ImputeMean().Standardize(),
            Col.Named<string>("site").Trim().Treatment(reference: "A"));
        return features.Then(Regressors.Ridge(penalty: 1)).Fit(Visits, Col.Named<double>("score"));
    }
}
