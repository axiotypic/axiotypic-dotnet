// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;
using StudyDesigner.Core.Kinds;

namespace StudyDesigner.Core.Simulation;

/// <summary>
/// The scores of one simulated study. They are distances from the middle of the scale, because where the scale starts changes
/// nothing.
/// </summary>
/// <param name="Changed">
/// The scores of the group with the change, or how far each person is from their first score or from the fixed value.
/// </param>
/// <param name="Usual">The scores of the other group, or null if there is none.</param>
internal sealed record StudyData(double[] Changed, double[]? Usual)
{
    public static StudyData Draw(MeansInputs inputs, int size, double gain, IRandomSource random)
    {
        if (!inputs.Study.HasTwoGroups)
        {
            return new(new NormalDistribution(gain, inputs.Expected.StandardDeviation).Sample(size, random), null);
        }

        var usual = new NormalDistribution(-gain / 2, inputs.Expected.StandardDeviation).Sample(size, random);
        return new(new NormalDistribution(gain / 2, inputs.Expected.StandardDeviation).Sample(size, random), usual);
    }
}
