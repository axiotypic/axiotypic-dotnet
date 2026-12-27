# Causal graphs

`Axiotypic.Causal` builds a directed acyclic graph and checks conditional independence from its arrows. It uses only
the base .NET libraries. The library is in development and has no package yet.

## Ask what the graph implies

Suppose an invitation and someone's interest both affect whether they reply. A reply can lead to a follow-up.
Interest is latent, so we cannot measure it. It still takes part in the search.

```text
invitation -> reply <- interest
                |
                v
             follow-up
```

The two arrows meet at `reply`, a **collider**. It blocks the trail until we condition on the reply or on one of
its descendants. An open trail allows dependence. Whether the variables actually depend on each other also depends
on the process that generated the data.

### C#

```csharp
using Axiotypic.Causal;

var builder = new DagBuilder();
var invitation = builder.Observed("invitation");
var interest = builder.Latent("interest");
var reply = builder.Observed("reply");
var followUp = builder.Observed("follow-up");
var dag = builder.Arrow(invitation, reply).Arrow(interest, reply).Arrow(reply, followUp).Build();

var independent = dag.IsDSeparated(invitation, interest, []); // true
if (!dag.IsDSeparated(invitation, interest, [followUp], out var trail))
{
    var path = trail.Variables;          // invitation, reply, interest
    var route = trail.OpeningRoute(reply); // reply, follow-up
}
```

### F\#

```fsharp
open Axiotypic.Causal

let builder = DagBuilder()
let invitation = builder.Observed "invitation"
let interest = builder.Latent "interest"
let reply = builder.Observed "reply"
let followUp = builder.Observed "follow-up"
let dag = builder.Arrow(invitation, reply).Arrow(interest, reply).Arrow(reply, followUp).Build()

let independent = dag.IsDSeparated(invitation, interest, [||]) // true
let mutable trail: OpenTrail | null = null

if not (dag.IsDSeparated(invitation, interest, [| followUp |], &trail)) then
    let witness = nonNull trail
    printfn "%A" witness.Variables
    printfn "%A" (witness.OpeningRoute reply)
```

[Run both examples](../../samples/Graph/README.md) from a checkout.

## Build and edit

A variable belongs to its declaration. Keep the returned handle for queries. IDs compare ordinally, so `A` and `a`
can both occur. An optional integer `time` orders measurements. An arrow cannot go backward when both endpoints
have a time. Equal times are allowed.

`TryBuild(out var dag, out var faults)` returns false and a null graph on failure. Inspect each fault's `Code` and
`Variables` to find the rejected declaration. A cycle repeats its start at the end. The builder checks time order even
when it finds a cycle. `Build()` throws a `DagBuildException` with the same faults.

Every successful build saves a new snapshot. Edits leave earlier graphs unchanged. Use `DiscardChanges()` to undo all
declarations since the last successful build. Before the first success it clears the builder.

## Inspect the graph

- `Variables` keeps declaration order. `TopologicalOrder` puts parents before children. Both include isolated variables.
- `Parents` and `Children` give direct neighbors. `Ancestors`, `Descendants` and `CanReach` follow one or more arrows.
- `IsDSeparated` requires distinct endpoints outside the conditioning set. Its queue visits each variable at most once
  per arrival direction. The search takes linear time and space in the size of the graph and conditioning set.
- `SimplePaths(first, second, limit)` lists up to the requested number of paths in either direction, including blocked
  paths. Each visits a variable at most once. There can be exponentially many paths.

To benchmark separation on chains of 10, 100 and 1,000 variables, run this command from the repository root.

```shell
dotnet run --project causal/benchmarks/Axiotypic.Causal.Benchmarks -c Release -- --filter '*'
```
