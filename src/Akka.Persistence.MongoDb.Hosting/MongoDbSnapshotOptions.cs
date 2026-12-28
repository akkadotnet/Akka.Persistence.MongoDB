using Akka.Persistence.MongoDb.Snapshot;

#nullable enable
namespace Akka.Persistence.MongoDb.Hosting;

public class MongoDbSnapshotOptions : MongoDbSnapshotOptionsBase<MongoDbSnapshotStore>
{
    public MongoDbSnapshotOptions() : this(true)
    {
    }

    public MongoDbSnapshotOptions(bool isDefault, string identifier = "mongodb") : base(isDefault, identifier)
    {
    }
}
