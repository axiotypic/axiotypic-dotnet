// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.Metrics;

namespace Axiotypic.Cosmos.ChangeFeed;

/// <summary>
/// The names that the change feed metrics are published under. They apply to every processor in the host.
/// </summary>
/// <remarks>
/// Set them with <c>services.Configure&lt;ChangeFeedMetricsOptions&gt;(…)</c>, for example to keep names
/// that existing dashboards and alerts use.
/// </remarks>
public sealed class ChangeFeedMetricsOptions
{
    /// <summary>
    /// The default for <see cref="MeterName"/>.
    /// </summary>
    public const string DefaultMeterName = "Axiotypic.Cosmos.ChangeFeed";

    /// <summary>
    /// The default for <see cref="InstrumentPrefix"/>.
    /// </summary>
    public const string DefaultInstrumentPrefix = "cosmos.change_feed";

    /// <summary>
    /// Gets or sets the name of the <see cref="Meter"/>. A metrics library collects only the meters that
    /// you name to it. The default is <see cref="DefaultMeterName"/>.
    /// </summary>
    public string MeterName { get; set; } = DefaultMeterName;

    /// <summary>
    /// Gets or sets the start of each instrument's name, without a final period. For example,
    /// <c>orders.feed</c> gives <c>orders.feed.items.processed</c>. The default is
    /// <see cref="DefaultInstrumentPrefix"/>.
    /// </summary>
    public string InstrumentPrefix { get; set; } = DefaultInstrumentPrefix;
}
