// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Plot;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Bayesian.Plot;

/// <summary>The figures of the C# samples, for the F# program to compare with its own.</summary>
public static class CSharpFigures
{
    /// <summary>Writes the five figures of the gallery to a directory, one SVG file each.</summary>
    public static void WriteGallery(string directory)
    {
        GalleryFigures.Write(directory, TextWriter.Null, CancellationToken.None);
    }

    /// <summary>Traces the expected response of the ChainPredictions sample in its fixed record.</summary>
    public static Figure Trace(Stream record)
    {
        var fit = ImportedPosterior.FromNetMC(record, PhiloxStreams.Scheme);
        var batch = fit.BeginUpdate();
        batch.Outcome("next", new Normal((2 * batch.Fitted("level")) + 1, 1), 1);
        return BayesPlots.Trace(fit.Trace(batch.PredictExpectedResponse(fit).Quantities.Single()));
    }
}
