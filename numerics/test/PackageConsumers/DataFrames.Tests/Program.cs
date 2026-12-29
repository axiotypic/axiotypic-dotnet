// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System;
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

Console.WriteLine(json);
