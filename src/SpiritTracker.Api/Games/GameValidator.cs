namespace SpiritTracker.Api.Games;

/// <summary>Validates a new game. Returns field name → messages (empty when valid).</summary>
public static class GameValidator
{
    public const int MaxPlayers = 6;
    public const int MaxSpirits = 6;
    public const int MaxAdversaryLevel = 6;
    public const int MaxNotesLength = 1000;

    public static Dictionary<string, string[]> Validate(CreateGameRequest request, DateOnly today)
    {
        var errors = new Dictionary<string, List<string>>();
        void Add(string field, string message)
        {
            if (!errors.TryGetValue(field, out var list)) errors[field] = list = [];
            list.Add(message);
        }

        if (request.PlayedOn is null)
            Add("playedOn", "Date played is required.");
        else if (request.PlayedOn > today.AddDays(1)) // allow for time-zone differences
            Add("playedOn", "Date played can't be in the future.");

        if (request.PlayerCount is < 1 or > MaxPlayers)
            Add("playerCount", $"Player count must be between 1 and {MaxPlayers}.");

        var spirits = request.SpiritIds ?? [];
        if (spirits.Count == 0)
            Add("spiritIds", "Pick at least one spirit.");
        else
        {
            if (spirits.Count > MaxSpirits)
                Add("spiritIds", $"A game can have at most {MaxSpirits} spirits.");
            if (spirits.Distinct().Count() != spirits.Count)
                Add("spiritIds", "Each spirit can only be picked once.");
            if (spirits.Count < request.PlayerCount)
                Add("spiritIds", "Every player needs at least one spirit.");
        }

        if (request.AdversaryId is null && request.AdversaryLevel is not null)
            Add("adversaryLevel", "Pick an adversary to set a level.");
        if (request.AdversaryId is not null &&
            (request.AdversaryLevel is null || request.AdversaryLevel < 0 || request.AdversaryLevel > MaxAdversaryLevel))
            Add("adversaryLevel", $"Adversary level must be between 0 and {MaxAdversaryLevel}.");

        if (request.Outcome is null || !Outcomes.All.Contains(request.Outcome))
            Add("outcome", "Outcome must be Victory or Defeat.");

        if (request.Score is < -100 or > 500)
            Add("score", "Score looks out of range.");

        if (request.Notes is { Length: > MaxNotesLength })
            Add("notes", $"Notes can be at most {MaxNotesLength} characters.");

        return errors.ToDictionary(e => e.Key, e => e.Value.ToArray());
    }
}
