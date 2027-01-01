#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open Axiotypic.Causal
open Axiotypic.Content

let builder = DagBuilder()
let invitation = builder.Observed "invitation"
let interest = builder.Latent "interest"
let reply = builder.Observed "reply"
let followUp = builder.Observed "follow-up"
let dag = builder.Arrow(invitation, reply).Arrow(interest, reply).Arrow(reply, followUp).Build()

// The arrows meet at reply. Conditioning on its descendant opens the trail.
let separated = dag.IsDSeparated(invitation, interest)

do
    use page = new ConsoleContentWriter(Console.Out)
    page.Write dag
    page.WriteHeading(1, "Are the invitation and interest related?")
    page.WriteLineFormat $"Separated before conditioning? {separated}"

    match dag.TryFindOpenTrail(invitation, interest, [| followUp |]) with
    | true, NonNull trail ->
        let collider = Seq.exactlyOne trail.Colliders
        let variables = String.Join(", ", trail.Variables)
        let route = String.Join(" -> ", trail.OpeningRoute collider)
        page.WriteLineFormat $"Open trail given follow-up through {variables}"
        page.WriteLineFormat $"Opened by {route}"
    | _ -> ()
