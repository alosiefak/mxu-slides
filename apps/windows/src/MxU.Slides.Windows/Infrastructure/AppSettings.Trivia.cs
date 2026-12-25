namespace MxU.Slides.Windows.Infrastructure;

/// <summary>The Bible trivia countdown's choices (Phase 29). Per PC, never in a shared document.</summary>
public sealed record TriviaSettings
{
    /// <summary>When the service starts, as hours and minutes on this PC's clock.</summary>
    public TimeSpan ServiceAt { get; init; } = new(11, 0, 0);
    public int Minutes { get; init; } = 10;
    public string Look { get; init; } = "plum";

    /// <summary>A looping video behind the questions; null = the flat colour.</summary>
    public string? BackgroundId { get; init; }

    /// <summary>A film that plays at zero (the church's opener); null = the welcome stays up.</summary>
    public string? ThenPlayId { get; init; }
    public string Church { get; init; } = "";
    public string Welcome { get; init; } = "Welcome to church";
    public string Own { get; init; } = "";

    /// <summary>Which built-in question the next run begins with, so weeks don't repeat.</summary>
    public int NextQuestion { get; init; }

    /// <summary>When the service begins, while the trivia is ready or running; null when it is off.</summary>
    public DateTimeOffset? Deadline { get; init; }
}

public sealed partial class AppSettings
{
    public TriviaSettings? Trivia { get; set; }
}
