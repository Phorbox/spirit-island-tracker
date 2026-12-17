using SpiritTracker.Contracts;

namespace SpiritTracker.Api.Tests;

public class GameEventTests
{
    private static readonly GameSnapshot Game = new(
        GameId: 7, PlayedOn: new DateOnly(2026, 12, 15), PlayerCount: 2,
        Spirits: [new NamedRef(1, "Lightning's Swift Strike"), new NamedRef(5, "Thunderspeaker")],
        Adversary: new NamedRef(2, "England"), AdversaryLevel: 3, Scenario: null,
        Outcome: "Victory", Score: 38);

    [Fact]
    public void Event_survives_a_json_round_trip()
    {
        var evt = GameEvent.Logged(Game, new DateTimeOffset(2026, 12, 17, 18, 0, 0, TimeSpan.Zero));

        var back = GameEvent.FromJson(evt.ToJson())!;

        Assert.Equal(evt.EventId, back.EventId);
        Assert.Equal(GameEventTypes.GameLogged, back.Type);
        Assert.Equal(evt.OccurredAt, back.OccurredAt);
        Assert.Equal(GameEvent.SchemaVersion, back.Version);
        Assert.Equal(Game with { Spirits = [] }, back.Game with { Spirits = [] });
        Assert.Equal(Game.Spirits, back.Game.Spirits);
    }

    [Fact]
    public void Json_uses_camel_case_so_non_dotnet_consumers_can_read_it()
    {
        var json = GameEvent.Deleted(Game, DateTimeOffset.UnixEpoch).ToJson();

        Assert.Contains("\"type\":\"GameDeleted\"", json);
        Assert.Contains("\"gameId\":7", json);
        Assert.Contains("\"playedOn\":\"2026-12-15\"", json);
    }

    [Fact]
    public void Each_event_gets_a_new_id()
    {
        var now = DateTimeOffset.UnixEpoch;
        Assert.NotEqual(GameEvent.Logged(Game, now).EventId, GameEvent.Logged(Game, now).EventId);
    }
}
