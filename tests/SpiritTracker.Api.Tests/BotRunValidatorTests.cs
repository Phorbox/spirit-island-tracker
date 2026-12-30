using System.Text.Json;
using SpiritTracker.Api.Bots;

namespace SpiritTracker.Api.Tests;

public class BotRunValidatorTests
{
    private static BotGameUpload Game(string result = "LoseTooMuchBlight", string? timeline = "[]") =>
        new(1, result, 4, 70, 85, 6, 1, 1, 2, 3, false, 4, 2, 1, 5,
            timeline is null ? null : JsonDocument.Parse(timeline).RootElement);

    private static BotRunUpload Run(params BotGameUpload[] games) =>
        new("random", "v1", ["RiverSurgesInSunlight"], ["A"], null, null, 0, games);

    [Fact]
    public void A_valid_run_has_no_errors() => Assert.Empty(BotRunValidator.Validate(Run(Game(), Game("WinFearVictory"))));

    [Theory]
    [InlineData("", "v1")]
    [InlineData("random bot", "v1")]
    [InlineData("random", "")]
    [InlineData("random", "v1/../x")]
    public void Bot_and_version_must_be_simple_names(string bot, string version) =>
        Assert.NotEmpty(BotRunValidator.Validate(Run(Game()) with { Bot = bot, BotVersion = version }));

    [Fact]
    public void Needs_games_and_caps_them()
    {
        Assert.Contains("games", BotRunValidator.Validate(Run()).Keys);
        var tooMany = Enumerable.Repeat(Game(), BotRunValidator.MaxGamesPerRun + 1).ToArray();
        Assert.Contains("games", BotRunValidator.Validate(Run(tooMany)).Keys);
    }

    [Fact]
    public void Level_needs_an_adversary() =>
        Assert.Contains("adversaryLevel", BotRunValidator.Validate(Run(Game()) with { AdversaryLevel = 3 }).Keys);

    [Fact]
    public void An_aspect_is_an_identifier_for_a_single_spirit()
    {
        Assert.Empty(BotRunValidator.Validate(Run(Game()) with { Aspect = "Haven" }));
        Assert.Contains("aspect", BotRunValidator.Validate(Run(Game()) with { Aspect = "<b>Haven" }).Keys);
        Assert.Contains("aspect", BotRunValidator.Validate(Run(Game()) with
        {
            Aspect = "Haven", Spirits = ["RiverSurgesInSunlight", "LightningsSwiftStrike"],
        }).Keys);
    }

    [Theory]
    [InlineData("Lose Too Much")]
    [InlineData("<script>")]
    public void Results_are_engine_identifiers(string result) =>
        Assert.Contains("games[0].result", BotRunValidator.Validate(Run(Game(result))).Keys);

    [Fact]
    public void Timeline_must_be_a_small_array()
    {
        Assert.Contains("games[0].timeline", BotRunValidator.Validate(Run(Game(timeline: "{}"))).Keys);
        var big = "[" + string.Join(",", Enumerable.Repeat("{\"turn\":1,\"fear\":12345678}", 1000)) + "]";
        Assert.Contains("games[0].timeline", BotRunValidator.Validate(Run(Game(timeline: big))).Keys);
        Assert.Empty(BotRunValidator.Validate(Run(Game(timeline: null))));
    }

    [Theory]
    [InlineData("WinFearVictory", true)]
    [InlineData("WinTerrorLevel", true)]
    [InlineData("LoseTooMuchBlight", false)]
    [InlineData("LoseSpiritDestroyed", false)]
    public void Wins_start_with_Win(string result, bool win) => Assert.Equal(win, BotRunValidator.IsWin(result));

    [Theory]
    [InlineData(0, 0, null)]
    [InlineData(1, 3, 0.3333)]
    [InlineData(5, 5, 1.0)]
    public void Win_rate(long wins, long games, double? rate) => Assert.Equal(rate, BotRepository.Rate(wins, games));
}
