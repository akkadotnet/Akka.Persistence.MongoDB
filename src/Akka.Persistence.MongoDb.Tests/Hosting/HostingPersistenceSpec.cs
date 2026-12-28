// -----------------------------------------------------------------------
//  <copyright file="HostingPersistenceSpec.cs" company="Akka.NET Project">
//      Copyright (C) 2013-2025 .NET Foundation <https://github.com/akkadotnet/akka.net>
//  </copyright>
// -----------------------------------------------------------------------

using System;
using System.Linq;
using System.Threading.Tasks;
using Akka.Actor;
using Akka.Hosting;
using Akka.Persistence.Hosting;
using Akka.Persistence.MongoDb.Hosting;
using Akka.Persistence.MongoDb.Query;
using Akka.Persistence.Query;
using Akka.Streams;
using Akka.Streams.Dsl;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Driver;
using Xunit;

namespace Akka.Persistence.MongoDb.Tests.Hosting;

/// <summary>
/// The journal, snapshot store and read journal work through the Hosting extension, with dynamic type
/// loading on or off, and the snapshot lands in the store the options name. Payloads are byte[], which
/// has a serializer built into Akka.NET.
/// </summary>
public abstract class HostingPersistenceSpecBase : Akka.Hosting.TestKit.TestKit
{
    protected HostingPersistenceSpecBase(ITestOutputHelper output, string connectionString)
        : base(output: output)
    {
        ConnectionString = connectionString;
    }

    protected string ConnectionString { get; }

    protected async Task<(long Documents, long GridFsFiles)> PersistAndRecover()
    {
        var persistenceId = "hosting-" + Guid.NewGuid().ToString("N");
        var payload = new byte[] { 1, 2, 3 };
        var probe = CreateTestProbe();

        var writer = Sys.ActorOf(Props.Create(() => new PayloadActor(persistenceId, probe.Ref)));
        writer.Tell(payload);
        await probe.ExpectMsgAsync<SaveSnapshotSuccess>(TimeSpan.FromSeconds(10));

        Sys.ActorOf(Props.Create(() => new PayloadActor(persistenceId, probe.Ref)));
        Assert.Equal(payload, await probe.ExpectMsgAsync<byte[]>(TimeSpan.FromSeconds(10)));

        var events = await Sys.ReadJournalFor<MongoDbReadJournal>(MongoDbReadJournal.Identifier)
            .CurrentEventsByPersistenceId(persistenceId, 0L, long.MaxValue)
            .RunWith(Sink.Seq<EventEnvelope>(), Sys.Materializer());
        Assert.Single(events);

        var url = new MongoUrl(ConnectionString);
        var database = new MongoClient(url).GetDatabase(url.DatabaseName);
        Task<long> Count(string collection) =>
            database.GetCollection<BsonDocument>(collection).CountDocumentsAsync(new BsonDocument());

        return (await Count("SnapshotStore"), await Count("SnapshotStore.files"));
    }

    private sealed class PayloadActor : ReceivePersistentActor
    {
        public PayloadActor(string persistenceId, IActorRef probe)
        {
            PersistenceId = persistenceId;
            Command<byte[]>(bytes => Persist(bytes, SaveSnapshot));
            Command<SaveSnapshotSuccess>(success => probe.Tell(success));
            Recover<SnapshotOffer>(offer => probe.Tell(offer.Snapshot));
        }

        public override string PersistenceId { get; }
    }
}

[Collection("MongoDbSpec")]
public class HostingPersistenceSpec : HostingPersistenceSpecBase, IClassFixture<DatabaseFixture>
{
    public HostingPersistenceSpec(ITestOutputHelper output, DatabaseFixture fixture)
        : base(output, fixture.ConnectionString)
    {
    }

    protected override void ConfigureAkka(AkkaConfigurationBuilder builder, IServiceProvider provider)
    {
        builder.WithMongoDbPersistence(ConnectionString);
    }

    [Fact]
    public async Task Snapshot_options_should_use_the_snapshot_store()
    {
        Assert.Equal((1L, 0L), await PersistAndRecover());
    }
}

/// <summary>
/// The generic Akka.Persistence.Hosting methods don't add the plugin's default HOCON, so the read journal has to
/// bring its own defaults.
/// </summary>
[Collection("MongoDbSpec")]
public class GenericHostingPersistenceSpec : HostingPersistenceSpecBase, IClassFixture<DatabaseFixture>
{
    public GenericHostingPersistenceSpec(ITestOutputHelper output, DatabaseFixture fixture)
        : base(output, fixture.ConnectionString)
    {
    }

    protected override void ConfigureAkka(AkkaConfigurationBuilder builder, IServiceProvider provider)
    {
        builder.WithJournalAndSnapshot(
            new MongoDbJournalOptions { ConnectionString = ConnectionString },
            new MongoDbSnapshotOptions { ConnectionString = ConnectionString });
    }

    [Fact]
    public async Task Read_journal_should_see_events_without_the_plugin_extension_method()
    {
        Assert.Equal((1L, 0L), await PersistAndRecover());
    }
}

[Collection("MongoDbSpec")]
public class GridFsHostingPersistenceSpec : HostingPersistenceSpecBase, IClassFixture<DatabaseFixture>
{
    private object _callbackOptions;

    public GridFsHostingPersistenceSpec(ITestOutputHelper output, DatabaseFixture fixture)
        : base(output, fixture.ConnectionString)
    {
    }

    protected override void ConfigureServices(HostBuilderContext context, IServiceCollection services)
    {
        base.ConfigureServices(context, services);
        services.AddHealthChecks();
    }

    protected override void ConfigureAkka(AkkaConfigurationBuilder builder, IServiceProvider provider)
    {
        // the store follows the options instance, not the variable's type
        MongoDbSnapshotOptions snapshotOptions = new MongoDbGridFsSnapshotOptions { ConnectionString = ConnectionString };

        builder.WithMongoDbPersistence(
            new MongoDbJournalOptions { ConnectionString = ConnectionString },
            snapshotOptions,
            snapshotBuilder: snapshot =>
            {
                _callbackOptions = snapshot.Options;
                snapshot.WithConnectivityCheck();
            });
    }

    [Fact]
    public async Task GridFs_snapshot_options_should_use_the_GridFs_store()
    {
        Assert.Equal((0L, 1L), await PersistAndRecover());

        // callbacks see the user's own options, unless dynamic type loading is off
        var dynamicTypeLoading = !AppContext.TryGetSwitch("Akka.DynamicTypeLoading", out var enabled) || enabled;
        Assert.Equal(dynamicTypeLoading, _callbackOptions is MongoDbGridFsSnapshotOptions);

        var check = Assert.Single(Host.Services.GetRequiredService<IOptions<HealthCheckServiceOptions>>().Value.Registrations,
            r => r.Tags.Contains("snapshot-store"));
        Assert.Equal("Akka.Persistence.MongoDB.SnapshotStore.mongodb.Connectivity", check.Name);
        Assert.Equal(new[] { "akka", "connectivity", "mongodb", "persistence", "snapshot-store" }, check.Tags.Order());
    }
}

[Collection("MongoDbSpec")]
public class GridFsSnapshotOnlyHostingPersistenceSpec : HostingPersistenceSpecBase, IClassFixture<DatabaseFixture>
{
    public GridFsSnapshotOnlyHostingPersistenceSpec(ITestOutputHelper output, DatabaseFixture fixture)
        : base(output, fixture.ConnectionString)
    {
    }

    protected override void ConfigureAkka(AkkaConfigurationBuilder builder, IServiceProvider provider)
    {
        builder
            .WithMongoDbPersistence(new MongoDbJournalOptions { ConnectionString = ConnectionString })
            .WithMongoDbPersistence(snapshotOptions: new MongoDbGridFsSnapshotOptions(true, "large") { ConnectionString = ConnectionString });
    }

    [Fact]
    public async Task GridFs_snapshot_options_should_work_alone_with_a_custom_identifier()
    {
        Assert.Equal((0L, 1L), await PersistAndRecover());
        Assert.Equal("akka.persistence.snapshot-store.large", Sys.Settings.Config.GetString("akka.persistence.snapshot-store.plugin"));
    }
}
