using Akka.Persistence.MongoDb.Snapshot;

#nullable enable
namespace Akka.Persistence.MongoDb.Hosting;

public class MongoDbGridFsSnapshotOptions : MongoDbSnapshotOptionsBase<MongoDbGridFsSnapshotStore>
{
    public MongoDbGridFsSnapshotOptions() : this(true)
    {
    }

    public MongoDbGridFsSnapshotOptions(bool isDefault, string identifier = "mongodb") : base(isDefault, identifier)
    {
    }
}