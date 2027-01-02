# Causal graphs

`Axiotypic.Causal` builds a directed acyclic graph, checks conditional independence and lists the independencies that
the graph implies. It finds adjustment sets and front-door sets for a total effect. It depends only on
[`Axiotypic.Content`][content], which writes a graph or a report as text, Markdown or HTML.

```shell
dotnet add package Axiotypic.Causal
```

**In a browser app on .NET 11, set `UseMonoRuntime` to `false`.** The package is not tested without it. The
[installation guide][browser] shows how.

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
var invitation = builder.AddObservedVariable("invitation");
var interest = builder.AddLatentVariable("interest");
var reply = builder.AddObservedVariable("reply");
var followUp = builder.AddObservedVariable("follow-up");
builder.AddArrow(invitation, reply);
builder.AddArrow(interest, reply);
builder.AddArrow(reply, followUp);
var dag = builder.Build();

var independent = dag.IsDSeparated(invitation, interest); // true
var stillIndependent = dag.IsDSeparated(invitation, interest, [followUp]); // false
if (dag.TryFindOpenTrail(invitation, interest, [followUp], out var trail))
{
    var path = trail.Variables;          // invitation, reply, interest
    var route = trail.OpeningRoute(reply); // reply, follow-up
}
```

### F\#

```fsharp
open Axiotypic.Causal

let builder = DagBuilder()
let invitation = builder.AddObservedVariable "invitation"
let interest = builder.AddLatentVariable "interest"
let reply = builder.AddObservedVariable "reply"
let followUp = builder.AddObservedVariable "follow-up"
builder.AddArrow(invitation, reply)
builder.AddArrow(interest, reply)
builder.AddArrow(reply, followUp)
let dag = builder.Build()

let independent = dag.IsDSeparated(invitation, interest) // true
let stillIndependent = dag.IsDSeparated(invitation, interest, [| followUp |]) // false

match dag.TryFindOpenTrail(invitation, interest, [| followUp |]) with
| true, NonNull trail ->
    printfn "%A" trail.Variables
    printfn "%A" (trail.OpeningRoute reply)
| _ -> printfn "No open trail."
```

[Run both examples][sample] from a checkout.

## Check adjustment for a total effect

Does tutoring help students pass? Prior attainment affects both who gets tutoring and who passes. Tutoring can
help directly and through practice. Tutoring and passing can also affect who replies to a survey.

Adjusting for prior attainment blocks `tutoring <- prior -> passed`. Adding practice would hold part of the effect
fixed. Adding survey reply would open `tutoring -> reply <- passed`.

### Check the tutoring graph in C#

```csharp
using Axiotypic.Causal;

var builder = new DagBuilder();
var prior = builder.AddObservedVariable("prior");
var tutoring = builder.AddObservedVariable("tutoring");
var practice = builder.AddObservedVariable("practice");
var passed = builder.AddObservedVariable("passed");
var reply = builder.AddObservedVariable("reply");
builder.AddArrow(prior, tutoring);
builder.AddArrow(prior, passed);
builder.AddArrow(tutoring, practice);
builder.AddArrow(practice, passed);
builder.AddArrow(tutoring, passed);
builder.AddArrow(tutoring, reply);
builder.AddArrow(passed, reply);
var dag = builder.Build();

var question = dag.TotalEffect(tutoring, passed);
var check = question.CheckAdjustment(prior);
var choices = question.MinimalAdjustmentSets(maxResults: 1);
var selection = question.CheckAdjustment(prior, reply);
foreach (var finding in selection.Report.Diagnostics)
{
    Console.WriteLine(finding.Code); // OutcomeDescendant, then OpenedCollider
}
```

### Check the tutoring graph in F\#

```fsharp
open Axiotypic.Causal

let builder = DagBuilder()
let prior = builder.AddObservedVariable "prior"
let tutoring = builder.AddObservedVariable "tutoring"
let practice = builder.AddObservedVariable "practice"
let passed = builder.AddObservedVariable "passed"
let reply = builder.AddObservedVariable "reply"

builder.AddArrow(prior, tutoring)
builder.AddArrow(prior, passed)
builder.AddArrow(tutoring, practice)
builder.AddArrow(practice, passed)
builder.AddArrow(tutoring, passed)
builder.AddArrow(tutoring, reply)
builder.AddArrow(passed, reply)
let dag = builder.Build()

let question = dag.TotalEffect(tutoring, passed)
let check = question.CheckAdjustment [| prior |]
let choices = question.MinimalAdjustmentSets(maxResults = 1)
let selection = question.CheckAdjustment [| prior; reply |]

for finding in selection.Report.Diagnostics do
    printfn "%A" finding.Code
```

### Read the result

`check.Report.Passed` is true. The adjustment formula averages the outcome distribution at each tutoring level over
the population distribution of prior attainment. The check uses the graph alone. It does not fit a model or check
whether each group has data. A failed check has a null `Formula`. Inspect each diagnostic's `Code`, `Variables` and
`Arrows` to see why. For `OpenedCollider`, `Variables` lists all the inputs that open colliders on the reported path.
`Trail.OpeningRoute(collider)` shows one route to one such input. Check the whole set again after any change.

- `HasAdjustmentSet()` tests whether any observed set works. An empty set can work. A latent common cause of
  tutoring and passing would leave an open path that no observed set can block.
- `FindAdjustmentSet()` returns one minimal set if one exists. No proper subset passes. Other minimal sets may
  have different sizes. A `NoAdjustmentSet` diagnostic rules out adjustment under this graph. Other ways of
  identifying the effect may still work.
- `MinimalAdjustmentSets(maxResults)` reports `HasAdjustmentSet` and `IsComplete` separately. Here both are true
  because prior attainment alone is the only minimal set. A limit of zero checks existence without listing sets.
- `OptimalAdjustmentSet()` checks the parent set described in the [adjustment guide][adjustment].
  Its variance guarantee applies to least squares in a fully observed linear model. A latent member or the absence of a
  causal path leaves this choice unavailable. [Test for a formula](#test-for-a-formula) before you use the set.

Use distinct endpoints and keep them out of the adjustment set. A latent endpoint makes `IsSupported` false.
If no directed path leads from treatment to outcome, the graph implies zero total effect. The `NoCausalPath`
advisory leaves adjustment checks available.

`HasCausalPath` answers that one question from the arrows alone. Three others have their own answers.

- **Are both endpoints observed?** `IsSupported` tells you. A latent treatment can still have a causal path to the outcome.
- **Is there a valid adjustment set?** `HasAdjustmentSet()` tells you. In `tutoring -> passed` with a latent common cause,
  the causal path exists and no adjustment set does. Neither property says whether another rule identifies the effect.
- **Can the two variables be associated?** `TryFindOpenTrail` and `IsDSeparated` tell you, for the variables you condition
  on. A causal path follows every arrow forward, and conditioning does not change whether it exists. An open trail can
  follow arrows in either direction. In `tutoring <- prior -> passed`, there is an open trail and no causal path. In
  `tutoring -> practice -> passed`, conditioning on practice leaves the causal path and no open trail.

### Test for a formula

An empty `Variables` list can mean that the empty set passed, that it failed or that there was no set to check.
Only the first case gives a formula. With observed endpoints and no causal path, `OptimalAdjustmentSet()` returns a
passing report with a `NoCausalPath` advisory and no formula. Use `HasFormula` on either `AdjustmentCheck` or
`FrontDoorCheck` to decide whether you can use the formula.

```csharp
var optimal = question.OptimalAdjustmentSet();
if (optimal.HasFormula)
{
    Console.WriteLine(string.Join(", ", optimal.Formula.Variables.Select(v => v.Id))); // prior
}
else
{
    Console.WriteLine(optimal.Report.Passed ? "No optimal set is available." : "The check failed.");
    Console.WriteLine(optimal.Report);
}
```

In F#, match on `Formula`. The compiler then knows that it is not null.

```fsharp
let optimal = question.OptimalAdjustmentSet()

match optimal.Formula with
| null ->
    printfn "%s" (if optimal.Report.Passed then "No optimal set is available." else "The check failed.")
    printfn "%O" optimal.Report
| formula -> printfn "%s" (formula.Variables |> Seq.map _.Id |> String.concat ", ") // prior
```

To compare two treatment levels with this set, [bind a regression to the formula][bind]. That needs
`Axiotypic.Causal.Modeling`.

### Cancel a search

The number of minimal sets can grow exponentially. Use a limit to get a short list. Pass a cancellation token
to stop the search even when it has yet to find a set. Here `token` belongs to the caller.

```csharp
var sets = question.MinimalAdjustmentSets(maxResults: 10, cancellationToken: token);
```

```fsharp
let sets = question.MinimalAdjustmentSets(maxResults = 10, cancellationToken = token)
```

The call runs on the calling thread. To run it in the background, schedule the whole call once and keep the
same token inside the call. Cancel its source to request a stop. The search checks the token as it explores
the graph, including the existence check at zero and the search for one more set. A formula check already
in progress can finish before the search stops.

If exactly ten sets exist, a limit of ten gives `IsComplete = true`. If the search finds an eleventh, it
returns the first ten with `IsComplete = false`. Cancellation throws `OperationCanceledException` with the
caller's token in either search. It returns no partial list. You can repeat the call on the same question.

## Identify a total effect through a mediator

Suppose a hidden cause `U` affects both treatment `T` and outcome `Y`. No observed variable can block `T <- U -> Y`.
But suppose the treatment affects the outcome only through a measured variable `M`, called a mediator. In this graph,
the [front-door rule][front-door] gives a formula for the effect.

```text
T -> M -> Y
T <- U -> Y
```

### Check the front-door rule in C#

```csharp
using Axiotypic.Causal;

var builder = new DagBuilder();
var t = builder.AddObservedVariable("T");
var m = builder.AddObservedVariable("M");
var y = builder.AddObservedVariable("Y");
var u = builder.AddLatentVariable("U");
builder.AddArrow(t, m);
builder.AddArrow(m, y);
builder.AddArrow(u, t);
builder.AddArrow(u, y);
var dag = builder.Build();
var question = dag.TotalEffect(t, y);
var adjustment = question.HasAdjustmentSet(); // false
var check = question.CheckFrontDoor(m);
var found = question.FindFrontDoorSet();
if (found.HasFormula)
{
    Console.WriteLine(found.Formula.Expression);
    Console.WriteLine(found.Formula.SupportRequirement);
}
```

### Check the front-door rule in F\#

```fsharp
open Axiotypic.Causal

let builder = DagBuilder()
let t = builder.AddObservedVariable "T"
let m = builder.AddObservedVariable "M"
let y = builder.AddObservedVariable "Y"
let u = builder.AddLatentVariable "U"
builder.AddArrow(t, m)
builder.AddArrow(m, y)
builder.AddArrow(u, t)
builder.AddArrow(u, y)
let dag = builder.Build()
let question = dag.TotalEffect(t, y)
let adjustment = question.HasAdjustmentSet() // false
let check = question.CheckFrontDoor [| m |]
let found = question.FindFrontDoorSet()

match found.Formula with
| null -> printfn "%O" found.Report
| formula ->
    printfn "%s" formula.Expression
    printfn "%s" formula.SupportRequirement
```

### Read the front-door formula

Both calls return the set `{M}`. For discrete variables the formula is

```text
P(y | do(t)) = sum over m of P(m | t) * sum over t' of P(y | m, t') P(t')
```

`do(t)` means setting the treatment to `t`. For each value `m`, first average the outcome probabilities over treatment
levels `t'` in the population. Then weight each average by the probability of `m` at treatment level `t`. With several
members, `m` is a joint value. Each treatment level must occur with every joint value the formula uses. The graph
cannot check that requirement. These calls do not fit models or make a failed adjustment check pass.

For observed endpoints with a directed path from treatment to outcome, `CheckFrontDoor` reports one path for
each failed condition in `Report.Diagnostics`.

| Code | What the path shows |
| --- | --- |
| `UninterceptedCausalPath` | A directed path from treatment to outcome misses the set. A direct arrow always fails this check. |
| `TreatmentBackDoor` | An open path starts with an arrow into the treatment and reaches a member. |
| `OutcomeBackDoor` | A path starts with an arrow into a member, avoids the other members and stays open given the treatment. |

Check the whole set again after any change. Removing one member can expose a path to the outcome through that member.
`FindFrontDoorSet()` returns one checked set, which may contain more variables than necessary. `NoFrontDoorSet` rules
out this rule alone. If the treatment cannot reach the outcome, both calls report `NoCausalPath` and return no formula.

## List the independencies that a graph implies

A missing arrow is an assumption. The [tutoring graph](#check-adjustment-for-a-total-effect) has no arrow between prior
attainment and practice. It therefore implies that practice is independent of prior attainment among students with the
same tutoring status. List such statements and test them in your data before you rely on the graph. Here `dag` is the
tutoring graph.

```csharp
var implied = dag.ImpliedIndependencies(maxResults: 10);
Console.Write(implied);
var given = implied.Statements[0].Given; // tutoring, for prior and practice
```

```fsharp
let implied = dag.ImpliedIndependencies(maxResults = 10)
System.Console.Write implied
let given = implied.Statements[0].Given // tutoring, for prior and practice
```

Both print this report.

```text
The graph implies an independence for 3 pairs of observed variables.

- prior and practice given tutoring
- prior and reply given tutoring, passed
- practice and reply given tutoring, passed
```

- **Each listed pair has one statement.** `Given` is a smallest set of observed variables to hold fixed. An empty set
  means the pair is unconditionally independent. Declaration order breaks ties. In `A -> B -> C -> D`, both B and C
  separate A and D, and the statement has B.
- **Some pairs have no statement.** An arrow joins them, or every separating set needs a latent variable.
- **`IsComplete` says whether the list has every pair.** If exactly ten pairs have a statement, a limit of ten gives a
  complete list. To stop a long search, pass a token, as you can in a [search for adjustment sets](#cancel-a-search).
- **The text shows up to 20 pairs by default.** It says how many it leaves out. Set `MaxRows` in the options to change that.

For each first variable, the search follows arrows backward and then forward. It first stops at observed variables.
Any partner it reaches this way has a path that no observed set can block. Repeating the search through all variables
identifies the pairs that are independent without conditioning. For other pairs, finding a smallest set can take
quadratic time in the number of variables and arrows.

The library does not test the statements. If your test rejects one, that is evidence against the graph, the measurements
or the assumptions of the test. A valid test can also reject a true statement by chance. Testing more statements can
increase the chance of at least one false rejection. If the data agree, the arrows can still
point the wrong way. For example, `A -> B -> C` and `A <- B -> C` imply the same statement.

## Show a graph or a report

Print a graph for a list of its arrows. In Markdown it is a [Mermaid](https://mermaid.js.org/) diagram, which GitHub
draws, so a pull request needs no image file.

```csharp
Console.Write(dag);
Console.Write(selection.Report);
var markdown = Axiotypic.Content.MarkdownContentWriter.Render(dag);
```

```fsharp
System.Console.Write dag
System.Console.Write selection.Report
let markdown = Axiotypic.Content.MarkdownContentWriter.Render dag
```

The graph of the invitation above gives this list. Variables with no arrows come last.

```text
- invitation -> reply
- interest (latent) -> reply
- reply -> follow-up
```

The same graph gives this diagram:

```mermaid
flowchart LR
    v0["invitation"]
    v1["interest#32;#40;latent#41;"]:::latent
    v2["reply"]
    v3["follow-up"]
    v0 --> v2
    v1 --> v2
    v2 --> v3
    classDef latent stroke-dasharray: 5 5
```

- **A report** starts with `Passed` or `Failed`. Each failure is then a warning, and each advisory is a note, with its
  code, variables and path. A question alone passes if both endpoints are observed, even if no adjustment set exists.
- **A long path shows both ends.** By default, a path of more than 20 variables gives a count in place of the middle. Set
  `MaxRows` in the options to change the limit, or to null to show every path in full. With a limit of 4, a path can read
  `t -> m1 -> (5 more variables not shown) -> m7 -> y`. The arrows beside the count are those of the path. The `Path` and
  `Arrows` of a diagnostic are always complete.
- **An ID shows as text.** It cannot add markup, and a control character shows as an escape such as `\u001B`. In the
  source of a diagram, most characters other than ASCII letters and digits are numbers, such as `#233;` for é.
- **A large graph** is a list in Markdown too, because Mermaid refuses it. The limits are 500 arrows and 50,000
  characters of diagram.
- **The list has every arrow.** `MaxRows` in the options does not shorten it.

[`Axiotypic.Causal.Plot`][plot] draws an image, where you choose the layout.

## Exchange a graph with DAGitty

Paste a single `dag { ... }` block from [DAGitty](https://www.dagitty.net/). Here, prior attainment affects both
tutoring and passing. The graph marks it for adjustment. Check that choice before using it.

### Read and write in C#

```csharp
using Axiotypic.Causal;

var document = Dagitty.Read("""
    dag {
      tutoring [exposure, pos="1,2"]
      passed [outcome]
      "prior attainment" [adjusted]
      "prior attainment" -> {tutoring passed}
      tutoring -> passed
    }
    """);
var question = document.Graph.TotalEffect(document.Treatments[0], document.Outcomes[0]);
var check = question.CheckAdjustment(document.Adjusted);
var text = document.Write();
```

### Read and write in F\#

```fsharp
open Axiotypic.Causal

let document =
    Dagitty.Read """
        dag {
          tutoring [exposure, pos="1,2"]
          passed [outcome]
          "prior attainment" [adjusted]
          "prior attainment" -> {tutoring passed}
          tutoring -> passed
        }
        """

let question = document.Graph.TotalEffect(document.Treatments[0], document.Outcomes[0])
let check = question.CheckAdjustment document.Adjusted
let text = document.Write()
```

### What survives a round trip

`document.Write()` keeps the roles and variable positions. `Dagitty.Write(document.Graph)` writes just the variables,
latent marks and arrows. Both .NET writers preserve variable declaration order and group arrows by source.

Grouping arrows can change the order of a variable's parents. In `dag { A B C D B -> C A -> C B -> D A -> D }`,
a search from `C` to `D` with `SimplePaths` finds `C <- B -> D` first. After a round trip in .NET, it finds
`C <- A -> D` first because the writer lists the arrows from `A` before those from `B`.

The DAGitty R package (0.3-4) sorts variable names when it writes a graph. That can change the layout and how a search
breaks ties.

- Rename a variable called `NA` before exchange. The graph text keeps the name, but `dagitty::exposures()` returns a
  missing value for that exposure and `dagitty::adjustmentSets()` fails. Quoting `"NA"` has the same effect.
- `document.Write()` keeps the original decimal spelling of variable positions. The R package rounds coordinates to
  three decimal places. For example, it reads the x coordinate in `pos="0.00000001,-1.2"` as zero.

### What the reader accepts

- A chain can use either direction, as in `X <- U -> Y`. A group can contain other groups. An arrow between groups
  connects every member of one to every member of the other. Spaces, tabs and line breaks separate tokens. You can
  also use semicolons inside the braces, as in `dag { X -> Y; }`.
- Put `latent`, `exposure` (or `e`), `outcome` (or `o`), `adjusted` and `pos` on variable declarations. You can add
  properties after the first use of a name. A bracket after an arrow belongs to the arrow, so `X -> Y [outcome]`
  fails. Write `X -> Y; Y [outcome]`.
- `Positions` maps a variable to its last pair of coordinates. Use decimal points and no exponent. The reader leaves
  the graph's bounding box (`bb`) and arrow positions out of the result and records each omission in `Notes`.
  A chain needs at least one arrow to have a position. The reader accepts `X -> {}` and rejects `X -> {} [pos="1,2"]`.
  For exchange with R, omit arrow positions on chains with empty groups. The R package rejects
  `{} -> X -> Y [pos="1,2"]` even though the chain creates `X -> Y`.
- The writer quotes names such as `"prior attainment"`. Inside quotes, `\"` means a double quote. Other backslashes
  stay as written. The writer refuses line breaks, ASCII control characters, a final backslash, invalid UTF-16 and
  names DAGitty reserves, such as `node`, `graph` and `constructor`.
- DAGitty has no measurement times. To discard them explicitly, use `Dagitty.Write(dag, omitTimes: true)` in C# or
  `Dagitty.Write(dag, omitTimes = true)` in F#.

`Dagitty.Read` throws `DagittyFormatException` for malformed text, unsupported features such as `<->` and `--`, repeated
arrows and cycles. `Line` and `Column` start at one. Columns count UTF-16 code units. The limits are 1,000,000 UTF-16
code units, 10,000 variables, 100,000 arrows after expansion and 64 nested groups. If expanding groups takes the output
over the text limit, both writers throw `InvalidOperationException`.

### Check text as someone types it

`Dagitty.Parse` does the same as `Dagitty.Read`. An editor often holds text that is not yet valid. There, use one of
these methods, which return false instead of throwing:

- `TryParse` gives the document if the text is valid.
- `TryParseWithFault` also gives the `Line`, `Column` and `Reason` of the fault that stopped the reader.

Both accept the same text as `Read`. They return false for null, and the fault is then at line 1, column 1. `Parse` and
`Read` throw `ArgumentNullException` for null.

In C#, the compiler knows that `document` is not null after true and that `fault` is not null after false:

```csharp
using Axiotypic.Causal;

if (Dagitty.TryParseWithFault("dag { X <-> Y }", out var document, out var fault))
{
    Console.WriteLine($"The graph has {document.Graph.Variables.Count} variables.");
}
else
{
    Console.WriteLine($"{fault.Line}:{fault.Column} {fault.Reason}");
}
```

This writes `1:9 Only directed arrows are supported.` In F#, leave out the `out` arguments and match the result:

```fsharp
open Axiotypic.Causal

match Dagitty.TryParseWithFault "dag { X <-> Y }" with
| true, NonNull document, _ -> printfn "The graph has %d variables." document.Graph.Variables.Count
| _, _, NonNull fault -> printfn "%d:%d %s" fault.Line fault.Column fault.Reason
| _ -> ()
```

## Build and edit

A variable belongs to its declaration. Keep the returned handle for queries. IDs compare ordinally, so `A` and `a` can
both occur. Both `Id` and `ToString()` of a variable return the original text. Escape untrusted IDs before writing them
to logs or terminals. An optional integer `time` orders measurements. An arrow cannot go backward when both endpoints
have a time. Equal times are allowed.

`AddObservedVariable`, `AddLatentVariable` and `AddArrow` accept a declaration that is not valid, such as a second variable
with the same ID. The build then reports every independent fault together, but at most one cycle. If there are several,
correct the one that it reports and build again to find the next.

`TryBuild(out var dag, out var faults)` returns false and a null graph on failure. Inspect each fault's `Code` and
`Variables` to find the rejected declaration. A cycle repeats its start at the end. The builder checks time order even
when it finds a cycle. `Build()` throws a `DagBuildException` with the same faults. Its message gives only the codes. To
name the variables too, print each fault, which gives text such as `DuplicateId: a` or `Cycle: a -> b -> a`.

Every successful build saves a new snapshot. Edits leave earlier graphs unchanged. Use `DiscardChanges()` to undo all
declarations since the last successful build. Before the first success it clears the builder.

## Find a variable by its ID

DAGitty text gives names and no handles. `GetVariable` returns the original handle for a name, so every query on that
graph accepts it. It throws `KeyNotFoundException` if the graph has no such variable. If a name can be missing, use
`TryGetVariable`.

### Find it in C#

```csharp
using Axiotypic.Causal;

var graph = Dagitty.Read("dag { X -> Y }").Graph;
var x = graph.GetVariable("X");
var question = graph.TotalEffect(x, graph.GetVariable("Y"));
if (!graph.TryGetVariable("Z", out var z))
{
    Console.WriteLine("The graph has no Z.");
}
```

### Find it in F\#

```fsharp
open Axiotypic.Causal

let graph = Dagitty.Read("dag { X -> Y }").Graph
let x = graph.GetVariable "X"
let question = graph.TotalEffect(x, graph.GetVariable "Y")

match graph.TryGetVariable "Z" with
| true, NonNull z -> printfn "Z has %d direct causes." (graph.Parents z).Count
| _ -> printfn "The graph has no Z."
```

IDs compare ordinally, so `x` does not find `X`. A blank ID is never found, and a null ID throws `ArgumentNullException`.
Two graphs that you read from the same text have different handles. Look a name up in the graph that you want to query.
The first lookup indexes every variable, and later ones take constant time on average.

## Inspect the graph

- `Variables` keeps declaration order. `TopologicalOrder` puts parents before children. Both include isolated variables.
- `Arrows` lists each arrow once, in declaration order. [List the arrows](#list-the-arrows) shows how to read it.
- `Parents` and `Children` give direct neighbors. `Ancestors`, `Descendants` and `CanReach` follow one or more arrows.
- `IsDSeparated` requires distinct endpoints outside the conditioning set. Its queue visits each variable at most once
  per arrival direction. The search takes linear time and space in the size of the graph and conditioning set.
- `TryFindOpenTrail` returns true and one open trail if there is one. `IsDSeparated` with the same arguments returns the
  opposite. Without a conditioning set, `IsDSeparated(first, second)` conditions on nothing.
- `SimplePaths(first, second, limit)` follows arrows in either direction and includes blocked paths. Each path visits
  a variable at most once. Finding the first path or ruling it out takes linear time in the size of the graph.

For graphs supplied by other people, cap the number of variables and arrows, the length of IDs and the number of
paths, minimal sets and independencies requested. An ID can appear in many arrows. Even a short result can require
many graph searches. Explaining a rejected adjustment set can also require a search for each potential collider.

To benchmark separation on chains of 10, 100 and 1,000 variables, run this command from the repository root.

```shell
dotnet run --project causal/benchmarks/Axiotypic.Causal.Benchmarks -c Release -- --filter '*Separation*'
```

### List the arrows

Each `DagArrow` has the handles `From` and `To`. The `Arrows` of a diagnostic have the same type.

```csharp
foreach (var (from, to) in graph.Arrows)
{
    Console.WriteLine($"{from.Id} causes {to.Id}");
}
```

F# does not use `Deconstruct` in a pattern, so read the properties.

```fsharp
for arrow in graph.Arrows do
    printfn "%s causes %s" arrow.From.Id arrow.To.Id
```

- **The order can differ from the text.** Printing a graph groups its arrows by cause. `Arrows` keeps the order in which
  the builder or the DAGitty reader declared them.
- **Two arrows are equal** if they join the same handles in the same direction. To ask whether a graph has an arrow, use
  `graph.Children(from).Contains(to)`.
- **A diagnostic keeps its path and arrows after you first read them.** You can then read them again, or by index in a
  loop, without more allocation. The lists are read-only, and threads can share them. Each arrow is an object, so if you
  read the arrows of many long paths, drop the report when you have finished with it.
- **`ToString()`** returns text such as `interest (latent) -> reply`, with an escape for each control character in an ID.

### Stop a long path search

The number of simple paths can grow exponentially, and a search can work for a long time between two of them. Pass a
`CancellationToken` to stop it while it works.

```csharp
using var source = new CancellationTokenSource(TimeSpan.FromSeconds(1));
List<IReadOnlyList<DagVariable>> paths = [];
try
{
    foreach (var path in dag.SimplePaths(invitation, interest, limit: 1_000, source.Token))
    {
        paths.Add(path);
    }
}
catch (OperationCanceledException)
{
    Console.WriteLine($"Stopped after {paths.Count} paths.");
}
```

```fsharp
open System
open System.Threading

let source = new CancellationTokenSource(TimeSpan.FromSeconds 1.)
let paths = ResizeArray()

try
    for path in dag.SimplePaths(invitation, interest, limit = 1_000, cancellationToken = source.Token) do
        paths.Add path
with :? OperationCanceledException ->
    printfn "Stopped after %d paths." paths.Count
```

The call checks its other arguments at once. The token takes effect when you enumerate. Each request for a path checks it
first, even if the limit is zero or already reached, and the search checks it at every step. The exception carries your
token. Paths that you already have stay valid.

[adjustment]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/causal-modeling.md#paths-and-adjustment
[bind]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/causal/src/Axiotypic.Causal.Modeling/README.md#use-a-checked-adjustment-set
[browser]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/README.md#use-a-package-in-a-browser-app
[content]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/content/src/Axiotypic.Content/README.md
[front-door]: https://doi.org/10.1609/aaai.v38i18.30043
[plot]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/causal/src/Axiotypic.Causal.Plot/README.md
[sample]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/causal/samples/Graph/README.md
