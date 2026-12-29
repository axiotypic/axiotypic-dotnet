// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>Describes fits as tables. Every number comes from a public member of the fit.</summary>
internal static class FitContent
{
    private const double Level = 0.95;

    // A smaller p-value says no more than this, and "0" would be wrong.
    private const double SmallestPValue = 0.0001;

    private const string UsualErrors = "Standard errors: usual, which assume independent rows and the variance of the model.";

    public static RichContent Describe(RegressionFit fit, ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return Describe(fit, index => fit switch
        {
            GaussianFit gaussian => Row(gaussian.GetCoefficientTest(index)),
            CountFit count => Row(count.GetCoefficientTest(index)),
        }, UsualErrors, options);
    }

    public static RichContent Describe(RobustInference inference, RegressionFit fit, ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return Describe(fit, index =>
        {
            var test = inference.GetCoefficientTest(index);
            return new(test.Estimate, test.StandardError, test.Statistic, test.DegreesOfFreedom, test.PValue,
                test.GetConfidenceInterval(Level));
        }, $"Standard errors: {inference.Method.Name}, which {inference.Method.Assumptions}.", options);
    }

    public static RichContent Describe(MixedModelFit fit, ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var family = fit.Summary.Link switch
        {
            Link.Identity => "Gaussian",
            Link.Logit => "binomial",
            _ => "Poisson",
        };
        List<RichText> notes = [options.Text($"{fit.ObservationCount} rows, fitted by {MethodName()}.")];
        Block[] warnings;
        CoefficientRow[] rows;
        if (fit.Satterthwaite is not { } outcome)
        {
            warnings = SingularWarning(testsAreMissing: false);
            rows = WithoutTests();
            notes.Add("There are no tests or intervals, because the library has none for a mixed model of counts.");
        }
        else if (outcome.Problem is { } problem)
        {
            // Rounding that could change a test can also change the error that it divides by.
            rows = problem is SmallSampleProblem.LostDigits ? WithoutErrors(fit.Coefficients) : WithoutTests();
            warnings = problem is SmallSampleProblem.Singular ? SingularWarning(testsAreMissing: true)
                : [Missing(null, SatterthwaiteInference.Describe(problem), rows[0].StandardError is null)];
        }
        else
        {
            (rows, warnings) = Evaluate(fit.Schema, index =>
            {
                var test = fit.GetCoefficientTest(index);
                return new(test.Estimate, test.StandardError, test.Statistic, test.DegreesOfFreedom, test.PValue,
                    test.GetConfidenceInterval(Level));
            }, StandardErrorAlone);
            AddTestNotes(notes, rows, options);
            notes.Add("Each test has its own degrees of freedom (df), from Satterthwaite's method.");
        }

        if (Array.Exists(rows, row => row.StandardError is not null))
        {
            notes.Add((fit.CovarianceMethod, fit.Summary.Link) switch
            {
                (MixedCovarianceMethod.Curvature, _) => "Standard errors: from the curvature of the log likelihood, which includes the uncertainty of the variances of the groups.",
                (_, Link.Identity) => "Standard errors: usual, which take the estimated variances of the groups as known.",
                _ => "Standard errors: from the formula that takes the estimated variances of the groups as known. They can be too small if groups have few observations.",
            });
        }

        var content = RichContent.Create(warnings).Add(
            Coefficients($"Coefficients of a {family} mixed model, {Scale(fit.Summary.Link)}", fit.Schema, rows, notes, options));
        return fit.Varying.Count == 0 ? content : content.Add(Deviations(fit, options));

        RichText MethodName() => fit.Method switch
        {
            MixedModelMethod.MaximumLikelihood => "maximum likelihood",
            MixedModelMethod.RestrictedMaximumLikelihood => "restricted maximum likelihood (REML)",
            MixedModelMethod.AdaptiveQuadrature => options.Text($"adaptive quadrature with {fit.QuadratureOrder} nodes"),
            _ => "the Laplace approximation",
        };

        CoefficientRow[] WithoutTests() => [.. Enumerable.Range(0, fit.Rank).Select(StandardErrorAlone)];

        CoefficientRow StandardErrorAlone(int index) => new(fit.Coefficients[index], Math.Sqrt(fit.Covariance[index, index]));

        Block[] SingularWarning(bool testsAreMissing)
        {
            if (!fit.IsSingular)
            {
                return [];
            }

            var names = string.Join(", ", fit.Varying.Where(block => block.IsSingular).Select(block => $"'{block.Groups.Name}'").Distinct());
            return [new CalloutBlock(CalloutKind.Warning,
                $"The fit is singular. The estimated covariance for {names} has a variance near zero, or terms that are almost perfectly correlated.{(testsAreMissing ? $" So Satterthwaite's method gives no tests or intervals. {SatterthwaiteInference.SingularAdvice}" : "")}")];
        }
    }

    private static CoefficientRow Row(TTestResult test) => new(test.Estimate, test.StandardError, test.Statistic,
        test.DegreesOfFreedom, test.PValue, test.GetConfidenceInterval(Level));

    private static CoefficientRow Row(MarginalEstimate test) => new(test.Estimate, test.StandardError, test.Statistic,
        test.DegreesOfFreedom, test.PValue, test.GetConfidenceInterval(Level));

    private static RichContent Describe(RegressionFit fit, Func<int, CoefficientRow> test, string errors, ContentOptions options)
    {
        var (rows, warnings) = Evaluate(fit.Schema, test, index => new(fit.Coefficients[index]));
        List<RichText> notes = [options.Text($"{fit.ObservationCount} rows, {fit.DegreesOfFreedom} residual {DegreesOfFreedom(fit.DegreesOfFreedom)}.")];
        AddTestNotes(notes, rows, options);
        if (Array.Find(rows, row => row.Statistic is not null) is { Statistic: not null } tested)
        {
            // Every test of these fits has the same reference distribution.
            notes.Add(tested.DegreesOfFreedom is { } degrees
                ? options.Text($"Tests use a t distribution with {degrees} {DegreesOfFreedom(degrees)} (df).")
                : "Tests use a normal distribution, which has no degrees of freedom.");
        }

        if (Array.Exists(rows, row => row.StandardError is not null))
        {
            notes.Add(errors);
        }

        var family = fit switch
        {
            GaussianFit => "Gaussian",
            BinomialFit => "binomial",
            PoissonFit => "Poisson",
        };
        return RichContent.Create(warnings).Add(
            Coefficients($"Coefficients of a {family} fit, {Scale(fit.Summary.Link)}", fit.Schema, rows, notes, options));
    }

    /// <summary>Tests each coefficient. If the fit refuses a test, the row has less in it, and a warning gives the reason.</summary>
    private static (CoefficientRow[] Rows, Block[] Warnings) Evaluate(DesignSchema schema, Func<int, CoefficientRow> test,
        Func<int, CoefficientRow> otherwise)
    {
        var rows = new CoefficientRow[schema.ColumnCount];
        var refused = new List<(string Term, string Reason)>();
        for (var i = 0; i < rows.Length; i++)
        {
            try
            {
                rows[i] = test(i);
            }
            catch (Exception exception) when (exception is InvalidOperationException or OverflowException or ArgumentException)
            {
                rows[i] = otherwise(i);
                refused.Add((schema.Columns[i].DisplayName, exception is ArgumentException
                    ? "Its variance is not a positive, finite number." : exception.Message));
            }
        }

        var hasErrors = Array.TrueForAll(rows, row => row.StandardError is not null);
        return (rows, [.. refused.GroupBy(item => item.Reason, StringComparer.Ordinal).Select(group =>
            Missing(group.Count() == rows.Length ? null : string.Join(", ", group.Select(item => $"'{item.Term}'")), group.Key, !hasErrors))]);
    }

    private static CoefficientRow[] WithoutErrors(CoefficientVector coefficients) =>
        [.. Enumerable.Range(0, coefficients.Length).Select(index => new CoefficientRow(coefficients[index]))];

    private static CalloutBlock Missing(string? terms, string reason, bool alsoErrors) => new(CalloutKind.Warning,
        $"There are no {(alsoErrors ? "standard errors, " : "")}tests or intervals{(terms is null ? "" : $" for {terms}")}. {reason}");

    private static void AddTestNotes(List<RichText> notes, CoefficientRow[] rows, ContentOptions options)
    {
        if (Array.Exists(rows, row => row.Limits is not null))
        {
            notes.Add(options.Text($"Lower and Upper are the limits of a {Level * 100:0.##}% confidence interval."));
        }
    }

    private static TableBlock Coefficients(string title, DesignSchema schema, CoefficientRow[] rows, List<RichText> notes,
        ContentOptions options)
    {
        List<ContentColumn<int>> columns =
        [
            new("Term", index => schema.Columns[index].DisplayName) { Alignment = CellAlignment.Start },
            new("Estimate", index => rows[index].Estimate),
        ];
        Add("Std. error", row => row.StandardError);
        Add("Statistic", row => row.Statistic);
        Add("df", row => row.DegreesOfFreedom);
        Add("p-value", row => row.PValue is < SmallestPValue ? options.Text($"< {SmallestPValue}") : (object?)row.PValue);
        Add("Lower", row => row.Limits?.Lower);
        Add("Upper", row => row.Limits?.Upper);
        return new TableBlock(TableBlock.Create(options, Enumerable.Range(0, rows.Length), [.. columns]))
        {
            Title = title,
            Notes = [.. notes],
            CanDropColumns = true,
        };

        // A column without a value is left out, and the notes or a warning say why.
        void Add(string heading, Func<CoefficientRow, object?> value)
        {
            if (Array.Exists(rows, row => value(row) is not null))
            {
                columns.Add(new(heading, index => value(rows[index])) { Alignment = CellAlignment.End });
            }
        }
    }

    private static TableBlock Deviations(MixedModelFit fit, ContentOptions options)
    {
        var effects = fit.Varying.SelectMany(block => Enumerable.Range(0, block.Schema.ColumnCount).Select(column =>
            (Group: block.Groups.Name, Term: block.Schema.Columns[column].DisplayName, Deviation: Math.Sqrt(block.Covariance[column, column]))));
        var table = TableBlock.Create(options, effects,
            new("Group", effect => effect.Group),
            new("Term", effect => effect.Term),
            new("Std. deviation", effect => effect.Deviation));
        return new TableBlock(table)
        {
            Title = "Standard deviations between groups",
            Notes = fit.Varying.Any(block => block.Structure == Covariance.Unstructured && block.Schema.ColumnCount > 1)
                ? ["Terms of the same group can be correlated. The table does not show the correlations."] : [],
        };
    }

    private static string DegreesOfFreedom(double count) => count is 1 ? "degree of freedom" : "degrees of freedom";

    private static string Scale(Link link) => link switch
    {
        Link.Identity => "on the scale of the response",
        Link.Logit => "on the log-odds scale",
        _ => "on the log scale",
    };

    /// <summary>What a row of the table shows. A number that the fit does not give is null.</summary>
    private readonly record struct CoefficientRow(double Estimate, double? StandardError = null, double? Statistic = null,
        double? DegreesOfFreedom = null, double? PValue = null, (double Lower, double Upper)? Limits = null);
}
