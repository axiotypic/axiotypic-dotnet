// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Notifications;

namespace Axiotypic.Outcomes.Tests;

public sealed partial class OutcomeTests
{
    private sealed record Found<T>(T Value) : SuccessfulOutcome;
    private partial union Lookup<T>(Found<T>, NotFoundOutcome) : IOutcomeUnion;

    [Fact]
    public void A_single_value_query_preserves_the_case_id_value_and_warning_snapshot()
    {
        var warning = Notification.Warning("TEST123001", "A warning.");
        var input = new List<Notification> { warning };
        var id = Guid.NewGuid();
        var found = new Found<int>(0) { ResultId = id, Notifications = input };
        Lookup<int> result = found;
        input.Clear();

        Assert.Same(found, result.AsOutcome);
        Assert.True(result.AsOutcome.IsSuccess);
        Assert.Equal(id, result.AsOutcome.ResultId);
        Assert.Same(warning, Assert.Single(((IHasNotifications)result.AsOutcome).Notifications));
        Assert.Equal(0, result switch
        {
            Found<int> value => value.Value,
            NotFoundOutcome => -1,
            null => throw new InvalidOperationException(),
        });
    }

    [Fact]
    public void Empty_union_is_a_contract_fault_and_a_declared_missing_case_is_an_ordinary_failure()
    {
        Assert.Throws<InvalidOperationException>(() => default(Lookup<int>).AsOutcome);
        Lookup<int> missing = new NotFoundOutcome();
        Assert.False(missing.AsOutcome.IsSuccess);
        Assert.Empty(missing.AsOutcome.Notifications);
        Assert.NotEqual(Guid.Empty, missing.AsOutcome.ResultId);
    }

    [Fact]
    public void Copies_enforce_the_notification_invariants()
    {
        var error = Notification.Error("TEST123002", "Invalid.") with { Field = "name" };
        var ok = new Found<string>("private payload");
        Assert.Throws<ArgumentException>(() => ok with { Notifications = [error] });
        Assert.Throws<ArgumentException>(() => ok with { Notifications = [null!] });
        Assert.Throws<ArgumentNullException>(() => ok with { Notifications = null! });
        var failed = new ValidationFailedOutcome { Notifications = [error] };
        Assert.Same(error, Assert.Single(failed.Notifications));
        Assert.DoesNotContain(ok.Value, ok.ToString(), StringComparison.Ordinal);
    }
}
