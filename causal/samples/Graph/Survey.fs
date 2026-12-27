// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Causal.Samples.Survey

open Axiotypic.Causal

let explain () =
    let builder = DagBuilder()
    let invitation = builder.Observed "invitation"
    let interest = builder.Latent "interest"
    let reply = builder.Observed "reply"
    let followUp = builder.Observed "follow-up"
    let dag = builder.Arrow(invitation, reply).Arrow(interest, reply).Arrow(reply, followUp).Build()

    // The invitation and interest both affect the reply. Recording a follow-up selects on its descendant.
    let separated = dag.IsDSeparated(invitation, interest, [||])
    let mutable trail: OpenTrail | null = null

    if dag.IsDSeparated(invitation, interest, [| followUp |], &trail) then
        "No open trail given follow-up."
    else
        let witness = nonNull trail
        let collider = Seq.exactlyOne witness.Colliders
        let path = System.String.Join(", ", witness.Variables)
        let route = System.String.Join(" -> ", witness.OpeningRoute collider)
        $"Separated before conditioning? {separated}\nOpen trail given follow-up through {path}\nOpened by {route}"
