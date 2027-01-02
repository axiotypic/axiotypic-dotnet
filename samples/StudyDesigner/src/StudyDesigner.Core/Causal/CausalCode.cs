// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;

namespace StudyDesigner.Core.Causal;

/// <summary>Writes a small program that builds a graph and checks an analysis with the Axiotypic libraries.</summary>
public static class CausalCode
{
    // The words that C# reserves, and the names that the program uses itself. A variable cannot have one of these. A program without
    // a class also reserves await.
    private static readonly string[] s_taken =
    [
        .. ("abstract as base bool break byte case catch char checked class const continue decimal default delegate do double else " +
            "enum event explicit extern false finally fixed float for foreach goto if implicit in int interface internal is lock " +
            "long namespace new null object operator out override params private protected public readonly ref return sbyte sealed " +
            "short sizeof stackalloc static string struct switch this throw true try typeof uint ulong unchecked unsafe ushort " +
            "using virtual void volatile while").Split(' '),
        "args", "await", "builder", "graph", "question", "check", "problem", "set", "pair", "effect", "spread", "others", "people",
        "largest", "tooSmall", "enough", "middle", "variation", "root", "carriers", "frontDoor", "steps", "step",
    ];

    /// <summary>Creates the source of a C# file-based app.</summary>
    /// <param name="analysis">The results.</param>
    public static string Create(CausalAnalysis analysis)
    {
        ArgumentNullException.ThrowIfNull(analysis);
        var (inputs, graph, choice) = (analysis.Inputs, analysis.Inputs.Graph, analysis.Current);
        var names = GetNames(graph);
        var hasPower = choice.IsValid && double.Abs(choice.Finds) > CausalAnalyst.SmallestEffect;
        var code = new StringBuilder();
        code.Append(CultureInfo.InvariantCulture, $"""
            #:package Axiotypic.Causal@*
            #:package Axiotypic.Statistics@*

            using Axiotypic.Causal;
            {(hasPower
                ? "using Axiotypic.Numerics.Integration;\nusing Axiotypic.Statistics;\nusing Axiotypic.Statistics.Distributions;\n"
                : "")}
            // What affects what.
            var builder = new DagBuilder();

            """);
        foreach (var variable in graph.Variables)
        {
            code.Append(CultureInfo.InvariantCulture,
                $"var {names[variable.Id]} = builder.{(variable.IsMeasured ? "AddObservedVariable" : "AddLatentVariable")}({Quote(variable.Name)});\n");
        }

        foreach (var arrow in graph.Arrows)
        {
            code.Append(CultureInfo.InvariantCulture, $"builder.AddArrow({names[arrow.From]}, {names[arrow.To]});\n");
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
        if (analysis.FrontDoor is { } through)
        {
            var (cause, others) = (names[inputs.Cause!.Value], through.Others.Select(id => names[id]).ToList());
            code.Append(CultureInfo.InvariantCulture, $$"""

                // No choice of variables works, but the effect can be followed through the variables that carry it.
                DagVariable[] carriers = [{{string.Join(", ", through.Carriers.Select(id => names[id]))}}];
                var frontDoor = question.CheckFrontDoor([.. carriers{{string.Concat(others.Select(name => ", " + name))}}]);
                Console.WriteLine($"Front door through {string.Join(", ", carriers.Select(variable => variable.Id))}: {frontDoor.Report.Passed}");

                """);
            if (!through.Steps.IsEmpty)
            {
                code.Append(CultureInfo.InvariantCulture, $$"""

                    // The effects on the arrows give two coefficients for each carrier. The first is the one of {{cause}} in the regression of the
                    // carrier on {{cause}}. The second is the one of the carrier in the regression of the outcome on {{GraphText.List([cause, "the carriers", .. others])}}.
                    (double FromCause, double ToOutcome)[] steps = [{{string.Join(", ",
                        through.Steps.Select(step => $"({Write(step.FromCause)}, {Write(step.ToOutcome)})"))}}];
                    Console.WriteLine($"The front-door analysis finds: {steps.Sum(step => step.FromCause * step.ToOutcome):F2}");

                    """);
            }
        }

        if (hasPower)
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

                // Each study has other people, so the cause varies more in some studies than in others, and that makes the standard error
                // smaller. This averages the power over the variation. It has a chi-squared distribution if the variables have normal ones,
                // and then its square root is hardly ever more than 5 away from the middle.
                static double GetPower(int people)
                {
                    var variation = new ChiSquaredDistribution(people - others - 1);
                    var middle = Math.Sqrt(variation.DegreesOfFreedom);
                    return Integrate.GaussLegendre(root => 2 * root * variation.Density(root * root) * PlannedTTest.FromStandardError(
                        effect, spread / root, people - others - 2, AlternativeHypothesis.{{direction}}, level: {{Write(CausalInputs.Level)}}).Power,
                        Math.Max(0, middle - 5), middle + 5, order: 24);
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
