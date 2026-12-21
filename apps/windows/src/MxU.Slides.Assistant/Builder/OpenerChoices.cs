using System.Globalization;
using MxU.Slides.Core.Openers;

namespace MxU.Slides.Assistant.Builder;

/// <summary>What an opener is for: the words and lengths a moment gives it.</summary>
/// <param name="Title">The service's or the moment's title ("Carol Service", "The Light Has Come").</param>
/// <param name="Subtitle">The line under it (the date, the preacher).</param>
/// <param name="Minutes">A countdown's length.</param>
public sealed record OpenerAsk(string Title, string Subtitle = "", int Minutes = 5, IReadOnlyList<AnnouncementCard>? Cards = null);

/// <summary>
/// Every opener the builder makes comes from this one function, so the kinds and looks it uses
/// can be switched in one place (a later phase adds kinds made for welcome, offering and sermon
/// title cards; until then those are bumpers). Each recipe goes to the app's own opener maker
/// (section 61), and the same moment, style and words always give the same recipe, so a build
/// finds a video made earlier from it and reuses it.
/// </summary>
public static class OpenerChoices
{
    /// <summary>The opener for <paramref name="moment"/> in <paramref name="style"/>, or null when that moment has none.</summary>
    public static OpenerRecipe? For(Moment moment, ServiceStyle style, OpenerAsk ask)
    {
        var celebration = MadeBackgrounds.For(Mood.Celebration, style);
        var warm = MadeBackgrounds.For(Mood.Warm, style);
        var deep = MadeBackgrounds.For(Mood.Deep, style);
        // Carols and feast days get the serif look; an ordinary Sunday the clean one.
        var look = style is ServiceStyle.Carol or ServiceStyle.Easter ? "serif" : "clean";
        return moment switch
        {
            Moment.Countdown => new OpenerRecipe
            {
                Kind = OpenerKind.Countdown, Look = "bold", Title = style == ServiceStyle.Carol ? "Carols begin in" : "Service starts in",
                Seconds = Math.Clamp(ask.Minutes, 1, OpenerRecipe.MaxCountdownSeconds / 60) * 60, EndTitle = "Welcome",
                Background = celebration.Style, Palette = celebration.Palette,
            }.Normalized(),
            Moment.Opener or Moment.Welcome => new OpenerRecipe
            {
                Kind = OpenerKind.Bumper, Look = look, Title = ask.Title, Subtitle = ask.Subtitle, Seconds = 8,
                Background = celebration.Style, Palette = celebration.Palette,
            }.Normalized(),
            Moment.Sermon => new OpenerRecipe
            {
                Kind = OpenerKind.Bumper, Look = "clean", Title = ask.Title, Subtitle = ask.Subtitle, Seconds = 8,
                Background = deep.Style, Palette = deep.Palette,
            }.Normalized(),
            Moment.Offering => new OpenerRecipe
            {
                Kind = OpenerKind.Bumper, Look = look, Title = ask.Title, Subtitle = ask.Subtitle, Seconds = 8,
                Background = warm.Style, Palette = warm.Palette,
            }.Normalized(),
            // The announcement loop: colourful cards over the season's warmest colours.
            Moment.Announcements or Moment.Notices or Moment.WalkIn when ask.Cards is { Count: > 0 } cards => new OpenerRecipe
            {
                Kind = OpenerKind.Announcements, Look = "broadcast", Cards = cards, CardSeconds = 8,
                Background = "liquid", Palette = style switch { ServiceStyle.Carol => "Christmas", ServiceStyle.Easter => "Easter", _ => "Royal" },
                Name = $"Announcements · {ask.Subtitle}".TrimEnd(' ', '·'),
            }.Normalized(),
            _ => null,
        };
    }

    /// <summary>"Sunday 27 December 2026" for an opener's second line.</summary>
    public static string DateLine(DateOnly date) => date.ToString("dddd d MMMM yyyy", CultureInfo.InvariantCulture);
}
