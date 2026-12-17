using SpiritTracker.Api.Games;

namespace SpiritTracker.Api.Tests;

public class GameValidatorTests
{
    private static readonly DateOnly Today = new(2026, 12, 17);

    private static CreateGameRequest Valid() => new(
        PlayedOn: Today, PlayerCount: 2, SpiritIds: [1, 2], AdversaryId: 1, AdversaryLevel: 3,
        ScenarioId: null, Outcome: Outcomes.Victory, Score: 42, Notes: "Close one");

    [Fact]
    public void Valid_game_has_no_errors() =>
        Assert.Empty(GameValidator.Validate(Valid(), Today));

    [Fact]
    public void Game_without_adversary_is_valid() =>
        Assert.Empty(GameValidator.Validate(Valid() with { AdversaryId = null, AdversaryLevel = null }, Today));

    [Fact]
    public void Missing_date_is_rejected() =>
        Assert.Contains("playedOn", GameValidator.Validate(Valid() with { PlayedOn = null }, Today).Keys);

    [Fact]
    public void Future_date_is_rejected() =>
        Assert.Contains("playedOn", GameValidator.Validate(Valid() with { PlayedOn = Today.AddDays(5) }, Today).Keys);

    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    public void Player_count_out_of_range_is_rejected(int players) =>
        Assert.Contains("playerCount", GameValidator.Validate(Valid() with { PlayerCount = players }, Today).Keys);

    [Fact]
    public void No_spirits_is_rejected() =>
        Assert.Contains("spiritIds", GameValidator.Validate(Valid() with { SpiritIds = [] }, Today).Keys);

    [Fact]
    public void Duplicate_spirits_are_rejected() =>
        Assert.Contains("spiritIds", GameValidator.Validate(Valid() with { SpiritIds = [1, 1] }, Today).Keys);

    [Fact]
    public void Fewer_spirits_than_players_is_rejected() =>
        Assert.Contains("spiritIds", GameValidator.Validate(Valid() with { PlayerCount = 3 }, Today).Keys);

    [Fact]
    public void One_player_running_two_spirits_is_valid() =>
        Assert.Empty(GameValidator.Validate(Valid() with { PlayerCount = 1 }, Today));

    [Fact]
    public void Level_without_adversary_is_rejected() =>
        Assert.Contains("adversaryLevel",
            GameValidator.Validate(Valid() with { AdversaryId = null, AdversaryLevel = 2 }, Today).Keys);

    [Theory]
    [InlineData(null)]
    [InlineData(-1)]
    [InlineData(7)]
    public void Adversary_needs_a_level_from_0_to_6(int? level) =>
        Assert.Contains("adversaryLevel", GameValidator.Validate(Valid() with { AdversaryLevel = level }, Today).Keys);

    [Theory]
    [InlineData(null)]
    [InlineData("Draw")]
    public void Unknown_outcome_is_rejected(string? outcome) =>
        Assert.Contains("outcome", GameValidator.Validate(Valid() with { Outcome = outcome }, Today).Keys);

    [Fact]
    public void Overlong_notes_are_rejected() =>
        Assert.Contains("notes", GameValidator.Validate(Valid() with { Notes = new string('x', 1001) }, Today).Keys);
}
