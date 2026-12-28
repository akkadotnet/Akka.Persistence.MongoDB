using System;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using Akka.Actor;
using Akka.Configuration;
using Akka.Hosting;
using Akka.Persistence.Hosting;
using Akka.Persistence.MongoDb.Snapshot;

#nullable enable
namespace Akka.Persistence.MongoDb.Hosting;

/// <summary>
/// The settings shared by <see cref="MongoDbSnapshotOptions"/> and <see cref="MongoDbGridFsSnapshotOptions"/>.
/// </summary>
/// <typeparam name="TStore">The snapshot store actor these options configure.</typeparam>
public abstract class MongoDbSnapshotOptionsBase<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors | DynamicallyAccessedMemberTypes.Interfaces)] TStore>
    : SnapshotOptions<TStore> where TStore : ActorBase
{
    private static readonly Config Default = MongoDbPersistence.DefaultConfiguration()
        .GetConfig(MongoDbSnapshotSettings.SnapshotStoreConfigPath);

    protected MongoDbSnapshotOptionsBase(bool isDefault, string identifier) : base(isDefault)
    {
        Identifier = identifier;
        AutoInitialize = true;
    }

    public virtual Type Type { get; } = typeof(TStore);
    
    /// <summary>
    /// Connection string used to access the MongoDb, also specifies the database.
    /// </summary>
    public string ConnectionString { get; set; } = "";

    /// <summary>
    /// Name of the collection for the event journal or snapshots
    /// </summary>
    public string? Collection { get; set; }

    /// <summary>
    /// Write Transaction
    /// </summary>
    public bool? UseWriteTransaction { get; set; }

    /// <summary>
    /// Read Transaction
    /// </summary>
    public bool? UseReadTransaction { get; set; }

    /// <summary>
    /// When true, enables BSON serialization (which breaks features like Akka.Cluster.Sharding, AtLeastOnceDelivery, and so on.)
    /// </summary>
    public bool? LegacySerialization { get; set; }

    /// <summary>
    /// Timeout for individual database operations.
    /// </summary>
    /// <remarks>
    /// Defaults to 10s.
    /// </remarks>
    public TimeSpan? CallTimeout { get; set; }

    public override string Identifier { get; set; }
    protected override Config InternalDefaultConfig { get; } = Default;

    protected override StringBuilder Build(StringBuilder sb)
    {
        sb.AppendLine($"class = {Type.AssemblyQualifiedName.ToHocon()}");
        
        sb.AppendLine($"connection-string = {ConnectionString.ToHocon()}");
        
        if(UseWriteTransaction is not null)
            sb.AppendLine($"use-write-transaction = {UseWriteTransaction.ToHocon()}");
        
        if(UseReadTransaction is not null)
            sb.AppendLine($"use-read-transaction = {UseReadTransaction.ToHocon()}");
        
        if(Collection is not null)
            sb.AppendLine($"collection = {Collection.ToHocon()}");
        
        if(LegacySerialization is not null)
            sb.AppendLine($"legacy-serialization = {LegacySerialization.ToHocon()}");
        
        if(CallTimeout is not null)
            sb.AppendLine($"call-timeout = {CallTimeout.ToHocon()}");

        return base.Build(sb);
    }
}