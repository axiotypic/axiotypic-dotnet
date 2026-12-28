# How conditioning on a follow-up opens a trail

An invitation and someone's interest both affect whether they reply. Only people who reply can receive a follow-up.
The graph implies that the invitation and interest are independent. When we condition on follow-up, the graph allows
an association between them. The two arrows meet at the reply, and follow-up is a descendant of the reply.

## Run the sample

From the repository root, run [Graph.cs](Graph.cs) or [Graph.fsx](Graph.fsx) with the .NET SDK in `global.json`.
Either command builds the local library as needed, even in a fresh checkout.

```shell
dotnet run --file causal/samples/Graph/Graph.cs -c Release --
dotnet fsi causal/samples/Graph/Graph.fsx
```

On macOS and Linux, you can also run `./causal/samples/Graph/Graph.cs` or `./causal/samples/Graph/Graph.fsx` directly.

Both programs print the arrows of the graph, then three lines. The second of these lists the variables in traversal order.
The third follows the arrow from the reply to the follow-up.

```text
- invitation -> reply
- interest (latent) -> reply
- reply -> follow-up

Are the invitation and interest related?
========================================

Separated before conditioning? True
Open trail given follow-up through invitation, reply, interest
Opened by reply -> follow-up
```
