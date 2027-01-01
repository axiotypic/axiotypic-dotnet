// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;

namespace StudyDesigner.Core.Causal;

/// <summary>Writes a small program that builds a graph and checks an analysis with the Axiotypic libraries.</summary>
public static class CausalCode
{
    // The words that C# reserves, and the names that the program uses itself. A variable cannot have one of these. C# reserves
    // "await" only where a program can wait, and the top level of a program is such a place.
    private static readonly string[] s_taken =
    [
        .. ("abstract as await base bool break byte case catch char checked class const continue decimal default delegate do double else " +
            "enum event explicit extern false finally fixed float for foreach goto if implicit in int interface internal is lock " +
            "long namespace new null object operator out override params private protected public readonly ref return sbyte sealed " +
            "short sizeof stackalloc static string struct switch this throw true try typeof uint ulong unchecked unsafe ushort " +
            "using virtual void volatile while").Split(' '),
        "args", "builder", "graph", "question", "check", "problem", "set", "pair", "effect", "spread", "others", "people",
        "largest", "tooSmall", "enough", "middle", "squares", "average", "root",
    ];

    /// <summary>Creates the source of a C# file-based app.</summary>
    /// <param name="analysis">The results.</param>
    public static string Create(CausalAnalysis analysis)
    {
        ArgumentNullException.ThrowIfNull(analysis);
        var (inputs, graph, choice) = (analysis.Inputs, analysis.Inputs.Graph, analysis.Current);
        var names = GetNames(graph);
        var code = new StringBuilder();
        code.Append($"""
            #:package Axiotypic.Causal@*
            #:package Axiotypic.Statistics@*

            using Axiotypic.Causal;
            using Axiotypic.Numerics.Integration;
            using Axiotypic.Statistics;
            using Axiotypic.Statistics.Distributions;

            // What affects what.
            var builder = new DagBuilder();

            """);
        foreach (var variable in graph.Variables)
        {
            code.Append(CultureInfo.InvariantCulture,
                $"var {names[variable.Id]} = builder.{(variable.IsMeasured ? "Observed" : "Latent")}({Quote(variable.Name)});\n");
        }

        foreach (var arrow in graph.Arrows)
        {
            code.Append(CultureInfo.InvariantCulture, $"builder.Arrow({names[arrow.From]}, {names[arrow.To]});\n");
        }

        code.Append(CultureInfo.InvariantCulture, $$"""

            var graph = builder.Build();

            // Does the analysis answer the question? If not, the report says why.
            var question = graph.TotalEffect({{names[inputs.Cause!.Value]}}, {{names[inputs.Outcome!.Value]}});
            var check = question.CheckAdjustment({{string.Join(", ", choice.Adjusted.Select(id => names[id]))}});
            Console.WriteLine($"Valid: {check.Report.Passed}");
            foreach (var problem in check.Report.Diagnostics)
            {
                Console.WriteLine($"{problem.Code}: {string.Join(", ", problem.Path.Select(variable => variable.Id))}. {problem.Message}");
            }

            foreach (var set in question.MinimalAdjustmentSets(maxResults: 10).Sets)
            {
                Console.WriteLine($"It is enough to adjust for: {string.Join(", ", set.Variables.Select(variable => variable.Id))}");
            }

            // What the data should show if the graph is right.
            foreach (var pair in graph.ImpliedIndependencies(maxResults: 20).Statements)
            {
                Console.WriteLine($"No link: {pair.First.Id} and {pair.Second.Id}, given {string.Join(", ", pair.Given.Select(variable => variable.Id))}");
            }

            """);
        if (choice.IsValid && double.Abs(choice.Finds) > CausalAnalyst.SmallestEffect)
        {
            var direction = choice.Finds > 0 ? "Greater" : "Less";
            code.Append(CultureInfo.InvariantCulture, $$"""

                // How many people it needs. The effects on the arrows give the whole effect and the spread. In a large study, the standard
                // error is the spread divided by the square root of the number of people.
                const double effect = {{Write(choice.Finds)}};
                const double spread = {{Write(choice.Spread)}};
                const int others = {{choice.Adjusted.Length}};
                Console.WriteLine($"Power: {GetPower({{Write(inputs.People)}}):P1}");
                Console.WriteLine($"People for the target power: {FindSize()}");

                // Doubles the size until it is enough, and then halves the gap.
                static string FindSize()
                {
                    const int largest = {{CausalInputs.MostPeople}};
                    var (tooSmall, enough) = (others + 3, others + 4);
                    while (GetPower(enough) < {{Write(inputs.Target)}})
                    {
                        if (enough == largest)
                        {
                            return $"over {largest:N0}";
                        }

                        (tooSmall, enough) = (enough, Math.Min(largest, 2 * enough));
                    }

                    while (enough - tooSmall > 1)
                    {
                        var middle = (tooSmall + enough) / 2;
                        (tooSmall, enough) = GetPower(middle) >= {{Write(inputs.Target)}} ? (tooSmall, middle) : (middle, enough);
                    }

                    return $"{enough}";
                }

                // The cause varies more in some studies than in others, and the more it varies, the smaller the standard error. Its sum of
                // squares has a chi-squared distribution, after the regression has used the other variables. This is the average power over
                // the root of that sum, which is within 6 of its most likely value in practically every study.
                static double GetPower(int people)
                {
                    var squares = new ChiSquaredDistribution(people - others - 1);
                    var middle = Math.Sqrt(people - others - 2);
                    var average = Integrate.GaussKronrod(
                        root => 2 * root * squares.Density(root * root) * PlannedTTest.FromStandardError(effect, spread / root,
                            people - others - 2, AlternativeHypothesis.{{direction}}, level: {{Write(CausalInputs.Level)}}).Power,
                        Math.Max(0, middle - 6), middle + 6, new IntegrationOptions { RelativeTolerance = 1e-6 });
                    return average.Value;
                }

                """);
        }

        return code.ToString();
    }

    // "Prior grade" becomes priorGrade. A name without English letters or digits becomes variable.
    private static Dictionary<int, string> GetNames(CausalGraph graph)
    {
        var taken = s_taken.ToHashSet(StringComparer.Ordinal);
        var names = new Dictionary<int, string>();
        foreach (var variable in graph.Variables)
        {
            var name = new StringBuilder();
            foreach (var letter in variable.Name)
            {
                if (char.IsAsciiLetterOrDigit(letter))
                {
                    name.Append(letter);
                }
                else if (name.Length > 0)
                {
                    name.Append(' ');
                }
            }

            var words = name.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var joined = string.Concat(words.Select((word, i) => i == 0
                ? word.All(char.IsAsciiLetterUpper) ? word.ToLowerInvariant() : char.ToLowerInvariant(word[0]) + word[1..]
                : char.ToUpperInvariant(word[0]) + word[1..]));
            var root = joined.Length == 0 || char.IsAsciiDigit(joined[0]) ? "variable" + joined : joined;
            var unique = Enumerable.Range(1, int.MaxValue).Select(i => i == 1 ? root : $"{root}_{i}").First(taken.Add);
            names.Add(variable.Id, unique);
        }

        return names;
    }

    private static string Quote(string text) =>
        "\"" + text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";

    private static string Write(double value) => value.ToString("0.###############", CultureInfo.InvariantCulture);
}
