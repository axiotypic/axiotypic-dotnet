#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Causal/Axiotypic.Causal.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Causal;
using Axiotypic.Content;

var builder = new DagBuilder();
var invitation = builder.AddObservedVariable("invitation");
var interest = builder.AddLatentVariable("interest");
var reply = builder.AddObservedVariable("reply");
var followUp = builder.AddObservedVariable("follow-up");
builder.AddArrow(invitation, reply);
builder.AddArrow(interest, reply);
builder.AddArrow(reply, followUp);
var dag = builder.Build();

using var page = new ConsoleContentWriter(Console.Out);
page.Write(dag);
page.WriteHeading(1, "Are the invitation and interest related?");

// The arrows meet at reply. Conditioning on its descendant opens the trail.
var separated = dag.IsDSeparated(invitation, interest);
page.WriteLine($"Separated before conditioning? {separated}");
if (dag.TryFindOpenTrail(invitation, interest, [followUp], out var trail))
{
    var collider = trail.Colliders.Single();
    page.WriteLine($"Open trail given follow-up through {string.Join(", ", trail.Variables)}");
    page.WriteLine($"Opened by {string.Join(" -> ", trail.OpeningRoute(collider))}");
}
