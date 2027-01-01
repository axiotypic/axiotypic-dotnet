// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>The kind, version, settings and planned comparisons for one analysis method.</summary>
/// <remarks>
/// Modeling runs no method. A library that does reads <see cref="Kind"/>, <see cref="Version"/> and <see cref="Settings"/>,
/// and refuses a kind or a version that it does not know.
/// </remarks>
public sealed class MethodSpec
{
    private readonly ImmutableArray<string> _estimandIds;

    private MethodSpec(string id, string kind, int version, ImmutableArray<string> estimandIds, MethodValues settings,
        bool isRandomized, PhiloxStreamRange? streams, MethodCode? code)
    {
        Id = id;
        Kind = kind;
        Version = version;
        Settings = settings;
        IsRandomized = isRandomized;
        Streams = streams;
        Code = code;
        _estimandIds = estimandIds;
    }

    /// <summary>Gets the name of the method in its plan.</summary>
    public string Id { get; }

    /// <summary>Gets the kind of method. The library that runs it chooses this text.</summary>
    public string Kind { get; }

    /// <summary>Gets the version of the settings of this kind, from 1 up.</summary>
    public int Version { get; }

    /// <summary>Gets the names of the estimands that the method reports, in the order given.</summary>
    public IReadOnlyList<string> EstimandIds => _estimandIds;

    /// <summary>Gets the settings. They are the same in every study.</summary>
    public MethodValues Settings { get; }

    /// <summary>Gets where the code of the method is, or null if a library runs it from <see cref="Settings"/>.</summary>
    public MethodCode? Code { get; }

    /// <summary>Gets whether the method draws random numbers, so that its result can depend on a seed.</summary>
    public bool IsRandomized { get; }

    /// <summary>Gets the streams for seed 0, or null if there are none or they are unknown. Only the seed differs between requests.</summary>
    internal PhiloxStreamRange? Streams { get; }

    /// <summary>Declares a method that draws no random numbers.</summary>
    /// <remarks>
    /// Nothing can check that. If you write the method yourself, name its code with <see cref="WithCode"/>. If it does draw some, say so with <see cref="WithStreams"/> or
    /// <see cref="WithUnknownStreams"/>. A replication could otherwise use the same ones again without a warning.
    /// </remarks>
    /// <param name="id">The name of the method, which must be the only one with that name in its plan.</param>
    /// <param name="kind">The kind of method. The library that runs it chooses this text.</param>
    /// <param name="version">The version of the settings of this kind, from 1 up.</param>
    /// <param name="estimandIds">The names of one or more different estimands of the plan.</param>
    /// <exception cref="ArgumentException">A name is blank or is not valid text, or there is no estimand, or one is repeated.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The version is not positive.</exception>
    public static MethodSpec Create(string id, string kind, int version, params string[] estimandIds)
    {
        PlanText.Require(id, nameof(id));
        PlanText.Require(kind, nameof(kind));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(version);
        ArgumentNullException.ThrowIfNull(estimandIds);
        var own = estimandIds.ToImmutableArray();
        foreach (var estimand in own)
        {
            PlanText.Require(estimand, nameof(estimandIds));
        }

        return own.Length > 0 && own.Distinct(StringComparer.Ordinal).Count() == own.Length
            ? new MethodSpec(id, kind, version, own, MethodValues.Empty, false, null, null)
            : throw new ArgumentException("Supply one or more different estimands.", nameof(estimandIds));
    }

    /// <summary>Copies the method with these settings in place of the ones it has.</summary>
    /// <remarks>Give every setting that can change the result, even one with its default value. A default can change later.</remarks>
    public MethodSpec WithSettings(MethodValues settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return new MethodSpec(Id, Kind, Version, _estimandIds, settings, IsRandomized, Streams, Code);
    }

    /// <summary>Copies the method and says which code runs it.</summary>
    /// <remarks>
    /// <para>
    /// Use it for a method that you write yourself, such as a model that you build in a function. The kind and the settings do not
    /// say what such code does, and nothing can check that you named it. Without this, a reader of the plan cannot repeat the method.
    /// </para>
    /// <para>
    /// Another version of the code makes another plan. A replay then refuses it, and a replication has to say why it changed.
    /// Do not use this for a method that a library runs from its settings, because the library then refuses the method.
    /// </para>
    /// </remarks>
    public MethodSpec WithCode(MethodCode code)
    {
        ArgumentNullException.ThrowIfNull(code);
        return new MethodSpec(Id, Kind, Version, _estimandIds, Settings, IsRandomized, Streams, code);
    }

    /// <summary>Copies the method and states which random numbers it draws.</summary>
    /// <remarks>
    /// The method uses run 0 of the operation, and jobs 0 to <paramref name="count"/> minus 1. The seed comes from the
    /// request, so two studies with different seeds use distinct streams.
    /// </remarks>
    /// <param name="operation">The operation that <see cref="PhiloxStreams"/> has for this method.</param>
    /// <param name="count">The number of jobs with a stream of their own, such as the number of chains.</param>
    /// <exception cref="ArgumentOutOfRangeException">The operation is unknown, or the count is not from 1 to 2^32.</exception>
    public MethodSpec WithStreams(RandomStreamOperation operation, long count) =>
        new(Id, Kind, Version, _estimandIds, Settings, true, new PhiloxStreamRange(0, operation, count), Code);

    /// <summary>Copies the method and states that it draws random numbers, and that the plan cannot say which.</summary>
    /// <remarks>
    /// Use it for a sampler that has its own generator or its own seed. A replication cannot tell whether such a method would
    /// draw the numbers of the earlier run again, so the check blocks it with <see cref="RunIssueCode.StreamIdentityUnknown"/>.
    /// Use <see cref="WithStreams"/> if you know the streams.
    /// </remarks>
    public MethodSpec WithUnknownStreams() => new(Id, Kind, Version, _estimandIds, Settings, true, null, Code);

    /// <summary>Gets the random streams that a seed gives to the method.</summary>
    /// <remarks>It is null if the method draws no random numbers or its streams are unknown. <see cref="IsRandomized"/> tells the two apart.</remarks>
    public PhiloxStreamRange? FindStreams(ulong seed) =>
        Streams is { } streams ? new PhiloxStreamRange(seed, streams.Operation, streams.Count) : null;
}
