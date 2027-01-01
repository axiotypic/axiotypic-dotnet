// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Modeling.Plans;

namespace Axiotypic.Statistics.Bayesian;

// Version 1 uses independent standard normal priors and the phase 0 NUTS controls.
internal sealed record StudyPrecisionPlan(string EstimandId, int Chains, int Warmup, int Draws,
    double Tail, double ProbabilityTolerance, double EndpointTolerance)
{
    private const string Kind = "nuts-logit-precision";

    public double Level => 1 - 2 * Tail;

    public NutsOptions Options(ulong seed) => new(seed)
    {
        Chains = Chains,
        Warmup = Warmup,
        Draws = Draws,
        AdaptMass = true,
        TargetAcceptance = 0.9,
        MaxDepth = 10,
        MaxEnergyIncrease = 1000,
        InitialStepSize = null,
    };

    public MethodSpec Describe(string id) =>
        MethodSpec.Create(id, Kind, 1, EstimandId)
            .WithSettings(MethodValues.Empty.With("chains", Chains).With("warmup", Warmup).With("draws", Draws)
                .With("tail", Tail).With("probabilityTolerance", ProbabilityTolerance).With("endpointTolerance", EndpointTolerance))
            .WithStreams(RandomStreamOperation.BayesianFit, Chains);

    public static StudyPrecisionPlan Read(AnalysisPlan plan, string methodId)
    {
        var method = plan.FindMethod(methodId);
        if (method is null || method.Kind != Kind)
        {
            throw new ArgumentException("The study needs a planned logit precision method.", nameof(methodId));
        }

        MethodSettings.RefuseCode(method);
        if (method.Version != 1 || method.EstimandIds.Count != 1 || method.Settings.Names.Count != 6)
        {
            throw Invalid();
        }

        var settings = new StudyPrecisionPlan(method.EstimandIds[0], Integer("chains"), Integer("warmup"), Integer("draws"),
            Number("tail"), Number("probabilityTolerance"), Number("endpointTolerance"));
        if (settings.Chains < 1 || settings.Warmup < 1 || settings.Draws < 1 || settings.Level is not (> 0 and < 1)
            || settings.ProbabilityTolerance < 0 || settings.EndpointTolerance < 0)
        {
            throw Invalid();
        }

        return settings;

        double Number(string name) => method.Settings.TryGetNumber(name, out var number) ? number : throw Invalid();

        int Integer(string name)
        {
            var value = Number(name);
            return value is >= 0 and <= int.MaxValue && value == Math.Truncate(value) ? (int)value : throw Invalid();
        }

        static NotSupportedException Invalid() => new("The version or settings of the logit precision method are unsupported.");
    }
}
