// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;
using static Axiotypic.Bayesian.DistributionReferenceTests;

namespace Axiotypic.Bayesian;

/// <summary>
/// Compares the Student t densities and derivatives with high-precision values. <c>ReferenceValues/README.md</c> derives
/// the tolerances, which come from the inputs and not from our results.
/// </summary>
public sealed class StudentTReferenceTests
{
    private static readonly JsonElement s_data = ReferenceFile.Load("student_t.json");

    public static TheoryData<string> Values => ReferenceFile.Names(s_data.GetProperty("studentT"));
    public static TheoryData<string> Priors => ReferenceFile.Names(s_data.GetProperty("halfStudentT"));
    public static TheoryData<string> Data => ReferenceFile.Names(s_data.GetProperty("halfStudentTData"));
    public static TheoryData<string> Means => ReferenceFile.Names(s_data.GetProperty("halfStudentTMean"));

    [Fact]
    public void TheFileHasEveryCase()
    {
        Assert.Equal(28, Values.Count);
        Assert.Equal(23, Priors.Count);
        Assert.Equal(11, Data.Count);
        Assert.Equal(10, Means.Count);
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void StudentTDataMatch(string name) => CheckData(Find("studentT", name),
        model => new StudentT(model.Parameter("freedom"), model.Parameter("location"), model.Parameter("scale")));

    [Theory]
    [MemberData(nameof(Values))]
    public void TheStudentTPriorMatches(string name)
    {
        // The density depends on the value only through its distance from the location.
        var test = Find("studentT", name);
        var inputs = ReferenceFile.Doubles(test.GetProperty("inputs"));
        var model = new Model();
        model.Parameter("x", new StudentT(inputs[0], inputs[1], inputs[2]));
        var gradient = new double[1];
        var value = model.Compile().Evaluate([inputs[3]], gradient);
        Near("value", test.GetProperty("value").GetDouble(), value, test.GetProperty("tolerance").GetDouble());
        Near("derivative", -ReferenceFile.Doubles(test.GetProperty("gradient"))[1], gradient[0],
            ReferenceFile.Doubles(test.GetProperty("gradientTolerance"))[1]);
    }

    [Theory]
    [MemberData(nameof(Priors))]
    public void TheHalfStudentTPriorMatches(string name)
    {
        var test = Find("halfStudentT", name);
        var inputs = ReferenceFile.Doubles(test.GetProperty("inputs"));
        // The model also calculates the value itself, exp(1000), only if something reads it.
        var model = new Model();
        model.Parameter("x", new HalfStudentT(model.Parameter("freedom"), model.Parameter("scale")));
        var value = Check(test, model, inputs);
        if (value > -1e6)
        {
            // The rounding of a larger value hides the change of variables.
            CheckJacobian(test, value);
        }

        if (inputs[0] == 1)
        {
            // The name for 1 degree of freedom gives the same numbers.
            var named = new Model();
            named.Parameter("x", new HalfCauchy(named.Parameter("scale")));
            var gradient = new double[2];
            var all = new double[3];
            Assert.Equal(model.Compile().Evaluate(inputs, all), named.Compile().Evaluate(inputs.AsSpan(1), gradient));
            Assert.Equal(all[1..], gradient);
        }
    }

    [Theory]
    [MemberData(nameof(Data))]
    public void HalfStudentTDataMatch(string name)
    {
        var test = Find("halfStudentTData", name);
        var value = CheckData(test, model => new HalfStudentT(model.Parameter("freedom"), model.Parameter("scale")));
        var inputs = ReferenceFile.Doubles(test.GetProperty("inputs"));
        if (inputs[0] == 1)
        {
            var named = new Model();
            named.Observe("y", new HalfCauchy(named.Parameter("scale")), [inputs[2]]);
            Assert.Equal(value, named.Compile().Evaluate([inputs[1]], new double[1]));
        }
    }

    [Theory]
    [MemberData(nameof(Means))]
    public void TheMeanSizeMatches(string name)
    {
        var token = TestContext.Current.CancellationToken;
        var test = Find("halfStudentTMean", name);
        var model = new Model();
        model.Parameter("unused", new Normal(0, 1));
        model.Outcome("y", new HalfStudentT(test.GetProperty("inputs")[0].GetDouble(), 1), 1);
        var actual = model.Predict(model.SamplePrior(1, 1, token), token)["y"].Draws()[0];
        Near("mean", test.GetProperty("value").GetDouble(), actual, test.GetProperty("tolerance").GetDouble());
    }

    private static JsonElement Find(string group, string name) => ReferenceFile.Find(s_data.GetProperty(group), name);
}
