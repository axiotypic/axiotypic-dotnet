// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.Azure.Cosmos;

namespace Axiotypic.Cosmos.ChangeFeed;

/// <summary>
/// Settings for one change feed processor: the containers it uses, where it starts and how it treats
/// failures.
/// </summary>
/// <remarks>
/// They are named options, whose name is the processor name. The host copies them when it starts, and the health check
/// then uses the same copy. A later change, such as a configuration reload, has no effect on either until you restart
/// the host. A <see cref="ChangeFeedBatchProcessor"/> that you create keeps a reference to the options that you give it.
/// </remarks>
public sealed class ChangeFeedHostOptions
{
    private object? _clientServiceKey;

    // The last key set under each name, to tell whether the two disagree.
    private object? _keyFromCurrentName;
    private object? _keyFromObsoleteName;

    /// <summary>
    /// The default for <see cref="MaxAttempts"/>.
    /// </summary>
    public const int DefaultMaxAttempts = 5;

    /// <summary>
    /// The default for <see cref="MaxQuarantinedDocumentBytes"/>, 64 KiB.
    /// </summary>
    public const int DefaultMaxQuarantinedDocumentBytes = 64 * 1024;

    /// <summary>
    /// The default for <see cref="RetryDelay"/>, one second.
    /// </summary>
    public static readonly TimeSpan DefaultRetryDelay = TimeSpan.FromSeconds(1);

    /// <summary>
    /// The default for <see cref="MaxRetryDelay"/>, 30 seconds.
    /// </summary>
    public static readonly TimeSpan DefaultMaxRetryDelay = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Gets or sets whether the processor runs. The default is <see langword="false"/>, so that code can
    /// be deployed before its containers exist. The host does not validate the other settings until it is
    /// <see langword="true"/>. A <see cref="ChangeFeedBatchProcessor"/> ignores it.
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// Gets or sets the processor name.
    /// <see cref="ChangeFeedServiceCollectionExtensions.AddCosmosChangeFeedProcessor"/> sets it, and ignores
    /// any other value from its callback.
    /// </summary>
    /// <remarks>
    /// <para>
    /// If a later <c>Configure</c> or <c>PostConfigure</c> changes it and the processor is enabled, the host throws an
    /// <see cref="Microsoft.Extensions.Options.OptionsValidationException"/> when it starts. To keep the
    /// position that a processor saved under the other name, register it with that name before you remove the setting.
    /// </para>
    /// <para>
    /// The Cosmos SDK starts the id of each lease with it, so it identifies the processor's position in
    /// the feed. A processor with a new name starts again from its start position. Processors with
    /// different names can share a lease container. The name also appears in quarantine records and as a
    /// metric tag. It cannot contain <c>/</c>, <c>\</c>, <c>?</c>, <c>#</c>, <c>%</c> or
    /// <c>'</c>.
    /// </para>
    /// </remarks>
    public string ProcessorName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the version of the code that processes the items. Each quarantine record keeps it, so
    /// that you can tell records from before a fix from later ones. It does not affect the leases. The
    /// default is <c>1</c>.
    /// </summary>
    public string ProcessorVersion { get; set; } = "1";

    /// <summary>
    /// Gets or sets the name that identifies this running instance as the owner of a lease, or
    /// <see langword="null"/> (the default) for the machine name and process ID, such as
    /// <c>web-1/4711</c>.
    /// </summary>
    /// <remarks>
    /// Instances that share a processor name divide its leases, so each one must have an instance name of
    /// its own. Two with the same name both process the same leases.
    /// </remarks>
    public string? InstanceName { get; set; }

    /// <summary>
    /// Gets or sets the service key of the <see cref="CosmosClient"/> to use, or <see langword="null"/>
    /// (the default) for the client registered without a key.
    /// </summary>
    /// <remarks>
    /// It is the key that you gave to a method such as <c>AddKeyedSingleton</c>. It is not the key of a Cosmos DB
    /// account, so do not put a credential here. A key from configuration is a <see cref="string"/>, and it finds only a
    /// client whose key is an equal string.
    /// </remarks>
    public object? CosmosClientServiceKey
    {
        get => _clientServiceKey;
        set => SetClientServiceKey(value, ref _keyFromCurrentName);
    }

    /// <summary>
    /// Gets or sets the value of <see cref="CosmosClientServiceKey"/>, under its name up to version 0.28.0.
    /// </summary>
    /// <remarks>
    /// An enabled processor does not start if this and <see cref="CosmosClientServiceKey"/> are set to different keys.
    /// </remarks>
    [Obsolete("CosmosClientKey has been renamed to CosmosClientServiceKey. Use CosmosClientServiceKey instead, in code and in configuration.")]
    public object? CosmosClientKey
    {
        get => _clientServiceKey;
        set => SetClientServiceKey(value, ref _keyFromObsoleteName);
    }

    /// <summary>
    /// Gets or sets the database that holds the source, lease and quarantine containers.
    /// </summary>
    public string DatabaseName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the container whose change feed the processor reads.
    /// </summary>
    public string SourceContainerName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the source container's partition key path. The default is <c>/partition</c>.
    /// </summary>
    /// <remarks>
    /// The processor uses it to read each document's partition key value, which must be a string, and
    /// stores that value on a quarantine record. Hierarchical partition keys are not supported.
    /// </remarks>
    public string SourcePartitionKeyPath { get; set; } = "/partition";

    /// <summary>
    /// Gets or sets the <c>DefaultTimeToLive</c> that the health check requires of the source container,
    /// or <see langword="null"/> (the default) not to check it.
    /// </summary>
    /// <remarks>
    /// Set it if the source documents rely on a <c>ttl</c> of their own, which Cosmos ignores in a
    /// container without a default. <c>-1</c> turns on expiry for only those documents.
    /// </remarks>
    public int? ExpectedSourceDefaultTimeToLive { get; set; }

    /// <summary>
    /// Gets or sets the container that holds the leases. It must already exist, with the partition key
    /// path <c>/id</c>, and cannot be the source container.
    /// </summary>
    public string LeaseContainerName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the container that holds the quarantine records. It must already exist, with the
    /// partition key path <c>/partition</c>, and cannot be the source or lease container. A processor with an
    /// <see cref="IChangeFeedQuarantineStore"/> of its own does not use it.
    /// </summary>
    public string QuarantineContainerName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets how long Cosmos keeps a quarantine record that this processor writes, or
    /// <see langword="null"/> (the default) to keep it until something deletes it.
    /// </summary>
    /// <remarks>
    /// Each record has a <c>ttl</c> of its own, so the quarantine container's <c>DefaultTimeToLive</c>
    /// never decides when it expires. It is in whole seconds, rounded up, or <c>-1</c> to keep the
    /// record. Cosmos ignores it unless the container has a <c>DefaultTimeToLive</c>, which the health
    /// check requires when this is set. A default of <c>-1</c> leaves items without a <c>ttl</c> in place.
    /// </remarks>
    public TimeSpan? QuarantineTimeToLive { get; set; }

    /// <summary>
    /// Gets or sets whether a lease with no saved position starts at the beginning of the source container.
    /// The default is <see langword="false"/>.
    /// </summary>
    /// <remarks>
    /// A lease has a saved position once a batch has succeeded. After that, a start position has no effect
    /// on it.
    /// </remarks>
    public bool StartFromBeginning { get; set; }

    /// <summary>
    /// Gets or sets when a lease with no saved position starts reading from. If this is
    /// <see langword="null"/> (the default) and <see cref="StartFromBeginning"/> is <see langword="false"/>,
    /// it starts with the changes made after the processor starts.
    /// </summary>
    /// <remarks>
    /// Without either setting, a processor that restarts before its first batch has succeeded misses the
    /// changes made before the restart.
    /// </remarks>
    public DateTimeOffset? StartTime { get; set; }

    /// <summary>
    /// Gets or sets the batch size to ask for, or <see langword="null"/> (the default) for the Cosmos
    /// SDK's default. A batch can contain more items than this.
    /// </summary>
    /// <remarks>
    /// The value goes to <see cref="ChangeFeedProcessorBuilder.WithMaxItems"/>, which treats it as a hint. Items that one
    /// transaction changed always arrive in the same batch, even if that makes it larger.
    /// </remarks>
    public int? MaxItemsPerBatch { get; set; }

    /// <summary>
    /// Gets or sets how long to wait before asking an idle feed for changes again, or
    /// <see langword="null"/> (the default) for the Cosmos SDK's default. It must be at least one
    /// millisecond.
    /// </summary>
    public TimeSpan? PollInterval { get; set; }

    /// <summary>
    /// Gets or sets how often to refresh the estimate of pending items. The default is one minute, and the
    /// shortest is one millisecond. Each estimate costs requests to the source and lease containers.
    /// </summary>
    public TimeSpan LagEstimateInterval { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Gets or sets how many times to attempt an item that fails transiently before the batch fails, from 1, which
    /// means no retries, to 100. The default is <see cref="DefaultMaxAttempts"/>.
    /// </summary>
    public int MaxAttempts { get; set; } = DefaultMaxAttempts;

    /// <summary>
    /// Gets or sets the longest delay before the first retry. It doubles for each later retry, up to
    /// <see cref="MaxRetryDelay"/>, and each delay is a random part of its limit. The default is
    /// <see cref="DefaultRetryDelay"/>. Zero retries at once.
    /// </summary>
    public TimeSpan RetryDelay { get; set; } = DefaultRetryDelay;

    /// <summary>
    /// Gets or sets the longest delay before any retry. It cannot be less than <see cref="RetryDelay"/>. The default is
    /// <see cref="DefaultMaxRetryDelay"/>.
    /// </summary>
    public TimeSpan MaxRetryDelay { get; set; } = DefaultMaxRetryDelay;

    /// <summary>
    /// Gets or sets the size of the largest source document that a quarantine record keeps, in bytes of
    /// UTF-8. A record for a larger one leaves it out and says so. The default is
    /// <see cref="DefaultMaxQuarantinedDocumentBytes"/>.
    /// </summary>
    /// <remarks>
    /// Zero leaves out every document. Whatever the limit, a record also leaves out a document that would make
    /// it larger or more deeply nested than Cosmos accepts.
    /// </remarks>
    public int MaxQuarantinedDocumentBytes { get; set; } = DefaultMaxQuarantinedDocumentBytes;

    /// <summary>
    /// Gets or sets whether to add the machine name to the processor name in the <c>Development</c>
    /// environment. The default is <see langword="false"/>.
    /// </summary>
    /// <remarks>
    /// Developers who share a source container then each have leases of their own and receive the whole
    /// feed, rather than divide it between them. It has no effect in any other environment.
    /// </remarks>
    public bool IsolateProcessorNamePerMachine { get; set; }

    /// <summary>
    /// Gets whether the current and the obsolete name of the client's service key were set to different keys.
    /// </summary>
    internal bool HasConflictingClientKeys =>
        _keyFromCurrentName is not null
        && _keyFromObsoleteName is not null
        && !_keyFromCurrentName.Equals(_keyFromObsoleteName);

    /// <summary>
    /// Copies the settings, so that a host does not see a later change to an object that it shares.
    /// </summary>
    internal ChangeFeedHostOptions Copy()
    {
        return (ChangeFeedHostOptions)MemberwiseClone();
    }

    private void SetClientServiceKey(object? value, ref object? keyFromName)
    {
        // For a property without a setting, the configuration binder can set the value that it has just read. That value
        // can come from the other name, so it does not count as set under this one.
        if (Equals(value, _clientServiceKey))
        {
            return;
        }

        if (value is null)
        {
            _keyFromCurrentName = _keyFromObsoleteName = null;
        }

        _clientServiceKey = keyFromName = value;
    }
}
