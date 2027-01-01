using System.Text.Json;
using Microsoft.Extensions.Time.Testing;
using SpiritTracker.Api.Bots;

namespace SpiritTracker.Api.Tests;

public class BotEventTests
{
    private static BotGameUpload Game(int seed, string result) => new(seed, result, 4, 60, 90, 3, 0, 1, 2, 7, true, 6, 4, 2, 3,
        JsonDocument.Parse("""[{"turn":1,"fear":1}]""").RootElement);

    private static BotRunUpload Upload() => new("strategy", "v1.3.1", ["RiverSurgesInSunlight"], ["D"], null, null, 1,
        [Game(1, "LoseTooMuchBlight"), Game(2, "WinFearVictory")], "Haven");

    [Fact]
    public void An_upload_becomes_one_event_per_game_with_the_run_in_each()
    {
        var at = new DateTimeOffset(2027, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var events = BotGameRecorded.ForUpload(Upload(), "run-abc", at);

        Assert.Equal(2, events.Count);
        Assert.Equal([0, 1], events.Select(e => e.GameIndex));
        Assert.All(events, e =>
        {
            Assert.Equal("run-abc", e.Run.RunKey);
            Assert.Equal("Haven", e.Run.Aspect);
            Assert.Equal(2, e.Run.GameCount);
            Assert.Equal(1, e.Run.IncompleteGames);
            Assert.Equal(at, e.Run.RecordedAt);
        });
        Assert.Equal(2, events.Select(e => e.EventId).Distinct().Count());
    }

    [Fact]
    public void A_game_event_round_trips_through_json()
    {
        var e = BotGameRecorded.ForUpload(Upload(), "run-abc", DateTimeOffset.UnixEpoch)[1];
        var back = BotGameRecorded.FromJson(e.ToJson())!;

        Assert.Equal(BotGameRecorded.TypeName, back.Type);
        Assert.Equal(BotGameRecorded.SchemaVersion, back.Version);
        Assert.Equal(e.EventId, back.EventId);
        Assert.Equal("WinFearVictory", back.Game.Result);
        Assert.Equal(["D"], back.Run.Boards);
        Assert.Equal(1, back.Game.Timeline!.Value.GetArrayLength());
    }

    private static BotLiveMessage Live(string key, string session, DateTime updated, string status = "running") =>
        new(key, session, "shard " + key, status, updated.AddMinutes(-5), updated, JsonDocument.Parse("""{"games":3}""").RootElement);

    [Fact]
    public void The_live_store_keeps_the_latest_report_per_run_and_filters_by_age()
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2027, 1, 1, 12, 0, 0, TimeSpan.Zero));
        var store = new BotLiveStore(time);
        var now = time.GetUtcNow().UtcDateTime;

        store.Apply("a", Live("a", "s1", now.AddMinutes(-1)));
        store.Apply("a", Live("a", "s1", now, "finished"));          // a newer report replaces it
        store.Apply("b", Live("b", "s2", now.AddMinutes(-30)));

        var recent = store.GetRecent(15);
        Assert.Single(recent);
        Assert.Equal("finished", recent[0].Status);
        Assert.Equal(2, store.GetRecent(60).Count);
        Assert.Equal("s2", store.GetRecent(60)[0].SessionKey);        // newest session first
    }

    [Fact]
    public void A_tombstone_removes_a_run_and_changes_wake_waiters()
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2027, 1, 1, 12, 0, 0, TimeSpan.Zero));
        var store = new BotLiveStore(time);
        store.Apply("a", Live("a", "s1", time.GetUtcNow().UtcDateTime));

        var changed = store.Changed;
        Assert.False(changed.IsCompleted);
        store.Apply("a", null);
        Assert.True(changed.IsCompleted);
        Assert.Empty(store.GetRecent(60));
    }

    [Fact]
    public void Live_messages_round_trip_through_json()
    {
        var m = Live("run-1", "matrix-x", new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        var back = BotLiveMessage.FromJson(m.ToJson())!;
        Assert.Equal(m.RunKey, back.RunKey);
        Assert.Equal(3, back.State.GetProperty("games").GetInt32());
    }
}
