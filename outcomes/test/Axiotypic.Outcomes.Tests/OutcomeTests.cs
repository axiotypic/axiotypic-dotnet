// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Notifications;

namespace Axiotypic.Outcomes.Tests;

public sealed partial class OutcomeTests
{
    private sealed record Found<T>(T Value) : SuccessfulOutcome;
    private partial union Lookup<T>(Found<T>, NotFoundOutcome) : IOutcomeUnion;

    [Fact]
    public void A_single_value_query_preserves_the_case_id_value_and_warning_snapshot()
    {
        var warning = Notification.CreateWarning("TEST123001", "A warning.");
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
    public void Outcomes_without_notifications_share_one_empty_list()
    {
        var empty = new NotFoundOutcome().Notifications;

        Assert.Empty(empty);
        Assert.Same(empty, new Found<int>(0).Notifications);
        Assert.Same(empty, new ConflictOutcome { Notifications = [] }.Notifications);
        Assert.Same(empty, new ConflictOutcome { Notifications = new List<Notification>() }.Notifications);
    }

    [Fact]
    public void Copies_enforce_the_notification_invariants()
    {
        var error = Notification.CreateError("TEST123002", "Invalid.") with { Field = "name" };
        var ok = new Found<string>("private payload");
        Assert.Throws<ArgumentException>(() => ok with { Notifications = [error] });
        Assert.Throws<ArgumentException>(() => ok with { Notifications = [Notification.CreateCritical("TEST123002", "Failed.")] });
        Assert.Throws<ArgumentException>(() => ok with { Notifications = [null!] });
        Assert.Throws<ArgumentException>(() => new NotFoundOutcome { Notifications = [null!] });
        Assert.Throws<ArgumentNullException>(() => ok with { Notifications = null! });
        Assert.Throws<ArgumentException>(() => ok with { Notifications = default(ImmutableArray<Notification>) });
        var failed = new ValidationFailedOutcome { Notifications = [error] };
        Assert.Same(error, Assert.Single(failed.Notifications));
        Assert.Equal("Found", ok.ToString());
        Assert.Equal("ValidationFailedOutcome", failed.ToString());
    }

    [Fact]
    public void An_immutable_snapshot_can_be_shared_but_must_still_suit_the_case()
    {
        var failure = new NotFoundOutcome { Notifications = [Notification.CreateWarning("TEST123001", "A warning.")] };
        var found = new Found<int>(1) { Notifications = failure.Notifications };
        var copy = found with { };

        Assert.Same(failure.Notifications, found.Notifications);
        Assert.Same(found.Notifications, copy.Notifications);
        Assert.Equal(found, copy);

        var errors = new NotFoundOutcome { Notifications = [Notification.CreateError("TEST123002", "An error.")] };
        Assert.Throws<ArgumentException>("value", () => found with { Notifications = errors.Notifications });
    }

    [Fact]
    public void Notifications_keep_their_order()
    {
        Notification[] notifications =
            [Notification.CreateWarning("TEST123002", "First."), Notification.CreateWarning("TEST123001", "Second.")];

        Assert.Equal(notifications, new Found<int>(0) { Notifications = notifications }.Notifications);
    }

    [Fact]
    public void Copies_keep_the_identifier()
    {
        var found = new Found<int>(1);

        Assert.Equal(found.ResultId, (found with { Value = 2 }).ResultId);
        Assert.NotEqual(found.ResultId, new Found<int>(1).ResultId);
    }

    [Fact]
    public void Equality_compares_the_case_identifier_values_and_notifications()
    {
        var id = Guid.NewGuid();
        Found<int> Create(int value, params string[] codes) => new(value)
        {
            ResultId = id,
            Notifications = [.. codes.Select(code => Notification.CreateWarning(code, "A warning."))],
        };
        var found = Create(1, "TEST123001", "TEST123002");

        Assert.Equal(found, Create(1, "TEST123001", "TEST123002"));
        Assert.Equal(found.GetHashCode(), Create(1, "TEST123001", "TEST123002").GetHashCode());
        Assert.NotEqual(found, Create(2, "TEST123001", "TEST123002"));
        Assert.NotEqual(found, Create(1, "TEST123002", "TEST123001"));
        Assert.NotEqual(found, Create(1));
        Assert.NotEqual(found, found with { ResultId = Guid.NewGuid() });
        Assert.NotEqual<Outcome>(new NotFoundOutcome { ResultId = id }, new ConflictOutcome { ResultId = id });
    }
}
