// -----------------------------------------------------------------------
// <copyright file="MongoDbJournalWriteSpec.cs" company="Akka.NET Project">
//     Copyright (C) 2013-2026 .NET Foundation <https://github.com/akkadotnet/akka.net>
// </copyright>
// -----------------------------------------------------------------------

#nullable enable
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using Akka.Actor;
using Akka.Configuration;
using Akka.Persistence;
using Akka.Persistence.Journal;
using Akka.TestKit;
using Xunit;

namespace Akka.Persistence.MongoDb.Tests;

[Collection("MongoDbSpec")]
public sealed class MongoDbTransactionJournalWriteSpec : MongoDbJournalWriteSpecBase
{
    public MongoDbTransactionJournalWriteSpec(ITestOutputHelper output, DatabaseFixture databaseFixture)
        : base(output, databaseFixture, transaction: true)
    {
    }
}

[Collection("MongoDbSpec")]
public sealed class MongoDbNonTransactionJournalWriteSpec : MongoDbJournalWriteSpecBase
{
    public MongoDbNonTransactionJournalWriteSpec(ITestOutputHelper output, DatabaseFixture databaseFixture)
        : base(output, databaseFixture, transaction: false)
    {
    }
}

public abstract class MongoDbJournalWriteSpecBase : Akka.TestKit.Xunit.TestKit, IClassFixture<DatabaseFixture>
{
    private static int _databaseId;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private readonly IActorRef _journal;

    protected MongoDbJournalWriteSpecBase(ITestOutputHelper output, DatabaseFixture databaseFixture, bool transaction)
        : base(CreateSpecConfig(databaseFixture, transaction), nameof(MongoDbJournalWriteSpecBase), output)
    {
        _journal = Persistence.Instance.Apply((ExtendedActorSystem)Sys).JournalFor(null);
    }

    [Fact(DisplayName = "Should_write_and_replay_single_then_multi_event_atomic_writes_in_order")]
    public async Task Should_write_and_replay_single_then_multi_event_atomic_writes_in_order()
    {
        var persistenceId = $"mixed-write-{Guid.NewGuid():N}";
        var expected = new[]
        {
            (SequenceNr: 1L, Payload: "first"),
            (SequenceNr: 2L, Payload: "second"),
            (SequenceNr: 3L, Payload: "third"),
            (SequenceNr: 4L, Payload: "fourth")
        };
        var requestProbe = CreateTestProbe();

        _journal.Tell(new WriteMessages(
            new IPersistentEnvelope[]
            {
                Write(persistenceId, expected[0].SequenceNr, expected[0].Payload),
                Write(persistenceId, expected[1..])
            },
            requestProbe.Ref,
            actorInstanceId: 1));

        await ExpectAsync<WriteMessagesSuccessful>(requestProbe);
        foreach (var item in expected)
        {
            var success = await ExpectAsync<WriteMessageSuccess>(requestProbe);
            Assert.Equal(persistenceId, success.Persistent.PersistenceId);
            Assert.Equal(item.SequenceNr, success.Persistent.SequenceNr);
            Assert.Equal(item.Payload, success.Persistent.Payload);
        }

        var replayProbe = CreateTestProbe();
        _journal.Tell(new ReplayMessages(1, long.MaxValue, long.MaxValue, persistenceId, replayProbe.Ref));

        foreach (var item in expected)
        {
            var replayed = await ExpectAsync<ReplayedMessage>(replayProbe);
            Assert.Equal(persistenceId, replayed.Persistent.PersistenceId);
            Assert.Equal(item.SequenceNr, replayed.Persistent.SequenceNr);
            Assert.Equal(item.Payload, replayed.Persistent.Payload);
        }

        var recovery = await ExpectAsync<RecoverySuccess>(replayProbe);
        Assert.Equal(4L, recovery.HighestSequenceNr);
    }

    [Fact(DisplayName = "Should_reject_singleton_duplicate_id_and_keep_original_event")]
    public async Task Should_reject_singleton_duplicate_id_and_keep_original_event()
    {
        var persistenceId = $"duplicate-write-{Guid.NewGuid():N}";
        var requestProbe = CreateTestProbe();

        _journal.Tell(new WriteMessages(
            new IPersistentEnvelope[] { Write(persistenceId, 1L, "original") },
            requestProbe.Ref,
            actorInstanceId: 2));

        await ExpectAsync<WriteMessagesSuccessful>(requestProbe);
        var firstSuccess = await ExpectAsync<WriteMessageSuccess>(requestProbe);
        Assert.Equal("original", firstSuccess.Persistent.Payload);

        _journal.Tell(new WriteMessages(
            new IPersistentEnvelope[] { Write(persistenceId, 1L, "replacement") },
            requestProbe.Ref,
            actorInstanceId: 2));

        await ExpectAsync<WriteMessagesSuccessful>(requestProbe);
        var rejection = await ExpectAsync<WriteMessageRejected>(requestProbe);
        Assert.NotNull(rejection.Cause);
        Assert.Equal(persistenceId, rejection.Persistent.PersistenceId);
        Assert.Equal(1L, rejection.Persistent.SequenceNr);
        Assert.Equal("replacement", rejection.Persistent.Payload);

        var replayProbe = CreateTestProbe();
        _journal.Tell(new ReplayMessages(1, long.MaxValue, long.MaxValue, persistenceId, replayProbe.Ref));

        var replayed = await ExpectAsync<ReplayedMessage>(replayProbe);
        Assert.Equal(persistenceId, replayed.Persistent.PersistenceId);
        Assert.Equal(1L, replayed.Persistent.SequenceNr);
        Assert.Equal("original", replayed.Persistent.Payload);
        var recovery = await ExpectAsync<RecoverySuccess>(replayProbe);
        Assert.Equal(1L, recovery.HighestSequenceNr);
    }

    private static AtomicWrite Write(string persistenceId, long sequenceNr, string payload)
        => new(new Persistent(payload, sequenceNr, persistenceId, string.Empty, false, ActorRefs.NoSender, "mongo-write-spec"));

    private static async Task<T> ExpectAsync<T>(TestProbe probe)
        => await probe.ExpectMsgAsync<T>(Timeout, cancellationToken: TestContext.Current.CancellationToken);

    private static AtomicWrite Write(string persistenceId, IReadOnlyList<(long SequenceNr, string Payload)> events)
    {
        var payloads = ImmutableList.CreateBuilder<IPersistentRepresentation>();
        foreach (var item in events)
            payloads.Add(new Persistent(item.Payload, item.SequenceNr, persistenceId, string.Empty, false, ActorRefs.NoSender, "mongo-write-spec"));

        return new AtomicWrite(payloads.ToImmutable());
    }

    private static Config CreateSpecConfig(DatabaseFixture databaseFixture, bool transaction)
    {
        var databaseId = Interlocked.Increment(ref _databaseId);
        var specString = $$"""
            akka.test.single-expect-default = 10s
            akka.persistence {
                publish-plugin-commands = on
                journal {
                    plugin = "akka.persistence.journal.mongodb"
                    mongodb {
                        class = "Akka.Persistence.MongoDb.Journal.MongoDbJournal, Akka.Persistence.MongoDb"
                        connection-string = "{{databaseFixture.MongoDbConnectionString(databaseId)}}"
                        use-write-transaction = {{(transaction ? "on" : "off")}}
                        auto-initialize = on
                        collection = "EventJournal"
                    }
                }
            }
            """;

        return ConfigurationFactory.ParseString(specString)
            .WithFallback(MongoDbPersistence.DefaultConfiguration());
    }
}
