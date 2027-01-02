# Axiotypic.Outcomes

Return a C# union that names each way an operation can end. In a switch expression like the one below, the compiler
warns if you miss a case. A catch-all arm such as `_ => ...` hides that warning when you add a case.

```csharp
using Axiotypic.Notifications;
using Axiotypic.Outcomes;

public sealed record OrderFound(int Id, decimal Total) : SuccessfulOutcome;

public partial union GetOrderOutcome(OrderFound, NotFoundOutcome, AccessDeniedOutcome) : IOutcomeUnion;

public static class Orders
{
    public static GetOrderOutcome Get(int id) => id == 1
        ? new OrderFound(1, 25m) { Notifications = [Notification.CreateWarning("SHOP100003", "The price has changed.")] }
        : new NotFoundOutcome();

    public static string Describe(GetOrderOutcome outcome) => outcome switch
    {
        OrderFound order => $"Order {order.Id}: {order.Total}",
        NotFoundOutcome => "No such order",
        AccessDeniedOutcome => "Not allowed",
        null => throw new InvalidOperationException("Empty outcome."),
    };
}
```

Unions need C# 15, the default language version for `net11.0`.

## Cases

Each case is a sealed record that inherits `SuccessfulOutcome` or `UnsuccessfulOutcome`. Declare your own, or
use the shared failures:

- `ValidationFailedOutcome`
- `InvalidRequestOutcome`
- `NotFoundOutcome`
- `AccessDeniedOutcome`
- `ConflictOutcome`
- `ServiceUnavailableOutcome`

Each case takes an ordered snapshot of its
[notifications](https://github.com/axiotypic/axiotypic-dotnet/blob/main/outcomes/src/Axiotypic.Notifications/README.md).
Changes to the original list do not affect the snapshot. A successful case accepts warnings. Assigning an `Error` or
`Critical` notification to it throws an `ArgumentException`.

Equality compares the case, its `ResultId`, its notifications in order and its own values. Two calls to
`new NotFoundOutcome()` give different identifiers. A `with` expression keeps the identifier unless you replace it.
To check only the case, use a type pattern such as `is NotFoundOutcome`.

## The common view

For a `partial` union that implements `IOutcomeUnion`, the generator adds `AsOutcome` unless the union implements it.
The generated property returns the selected case as an `Outcome`, so shared code can read `IsSuccess` and
`Notifications` without knowing the union. It throws an `InvalidOperationException` for a `default` union, which
has no case.

The generator checks the cases of every union that implements the contract, even one that declares `AsOutcome`.

| Diagnostic | Meaning |
| --- | --- |
| `AXOG0001` | The union needs an `AsOutcome`, but it or a type that contains it is not `partial`, or is `file`-scoped |
| `AXOG0002` | A case is not a sealed record that inherits the success or failure base |

## Use your own contract

To generate `AsOutcome` for other types, set these MSBuild properties to their metadata names:

| Property | Default |
| --- | --- |
| `OutcomeUnionContract` | `Axiotypic.Outcomes.IOutcomeUnion` |
| `OutcomeUnionSuccessBase` | `SuccessfulOutcome` in the contract's namespace |
| `OutcomeUnionFailureBase` | `UnsuccessfulOutcome` in the contract's namespace |

The contract must declare or inherit a public instance getter named `AsOutcome`. Its return type must cover every
case. If the union implements the same generic contract with different type arguments, implement any other return
types explicitly. The generator can add only one public `AsOutcome` property.

If you name a different contract, the generator ignores unions that implement only `IOutcomeUnion`.

## Sending outcomes to clients

`Outcome.ToString()` returns only the case name. By default, `JsonSerializer` writes the selected case of a union,
including its public data, `ResultId` and notifications. Map it to a response type that exposes only what the
client may see.

By default, `JsonSerializer` cannot tell which record to read when several cases use JSON objects. It can read a
single case, which lets a client supply the `ResultId` and notifications. A list that the case rejects causes an
`ArgumentException`. Use a separate request type for input from outside your program.
