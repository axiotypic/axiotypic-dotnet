#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open Axiotypic.Causal

let builder = DagBuilder()
let invitation = builder.Observed "invitation"
let interest = builder.Latent "interest"
let reply = builder.Observed "reply"
let followUp = builder.Observed "follow-up"
let dag = builder.Arrow(invitation, reply).Arrow(interest, reply).Arrow(reply, followUp).Build()

// The arrows meet at reply. Conditioning on its descendant opens the trail.
let separated = dag.IsDSeparated(invitation, interest, [||])
printfn "Separated before conditioning? %O" separated
let mutable trail: OpenTrail | null = null

if not (dag.IsDSeparated(invitation, interest, [| followUp |], &trail)) then
    let witness = nonNull trail
    let collider = Seq.exactlyOne witness.Colliders
    printfn "Open trail given follow-up through %s" (String.Join(", ", witness.Variables))
    printfn "Opened by %s" (String.Join(" -> ", witness.OpeningRoute collider))
