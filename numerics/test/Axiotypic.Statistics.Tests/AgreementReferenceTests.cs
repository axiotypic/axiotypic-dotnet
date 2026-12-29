// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

/// <summary>
/// Compares the measures of agreement with NumPy and SciPy. The expected values come from
/// <c>ReferenceValues/agreement.py</c>.
/// </summary>
public sealed class AgreementReferenceTests
{
    // The script checks its own results to 1e-10. A value 1e7 from zero also leaves NumPy's means fewer digits.
    private const double Tolerance = 1e-10;

    private static readonly JsonElement s_reference = ReferenceFile.Load("agreement.json");

    public static TheoryData<string> Pairs => ReferenceFile.Names(s_reference.GetProperty("pairs"));

    public static TheoryData<string> Tables => ReferenceFile.Names(s_reference.GetProperty("tables"));

    [Theory]
    [MemberData(nameof(Pairs))]
    public void Concordance_MatchesNumPy(string name)
    {
        var entry = ReferenceFile.Find(s_reference.GetProperty("pairs"), name);
        var x = ReferenceFile.Doubles(entry.GetProperty("x"));
        var y = ReferenceFile.Doubles(entry.GetProperty("y"));

        Assert.Equal(
            entry.GetProperty("concordance").GetDouble(), Stats.ConcordanceCorrelation(x, y), Tolerance);
    }

    [Theory]
    [MemberData(nameof(Tables))]
    public void Intraclass_MatchesTheFitsOfNumPy(string name)
    {
        var entry = ReferenceFile.Find(s_reference.GetProperty("tables"), name);
        var values = ReferenceFile.Doubles(entry.GetProperty("values"));
        var raters = entry.GetProperty("raterCount").GetInt32();
        var expected = entry.GetProperty("intraclass");
        var table = new ReadOnlyTensorSpan<double>(values, [values.Length / raters, raters]);

        foreach (var form in Enum.GetValues<IntraclassCorrelationForm>())
        {
            Assert.Equal(
                expected.GetProperty(form.ToString()).GetDouble(),
                ColumnStatistics.IntraclassCorrelation(table, form).Value,
                Tolerance);
        }
    }
}
