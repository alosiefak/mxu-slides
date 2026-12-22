using MxU.Slides.Core.Model;
using MxU.Slides.Core.Scene;

namespace MxU.Slides.Core.Countdown;

/// <summary>
/// What the app draws itself: the full-screen time that covers a film that is missing or stuck, and
/// the PRACTICE label. Both are ordinary overlays held only in memory (nothing goes in the library),
/// so every output draws them and Clear takes them off. In the crossover flyer's colours.
/// </summary>
public static class CountdownCard
{
    public const string CardId = "countdown-film-card";
    public const string PracticeId = "countdown-film-practice";
    private const string Ivory = "#EFE6DBFF", Plum = "#4A0A32FF", Magenta = "#B00E4EFF";

    /// <summary>The big text and the line under it at a moment.</summary>
    public static (string Big, string Small) Words(CountdownPlan plan, CountdownMoment moment)
    {
        if (moment.SecondsLeft > 0) return (CountdownText.Clock(moment.SecondsLeft), "");
        return plan.IsNewYear
            ? (plan.Lands.Year.ToString(System.Globalization.CultureInfo.InvariantCulture), "HAPPY NEW YEAR")
            : ("0:00", "");
    }

    public static Overlay Card(string big, string small, bool last)
    {
        var objects = new List<SlideObject>
        {
            new()
            {
                Id = "back", Name = "Background", ObjectKind = SlideObjectKind.Shape, ShapeKind = ShapeKind.Rectangle,
                X = 0, Y = 0, Width = 1920, Height = 1080, Fill = new ObjectFill { FillKind = FillKind.Solid, ColorHex = Ivory },
            },
            Text("time", big, 0, 240, 1920, 520, 480, "BebasNeue-Regular", last ? Magenta : Plum),
        };
        if (small.Length > 0) objects.Add(Text("line", small, 0, 770, 1920, 110, 70, "Montserrat-Bold", Plum));
        return new Overlay { Id = CardId, Name = "Countdown", Objects = objects, Layer = LayerKind.Overlays.Raw() };
    }

    public static Overlay Practice() => new()
    {
        Id = PracticeId, Name = "Practice", Layer = LayerKind.Alerts.Raw(),
        Objects =
        [
            new SlideObject
            {
                Id = "plate", Name = "Practice plate", ObjectKind = SlideObjectKind.Shape, ShapeKind = ShapeKind.Rectangle,
                X = 0, Y = 0, Width = 1920, Height = 74, Fill = new ObjectFill { FillKind = FillKind.Solid, ColorHex = Magenta },
            },
            Text("label", "PRACTICE · NOT THE REAL TIME", 0, 0, 1920, 74, 40, "Montserrat-Bold", "#FFFFFFFF"),
        ],
    };

    private static SlideObject Text(string id, string text, double x, double y, double width, double height, double size, string font, string color) => new()
    {
        Id = id, Name = id, ObjectKind = SlideObjectKind.Text, Text = text, X = x, Y = y, Width = width, Height = height,
        TextStyle = new TextStyle { FontName = font, FontSize = size, ColorHex = color, TabularFigures = true, HorizontalAlignment = TextHorizontalAlignment.Center, VerticalAlignment = TextVerticalAlignment.Middle },
    };
}
