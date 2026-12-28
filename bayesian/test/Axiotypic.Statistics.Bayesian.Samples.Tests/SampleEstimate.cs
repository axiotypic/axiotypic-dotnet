// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

namespace Axiotypic.Statistics.Bayesian.Samples;

/// <summary>A row of the score tables. ReferenceValues/README.md gives the error calculation.</summary>
internal sealed record SampleEstimate(double Mean, double Sd, double Lower, double Upper)
{
    public static SampleEstimate Read(string line, string label)
    {
        var fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(label, fields[0]);
        return new(Number(fields[1]), Number(fields[2]), Number(fields[3]), Number(fields[4]));
    }

    public static double Number(string field) => double.Parse(field, CultureInfo.InvariantCulture);

    public static double MeanMargin(double lower, double upper) => 5 * ((upper - lower) / 3.29) * Math.Sqrt(2.0 / 1000);

    public void CheckNetMC(double mean, double lower, double upper)
    {
        var margin = MeanMargin(lower, upper);
        Assert.Equal(mean, Mean, margin + 0.05005);
        Assert.Equal(lower, Lower, (2.12 * margin) + 0.05005);
        Assert.Equal(upper, Upper, (2.12 * margin) + 0.05005);
    }
}
