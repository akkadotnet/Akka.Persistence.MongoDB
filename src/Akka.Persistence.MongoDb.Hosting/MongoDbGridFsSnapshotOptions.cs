using System;
using System.Text;
using Akka.Configuration;
using Akka.Hosting;
using Akka.Persistence.Hosting;
using Akka.Persistence.MongoDb.Snapshot;

#nullable enable
namespace Akka.Persistence.MongoDb.Hosting;

public class MongoDbGridFsSnapshotOptions : MongoDbSnapshotOptions
{
    public MongoDbGridFsSnapshotOptions() : this(true)
    {
    }

    public MongoDbGridFsSnapshotOptions(bool isDefault, string identifier = "mongodb") : base(isDefault, identifier)
    {
    }

    public override Type Type { get; } = typeof(MongoDbGridFsSnapshotStore);
}

/// <summary>
/// The GridFS options derive from <see cref="MongoDbSnapshotOptions"/>, whose type names the normal snapshot
/// store. Registering these instead names the GridFS store in code, for when dynamic type loading is off.
/// </summary>
internal sealed class GridFsSnapshotRegistration : SnapshotOptions<MongoDbGridFsSnapshotStore>
{
    public GridFsSnapshotRegistration(MongoDbGridFsSnapshotOptions options) : base(options.IsDefaultPlugin)
    {
        Options = options;
        AutoInitialize = options.AutoInitialize;
        Serializer = options.Serializer;
    }

    public MongoDbGridFsSnapshotOptions Options { get; }

    public override string Identifier
    {
        get => Options.Identifier;
        set => Options.Identifier = value;
    }

    protected override Config InternalDefaultConfig => Options.DefaultConfig.GetConfig(Options.PluginId);

    // already the whole HOCON block, so base.Build isn't called
    protected override StringBuilder Build(StringBuilder sb) => sb.Append(Options);
}
