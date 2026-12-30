// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Statistics.Modeling;

/// <summary>Writes and reads the fields that a saved fit and a saved predictor have in common.</summary>
internal static class SavedRegression
{
    // The units of the predictors and the response are powers of two within the range of a double. A residual is a
    // double in the units of the response, so the exponent of its norm can be the sum of two such powers.
    private const int SmallestExponent = -1074;
    private const int LargestExponent = 1023;

    private static readonly (Link Link, string Family, string Name)[] s_links =
    [
        (Link.Identity, "gaussian", "identity"),
        (Link.Logit, "binomial", "logit"),
        (Link.Log, "poisson", "log"),
    ];

    private static readonly (bool IsLogExposure, string Name)[] s_offsets = [(false, "fixed"), (true, "logExposure")];

    /// <summary>Gets the fields of the solver of a Gaussian fit that <see cref="ReadSolver"/> reads.</summary>
    public static string[] SolverFields { get; } =
        ["responseOrigin", "responseExponent", "weights", "smallWeights", "origins", "exponents"];

    public static void WriteLink(Utf8JsonWriter json, Link link)
    {
        var (_, family, name) = s_links.Single(item => item.Link == link);
        json.WriteString("family", family);
        json.WriteString("link", name);
    }

    public static Link ReadLink(SavedField content)
    {
        var familyField = content.Required("family");
        var linkField = content.Required("link");
        var family = ReadWord(familyField, s_links, item => item.Family);
        var link = ReadWord(linkField, s_links, item => item.Name).Link;
        return link == family.Link ? link : throw linkField.Invalid("the link of the family");
    }

    public static string NameOffset(bool isLogExposure) =>
        s_offsets.Single(item => item.IsLogExposure == isLogExposure).Name;

    /// <summary>Reads the kind of an offset, which is true for an exposure.</summary>
    public static bool ReadOffsetKind(SavedField field, Link link)
    {
        var exposure = ReadWord(field, s_offsets, item => item.Name).IsLogExposure;
        return exposure && link != Link.Log ? throw field.Invalid("an exposure only with the log link") : exposure;
    }

    public static T ReadWord<T>(SavedField field, T[] items, Func<T, string> name) where T : struct
    {
        var text = field.Text();
        foreach (var item in items)
        {
            if (name(item) == text)
            {
                return item;
            }
        }

        throw SavedFileError.Load(SavedFileError.UnknownType, $"The word at {field.Path} is unknown.");
    }

    /// <summary>Writes the numbers that a Gaussian prediction reads, inside the object that the caller has started.</summary>
    public static void WriteSolver(SavedModelWriter writer, MultipleLinearRegressionPredictor predictor)
    {
        var estimates = predictor.Estimates;
        var p = estimates.Weights.Length;
        SavedJson.WriteFiniteNumber(writer.Json, "responseOrigin", estimates.ResponseOrigin);
        writer.Json.WriteNumber("responseExponent", estimates.ResponseExponent);
        writer.WriteArray<double>("weights", "weights", estimates.Weights, p);
        if (estimates.SmallWeights is { } small)
        {
            writer.WriteArray<double>("smallWeights", "smallWeights", small, p);
        }

        writer.WriteArray<double>("origins", "origins", predictor.Origins, p);
        writer.WriteArray<int>("exponents", "exponents", predictor.Exponents, p);
    }

    /// <summary>Reads what <see cref="WriteSolver"/> wrote. The caller checks the names of the fields.</summary>
    /// <param name="file">The file.</param>
    /// <param name="coefficients">The place of the coefficients, which are outside the solver.</param>
    /// <param name="solver">The place of the solver.</param>
    /// <param name="hasIntercept">Whether the first column is an intercept.</param>
    /// <param name="p">The number of columns.</param>
    public static MultipleLinearRegressionPredictor ReadSolver(SavedFile file, SavedField coefficients, SavedField solver,
        bool hasIntercept, int p)
    {
        var small = solver.Optional("smallWeights");
        var estimates = new LeastSquares.Estimates(FiniteArray(file, coefficients, p),
            FiniteArray(file, solver.Required("weights"), p), small is { } field ? FiniteArray(file, field, p) : null,
            solver.Required("responseOrigin").FiniteNumber(), ReadExponent(solver.Required("responseExponent"), terms: 1));
        var origins = FiniteArray(file, solver.Required("origins"), p);
        var exponentsField = solver.Required("exponents");
        var exponents = file.Values<int>(exponentsField, p).ToArray();
        if (exponents.AsSpan().ContainsAnyExceptInRange(SmallestExponent, LargestExponent))
        {
            throw SavedFileError.Load(SavedFileError.LimitExceeded, $"An exponent at {exponentsField.Path} is out of range.");
        }

        // The intercept has no scale, and a fit without one measures everything from zero.
        if (hasIntercept ? origins[0] != 0 || exponents[0] != 0
            : estimates.ResponseOrigin != 0 || Array.Exists(origins, value => value != 0))
        {
            throw solver.Invalid("origins only for predictors and a response with an intercept");
        }

        return new MultipleLinearRegressionPredictor(estimates, hasIntercept, origins, exponents);
    }

    public static void WriteResidualNorm(Utf8JsonWriter json, Scaled norm)
    {
        SavedJson.WriteFiniteNumber(json, "residualNorm", norm.Value);
        json.WriteNumber("residualExponent", norm.Exponent);
    }

    /// <summary>Reads the length of the Gaussian residuals, which is zero for a perfect fit.</summary>
    public static Scaled ReadResidualNorm(SavedField content)
    {
        var field = content.Required("residualNorm");
        var norm = new Scaled(field.FiniteNumber(), ReadExponent(content.Required("residualExponent"), terms: 2));
        return norm.Value is >= 1 and < 2 || norm == default ? norm
            : throw field.Invalid("zero, or a number from 1 to 2 and its exponent");
    }

    /// <summary>Gets the residual standard deviation, or NaN without residual degrees of freedom.</summary>
    public static double GetResidualScale(Scaled norm, int degreesOfFreedom) => degreesOfFreedom > 0
        ? Math.ScaleB(norm.Value / Math.Sqrt(degreesOfFreedom), norm.Exponent) : double.NaN;

    /// <summary>Gets the values of an array without a copy, and checks their type, shape and range.</summary>
    /// <remarks>A file refers to each array exactly once, so nothing else holds these values and a fit can keep them.</remarks>
    public static ReadOnlyMemory<double> Finite(SavedFile file, SavedField field, params ReadOnlySpan<int> shape) =>
        Finite<double>(file, field, shape);

    /// <summary>Does the same for an array of another type.</summary>
    public static ReadOnlyMemory<T> Finite<T>(SavedFile file, SavedField field, params ReadOnlySpan<int> shape)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        var values = file.Values<T>(field, shape);
        return values.IsEmpty || TensorPrimitives.IsFiniteAll(values.Span) ? values : throw field.Invalid("finite numbers");
    }

    private static double[] FiniteArray(SavedFile file, SavedField field, params ReadOnlySpan<int> shape) =>
        Finite(file, field, shape).ToArray();

    /// <summary>Reads an exponent that is the sum of a number of powers of two, each within the range of a double.</summary>
    private static int ReadExponent(SavedField field, int terms)
    {
        var exponent = field.Integer<int>();
        return exponent >= terms * SmallestExponent && exponent <= terms * LargestExponent ? exponent
            : throw SavedFileError.Load(SavedFileError.LimitExceeded, $"The exponent at {field.Path} is out of range.");
    }
}
