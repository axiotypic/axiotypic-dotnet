// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Statistics.Bayesian.Samples.Launches;
using static Axiotypic.Statistics.Bayesian.LaunchReference;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The grid of the launch sample against integrals from another program. This is part of case C43.</summary>
public sealed class FlightIntegralTests
{
    public static TheoryData<string> LinkNames => Links;

    [Fact]
    public void TheSampleHasTheOriginalLaunches()
    {
        // The data of the sample are the published records, with the count of damaged rings turned into yes or no.
        var path = Path.Combine(AppContext.BaseDirectory, "ReferenceValues", "o-ring-erosion-or-blowby.data");
        var published = File.ReadLines(path).Select(line =>
        {
            var fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            int Field(int column) => int.Parse(fields[column], CultureInfo.InvariantCulture);
            return new Flight(fields[4], Field(2), Field(1) > 0 ? 1 : 0);
        });
        Assert.Equal(published.OrderBy(Order), Flights);
        Assert.Equal(new Flight("21", 75, 1), Flights[17]);
        Assert.Equal((70, 1, 70, 1), (Flights[12].Temperature, Flights[12].Trouble, Flights[13].Temperature, Flights[13].Trouble));

        static (int, int, int) Order(Flight flight) =>
            (flight.Temperature, flight.Trouble, int.Parse(flight.Launch, CultureInfo.InvariantCulture));
    }

    [Theory]
    [MemberData(nameof(LinkNames))]
    public void EveryDeletionMatchesTheReference(string link)
    {
        var expected = Link(link);
        var grid = FlightIntegral.Create(Curve(link), Flights, step: 0.4);
        AssertClose(Math.Log(expected.Number("evidence")), grid.All.LogEvidence);
        AssertClose(expected.Number("slope"), grid.All.Slope);
        for (var i = 0; i < Flights.Length; i++)
        {
            var rest = grid.Without(i);
            AssertClose(Math.Log(expected.Numbers("deletionEvidence")[i]), rest.LogEvidence);
            AssertClose(expected.Numbers("deletionSlope")[i], rest.Slope);
            var moved = Omission.FromIntegrals(grid.All, rest, i);
            AssertClose(expected.Numbers("deletionFullToDeleted")[i], moved.AllToRest);
            AssertClose(expected.Numbers("deletionDeletedToFull")[i], moved.RestToAll);
            AssertClose(expected.Numbers("deletionPredictedFullToDeleted")[i], moved.PredictedAllToRest);
            AssertClose(expected.Numbers("deletionPredictedDeletedToFull")[i], moved.PredictedRestToAll);
        }
    }

    [Theory]
    [MemberData(nameof(LinkNames))]
    public void TheDefaultStepIsAccurateEnoughForTheSample(string link)
    {
        // The remarks of the class claim a relative error below 1e-8.
        var grid = FlightIntegral.Create(Curve(link), Flights);
        Assert.Equal(1, Math.Exp(grid.All.LogEvidence) / Link(link).Number("evidence"), 1e-8);
        Assert.Equal(1, Math.Exp(grid.Without(17).LogEvidence) / Link(link).Numbers("deletionEvidence")[17], 1e-8);
    }

    [Fact]
    public void AnyResultsHaveAnEvidenceAndTheirSumIsOne()
    {
        // With three flights there are eight possible sets of results. Their chances must add up to one.
        var flights = Flights[..3];
        var grid = FlightIntegral.Create(LinkCurve.Cloglog, flights);
        var total = Enumerable.Range(0, 8).Sum(bits =>
            Math.Exp(grid.LogEvidence([bits & 1, (bits >> 1) & 1, (bits >> 2) & 1])));
        Assert.Equal(1, total, 1e-8);
        Assert.Equal(grid.All.LogEvidence, grid.LogEvidence([.. flights.Select(flight => (double)flight.Trouble)]));
    }

    [Fact]
    public void SwappingResultsAtOneTemperatureKeepsTheEvidence()
    {
        // The check of the prior counts sets of results that are no likelier than the real ones. An exact tie must count.
        var grid = FlightIntegral.Create(LinkCurve.Logit, Flights);
        double[] trouble = [.. Flights.Select(flight => (double)flight.Trouble)];
        Assert.Equal((0, 1), (trouble[10], trouble[13]));
        Assert.Equal(Flights[10].Temperature, Flights[13].Temperature);
        (trouble[10], trouble[13]) = (1, 0);
        Assert.Equal(grid.All.LogEvidence, grid.LogEvidence(trouble));
        (trouble[13], trouble[17]) = (1, 0);
        Assert.NotEqual(grid.All.LogEvidence, grid.LogEvidence(trouble));
    }

    [Fact]
    public void ResultsWithTheSameTotalsTieForTheLogitOnly()
    {
        // With the logit link the chance of a set of results depends on them only through the number of launches with trouble
        // and the sum of the temperatures of those launches. Counting launches at each temperature, 37 sets have the same two
        // totals as the real one.
        var logit = FlightIntegral.Create(LinkCurve.Logit, Flights);
        var levels = Flights.GroupBy(flight => flight.Temperature).Select(group => (Degrees: group.Key, Size: group.Count())).ToArray();
        var events = Flights.Sum(flight => flight.Trouble);
        var degrees = Flights.Sum(flight => flight.Trouble * flight.Temperature);
        var ties = Sets(0, events, degrees).ToArray();
        Assert.Equal(37, ties.Length);
        Assert.All(ties, set => Assert.Equal(logit.All.LogEvidence, logit.LogEvidence(set)));

        // Another curve has no such rule. Trouble at 53, 57, 63, 67, 67, 67 and 72 °F has the same totals, 7 and 446.
        double[] other = [.. ties.Single(set => Temperatures(set).SequenceEqual([53, 57, 63, 67, 67, 67, 72]))];
        var probit = FlightIntegral.Create(LinkCurve.Probit, Flights);
        Assert.NotEqual(probit.All.LogEvidence, probit.LogEvidence(other), 1e-3);

        IEnumerable<int> Temperatures(double[] set) => Flights.Where((_, i) => set[i] == 1).Select(flight => flight.Temperature);

        // Lists each way to share the events and degrees that are left between the temperatures from this one on.
        IEnumerable<double[]> Sets(int level, int eventsLeft, int degreesLeft)
        {
            if (level == levels.Length)
            {
                return eventsLeft == 0 && degreesLeft == 0 ? [[]] : [];
            }

            var (temperature, size) = levels[level];
            return Enumerable.Range(0, Math.Min(size, eventsLeft) + 1).Where(n => n * temperature <= degreesLeft)
                .SelectMany(n => Sets(level + 1, eventsLeft - n, degreesLeft - (n * temperature))
                    .Select(rest => (double[])[.. Enumerable.Range(0, size).Select(i => i < n ? 1.0 : 0), .. rest]));
        }
    }
}
