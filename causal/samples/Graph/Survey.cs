// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal.Samples;

internal static class Survey
{
    public static string Explain()
    {
        var builder = new DagBuilder();
        var invitation = builder.Observed("invitation");
        var interest = builder.Latent("interest");
        var reply = builder.Observed("reply");
        var followUp = builder.Observed("follow-up");
        var dag = builder.Arrow(invitation, reply).Arrow(interest, reply).Arrow(reply, followUp).Build();

        // The invitation and interest both affect the reply. Recording a follow-up selects on its descendant.
        var separated = dag.IsDSeparated(invitation, interest, []);
        if (dag.IsDSeparated(invitation, interest, [followUp], out var trail))
        {
            return "No open trail given follow-up.";
        }

        var collider = trail.Colliders.Single();
        return $"Separated before conditioning? {separated}\n"
            + $"Open trail given follow-up through {string.Join(", ", trail.Variables)}\n"
            + $"Opened by {string.Join(" -> ", trail.OpeningRoute(collider))}";
    }
}
