#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Causal/Axiotypic.Causal.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Causal;

var builder = new DagBuilder();
var invitation = builder.Observed("invitation");
var interest = builder.Latent("interest");
var reply = builder.Observed("reply");
var followUp = builder.Observed("follow-up");
var dag = builder.Arrow(invitation, reply).Arrow(interest, reply).Arrow(reply, followUp).Build();

// The arrows meet at reply. Conditioning on its descendant opens the trail.
var separated = dag.IsDSeparated(invitation, interest, []);
Console.WriteLine($"Separated before conditioning? {separated}");
if (!dag.IsDSeparated(invitation, interest, [followUp], out var trail))
{
    var collider = trail.Colliders.Single();
    Console.WriteLine($"Open trail given follow-up through {string.Join(", ", trail.Variables)}");
    Console.WriteLine($"Opened by {string.Join(" -> ", trail.OpeningRoute(collider))}");
}
