using System.Text.Json;
using SpiritTracker.Api.Bots;

namespace SpiritTracker.Api.Tests;

public class BotLiveValidatorTests
{
    private static BotLiveReport Report(string? session = "rewind-20261230", string? label = "first move 2",
        string? status = "running", string state = """{"attempts":10}""") =>
        new(session, label, status, DateTime.UtcNow, JsonDocument.Parse(state).RootElement);

    [Fact]
    public void A_valid_report_has_no_errors() => Assert.Empty(BotLiveValidator.Validate("rewind-1-w2", Report()));

    [Theory]
    [InlineData("")]
    [InlineData("has space")]
    [InlineData("../x")]
    public void Run_key_is_a_simple_name(string key) => Assert.Contains("runKey", BotLiveValidator.Validate(key, Report()).Keys);

    [Theory]
    [InlineData("paused")]
    [InlineData(null)]
    public void Status_is_known(string? status) => Assert.Contains("status", BotLiveValidator.Validate("k", Report(status: status)).Keys);

    [Fact]
    public void Label_is_plain_text() => Assert.Contains("label", BotLiveValidator.Validate("k", Report(label: "<b>x</b>")).Keys);

    [Fact]
    public void State_must_be_a_small_object()
    {
        Assert.Contains("state", BotLiveValidator.Validate("k", Report(state: "[1,2]")).Keys);
        var big = "{\"x\":\"" + new string('a', BotLiveValidator.MaxStateBytes) + "\"}";
        Assert.Contains("state", BotLiveValidator.Validate("k", Report(state: big)).Keys);
    }
}
