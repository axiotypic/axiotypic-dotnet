// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Axiotypic;
using Axiotypic.DataFrames;
using Axiotypic.DataFrames.Serialization;

var leapDay = new DateOnly(2024, 2, 29);
DateOnly[] visits = [DateOnly.MinValue, leapDay, DateOnly.MaxValue];
NaValue<DateOnly>[] followUps = [leapDay, default, DateOnly.MaxValue];
DataFrame frame = [Series.Create(visits, "visit"), Series.Create(followUps, "follow_up")];

var options = DataFrameJsonSharedOptions.SourceGenerated;
var json = JsonSerializer.Serialize(frame, (JsonTypeInfo<DataFrame>)options.GetTypeInfo(typeof(DataFrame)));
var copy = JsonSerializer.Deserialize(json, (JsonTypeInfo<ReadOnlyDataFrame>)options.GetTypeInfo(typeof(ReadOnlyDataFrame)))
    ?? throw new InvalidOperationException("Expected a frame.");
if (!json.Contains("\"d\":\"date\"", StringComparison.Ordinal)
    || !json.Contains("\"d\":\"na_date\"", StringComparison.Ordinal)
    || !copy.Column<DateOnly>("visit").AsReadOnlySpan().SequenceEqual(visits)
    || !copy.Column<NaValue<DateOnly>>("follow_up").AsReadOnlySpan().SequenceEqual(followUps))
{
    throw new InvalidOperationException("The date columns changed on the round trip.");
}

var visit = Col.Named<DateOnly>("visit");
var followUp = Col.Named<NaValue<DateOnly>>("follow_up");
var byVisit = frame.ReconcileKeys(copy, visit, visit, JoinRelationship.OneToOne);
if (byVisit.PairCount != 3 || byVisit.LeftOnly.Count != 0 || byVisit.RightOnly.Count != 0)
{
    throw new InvalidOperationException("All three visit dates must match after the round trip.");
}

var both = frame.ReconcileKeys(copy, [(visit, visit), (followUp, followUp)], JoinRelationship.OneToOne);
if (both.PairCount != 2 || both.LeftOnly.Indices is not [1] || both.RightOnly.Indices is not [1]
    || both.MatchedLeft.Indices is not [0, 2] || both.MatchedRight.Indices is not [0, 2])
{
    throw new InvalidOperationException("The missing follow-up must leave the middle row unmatched on both sides.");
}

var full = frame.JoinWithPositions(copy, [(visit, visit), (followUp, followUp)], JoinKind.Full, JoinRelationship.OneToOne, 4);
if (full.LeftRows is not [0, 1, 2, -1] || full.RightRows is not [0, -1, 2, 1]
    || full.Frame.Column(visit)[3] != leapDay || !full.Frame.Column(followUp)[3].IsNa)
{
    throw new InvalidOperationException("Both incomplete date keys must survive the full join.");
}

var right = frame.JoinWithPositions(copy, [(visit, visit), (followUp, followUp)], JoinKind.Right, JoinRelationship.OneToOne, 3);
if (right.LeftRows is not [0, -1, 2] || right.RightRows is not [0, 1, 2]
    || right.Frame.Column(visit)[1] != leapDay || !right.Frame.Column(followUp)[1].IsNa)
{
    throw new InvalidOperationException("The right join must keep the incomplete date key in the middle.");
}

var opened = new DateTime(2024, 5, 1, 9, 0, 0, DateTimeKind.Local);
var arrived = new DateTimeOffset(2024, 5, 1, 0, 30, 0, TimeSpan.FromHours(1));
NaValue<DateTimeOffset>[] departures = [arrived, default];
DataFrame times = [Series.Create([opened, opened], "opened"), Series.Create(departures, "departed")];
var timesView = times.AsReadOnly();
if (times.Rows[0].GetValue<DateTime>(0) is not { Kind: DateTimeKind.Local } local || local.Ticks != opened.Ticks
    || !times.Rows[0].GetValue<NaValue<DateTimeOffset>>(1).Value.EqualsExact(arrived)
    || !timesView.Rows[0].GetValue<NaValue<DateTimeOffset>>(1).Value.EqualsExact(arrived)
    || !timesView.Rows[1].GetValue<NaValue<DateTimeOffset>>(1).IsNa)
{
    throw new InvalidOperationException("A typed cell must keep the kind, the offset and NA.");
}

// The offsets differ, so the clocks show the reading at 10:06 as later than the visit at 09:06. It is the same instant.
var start = new DateTimeOffset(2024, 2, 29, 9, 0, 0, TimeSpan.Zero);
var participant = Col.Named<string>("participant");
var visited = Col.Named<DateTimeOffset>("visited");
var measured = Col.Named<DateTimeOffset>("measured");
var measuredOrNa = Col.Named<NaValue<DateTimeOffset>>("measured");
DataFrame clinic =
[
    Series.Create(["A", "B", "A", "A", "A", "C", "A"], "participant"),
    Series.Create([.. new[] { 4, 5, 6, 9, 10, 6, 13 }.Select(minute => start.AddMinutes(minute))], "visited"),
];
DataFrame readings =
[
    Series.Create(["A", "B", "A", "A", "A"], "participant"),
    Series.Create([.. new[] { 1, 4, 6, 6, 12 }.Select(minute => start.AddMinutes(minute).ToOffset(TimeSpan.FromHours(1)))], "measured"),
];
var latest = clinic.JoinAsOf(readings.WithColumn(measured.AllowMissing()), (visited, measuredOrNa), [(participant, participant)],
    ExactTimes.Include, TimeSpan.FromMinutes(3), maxRows: 7);
if (latest.LeftRows is not [0, 1, 2, 3, 4, 5, 6] || latest.RightRows is not [0, 1, 3, 3, -1, -1, 4]
    || !latest.Frame.Column(measuredOrNa)[3].Value.EqualsExact(start.AddMinutes(6).ToOffset(TimeSpan.FromHours(1)))
    || !latest.Frame.Column(measuredOrNa)[4].IsNa)
{
    throw new InvalidOperationException("Each visit must match the latest reading of the same participant within three minutes and keep its offset.");
}

// A date without NA cannot hold a gap. The optional follow-up can, and one is missing. No column holds a weight.
if (frame[0].CanStoreMissing() || !frame[1].CanStoreMissing() || !frame.WithColumn(visit.AllowMissing())[0].CanStoreMissing()
    || frame.SelectRows(followUp.IsMissing()).Indices is not [1] || frame.Profile()[1].MissingCount != 1
    || !copy.TryGetColumn(followUp, out var found) || !found[1].IsNa
    || copy.TryGetColumn<double>("weight", out var weight) || weight is not null)
{
    throw new InvalidOperationException("Storage for NA, a missing value and an absent column must stay distinct.");
}

Console.WriteLine(json);
