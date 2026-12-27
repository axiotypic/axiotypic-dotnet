# How conditioning on a follow-up opens a trail

An invitation and someone's interest both affect whether they reply. Only people who reply can receive a follow-up.
The graph implies that the invitation and interest are independent. When we condition on follow-up, the graph allows
an association between them. The two arrows meet at the reply, and follow-up is a descendant of the reply.

[Survey.cs](Survey.cs) and [Survey.fs](Survey.fs) build the same graph and ask for the trail that explains the change.
Run both examples from the repository root with the .NET SDK in `global.json`. The F# script loads the Release build.

```shell
dotnet run --file causal/samples/Graph/Graph.cs -c Release --
dotnet build causal/src/Axiotypic.Causal -c Release
dotnet fsi causal/samples/Graph/Graph.fsx
```

Both print the same three lines. The middle line lists the variables in traversal order. The last line follows a
directed arrow.

```text
Separated before conditioning? True
Open trail given follow-up through invitation, reply, interest
Opened by reply -> follow-up
```
