using static MxU.Slides.Core.MotionTemplates.LottieBuilder;

namespace MxU.Slides.Core.MotionTemplates;

/// <summary>
/// Phase 19's five starter templates. Each is 1920 × 1080 at 60 frames a second, marked In,
/// Hold and Out, so it animates in, holds as long as it's up, and animates out on Take Down.
/// The ways in and out are designed, as a motion designer would key them in After Effects:
/// <list type="bullet">
/// <item>things that arrive <b>snap</b> into place with a little overshoot (the "back" curve,
/// <see cref="Ease.Back"/>) or <b>wipe</b> out from an edge (a scale from 0 about one side);</item>
/// <item>pieces follow one another a few frames apart, the biggest shape first and the words
/// last, so the eye is led to the words;</item>
/// <item>on the way out the order is reversed and quicker, with a small pull back before going
/// (<see cref="Ease.BackIn"/>).</item>
/// </list>
/// The words are made-up samples to type over; the colours are fields too (<see cref="MotionFields"/>),
/// each part its own colour (two parts that look alike are one step apart, so they're two fields).
/// Every typed word is set in Montserrat, which has Yoruba's ẹ ọ ṣ and its tone marks; every
/// shape stays inside the 5 % title-safe margin (x 96–1824, y 54–1026), and no line that matters
/// is smaller than 34 px, so it reads from the back of the hall.
/// </summary>
public static partial class StarterMotionTemplates
{
    private const string Ink = "#0B1220";
    private const string Paper = "#F8FAFC";
    private const string Rose = "#E11D48";
    private const string Violet = "#6D28D9";
    private const string Sun = "#FBBF24";

    /// <summary>Two keys that hold a value until <paramref name="at"/> and then move to the next, for the out half of a value.</summary>
    private static Key[] InOut(double inFrom, double inTo, double outFrom, double outTo, Ease inCurve, Ease outCurve, double[] start, double[] rest, double[] end) =>
    [
        At(inFrom, inCurve, start), At(inTo, Ease.Linear, rest), At(outFrom, outCurve, rest), At(outTo, Ease.Linear, end),
    ];

    /// <summary>1920 × 1080 at 60 fps, 4.5 s: In 0–50, Hold 50–222, Out 222–270. A light plate rising from a coloured line.</summary>
    public static LottieDocument SpeakerStrap()
    {
        const double frames = 270, o = 222;
        var b = new LottieBuilder("Speaker Strap", 1920, 1080, 60, frames)
            .Font("Montserrat-ExtraBold", "Montserrat", "ExtraBold")
            .Font("Montserrat-Bold", "Montserrat", "Bold")
            .Marker("In", 0, 50).Marker("Hold", 50, o - 50).Marker("Out", o, frames - o);

        // The words slide in from the left, the role after the name; on the way out they slip left first.
        b.Layer(b.TextLayer("Name", Transform(Animated(InOut(16, 40, o, o + 16, Ease.Out, Ease.BackIn, [190, 826, 0], [232, 826, 0], [196, 826, 0])),
                opacity: Animated(InOut(16, 30, o + 4, o + 16, Ease.Out, Ease.In, [0], [100], [0]))),
            "Pastor Grace Okafor", "Montserrat-ExtraBold", 62, Ink, 820, 76));
        b.Layer(b.TextLayer("Role", Transform(Animated(InOut(24, 48, o, o + 14, Ease.Out, Ease.BackIn, [196, 908, 0], [234, 908, 0], [200, 908, 0])),
                opacity: Animated(InOut(24, 38, o, o + 12, Ease.Out, Ease.In, [0], [100], [0]))),
            "GUEST SPEAKER", "Montserrat-Bold", 34, "#9F1239", 820, 44, tracking: 140));

        // The square accent snaps in at the plate's left end, spinning a quarter turn.
        b.Layer(b.ShapeLayer("Accent", Transform(Static(200, 908, 0),
                scale: Animated(InOut(10, 30, o + 10, o + 26, Ease.Back, Ease.BackIn, [0, 0, 100], [100, 100, 100], [0, 0, 100])),
                rotation: Animated(InOut(10, 30, o + 10, o + 26, Ease.Back, Ease.In, [-90], [0], [90]))),
            Group("Accent", Rect(0, 0, 22, 22, 3), Fill(Rose))));

        // The plate grows up out of the line (its bottom edge is the layer's origin), and sinks back.
        b.Layer(b.ShapeLayer("Plate", Transform(Static(176, 970, 0),
                scale: Animated(InOut(6, 28, o + 8, o + 30, Ease.Back, Ease.In, [100, 0, 100], [100, 100, 100], [100, 0, 100]))),
            Group("Plate", Rect(440, -92, 880, 184, 6), Fill(Paper, 96))));

        // The coloured line draws out from the left first, and goes last.
        b.Layer(b.ShapeLayer("Line", Transform(Static(176, 974, 0),
                scale: Animated(InOut(0, 18, o + 24, o + 46, Ease.Out, Ease.In, [0, 100, 100], [100, 100, 100], [0, 100, 100]))),
            Group("Line", Rect(440, 0, 880, 8), Fill("#E11D49"))));
        return b.Document();
    }

    /// <summary>1920 × 1080 at 60 fps, 5 s: In 0–56, Hold 56–252, Out 252–300. A numbered disc and the point beside it.</summary>
    public static LottieDocument SermonPoint()
    {
        const double frames = 300, o = 252;
        var b = new LottieBuilder("Sermon Point", 1920, 1080, 60, frames)
            .Font("BebasNeue-Regular", "Bebas Neue", "Regular")
            .Font("Montserrat-Bold", "Montserrat", "Bold")
            .Font("Montserrat-SemiBold", "Montserrat", "SemiBold")
            .Marker("In", 0, 56).Marker("Hold", 56, o - 56).Marker("Out", o, frames - o);

        b.Layer(b.TextLayer("Point", Transform(Animated(InOut(22, 50, o, o + 16, Ease.Out, Ease.In, [336, 894, 0], [376, 894, 0], [416, 894, 0])),
                opacity: Animated(InOut(22, 38, o, o + 14, Ease.Out, Ease.In, [0], [100], [0]))),
            "Grace meets us before we ever reach for it", "Montserrat-SemiBold", 50, "#FFFFFF", 1320, 124, lineHeight: 60));
        b.Layer(b.TextLayer("Label", Transform(Animated(InOut(18, 42, o, o + 12, Ease.Out, Ease.In, [348, 846, 0], [378, 846, 0], [408, 846, 0])),
                opacity: Animated(InOut(18, 32, o, o + 10, Ease.Out, Ease.In, [0], [100], [0]))),
            "POINT ONE", "Montserrat-Bold", 34, Sun, 800, 44, tracking: 160));
        // The number turns in on its disc (both are pinned to the disc's middle). Bebas is only for the figure, which is always a number.
        // (Lottie sets a text box's first line from its top, so the box sits lower than the disc's middle to centre the figure in it.)
        b.Layer(b.TextLayer("Number", Transform(Static(206, 944, 0),
                scale: Animated(InOut(8, 32, o + 14, o + 30, Ease.Back, Ease.BackIn, [0, 0, 100], [100, 100, 100], [0, 0, 100])),
                anchor: Static(80, 70, 0)),
            "1", "BebasNeue-Regular", 130, Ink, 160, 130, justify: 2));
        b.Layer(b.ShapeLayer("Disc", Transform(Static(206, 920, 0),
                scale: Animated(InOut(4, 28, o + 16, o + 34, Ease.Back, Ease.BackIn, [0, 0, 100], [100, 100, 100], [0, 0, 100])),
                rotation: Animated(InOut(4, 28, o + 16, o + 34, Ease.Out, Ease.In, [-120], [0], [120]))),
            Group("Disc", Ellipse(0, 0, 200, 200), Fill(Sun)), Group("Notch", Rect(0, -90, 10, 14, 3), Fill("#0B1222", 60))));
        // The bar runs out to the right from behind the disc, and back into it.
        b.Layer(b.ShapeLayer("Bar", Transform(Static(206, 920, 0),
                scale: Animated(InOut(14, 40, o + 6, o + 28, Ease.Out, Ease.In, [0, 100, 100], [100, 100, 100], [0, 100, 100]))),
            Group("Bar", Rect(760, 0, 1520, 196, 98), Fill("#0B1221", 88))));
        return b.Document();
    }

    /// <summary>1920 × 1080 at 60 fps, 6 s: In 0–60, Hold 60–312, Out 312–360. A colour card sweeping in from the right.</summary>
    public static LottieDocument AnnouncementCard()
    {
        const double frames = 360, o = 312;
        var b = new LottieBuilder("Announcement Card", 1920, 1080, 60, frames)
            .Font("Montserrat-Black", "Montserrat", "Black")
            .Font("Montserrat-SemiBold", "Montserrat", "SemiBold")
            .Font("Montserrat-Bold", "Montserrat", "Bold")
            .Marker("In", 0, 60).Marker("Hold", 60, o - 60).Marker("Out", o, frames - o);

        double[] At2(double x, double y) => [x, y, 0];
        // Words: each follows the card in from the right, a few frames apart; they leave first.
        b.Layer(b.TextLayer("When", Transform(Animated(InOut(30, 58, o, o + 18, Ease.Out, Ease.BackIn, At2(1170, 742), At2(1090, 742), At2(1210, 742))),
                opacity: Animated(InOut(30, 44, o, o + 14, Ease.Out, Ease.In, [0], [100], [0]))),
            "SUNDAY 3 JANUARY · 4 PM", "Montserrat-Bold", 40, Sun, 660, 100, lineHeight: 48));
        b.Layer(b.TextLayer("Details", Transform(Animated(InOut(26, 54, o, o + 18, Ease.Out, Ease.BackIn, At2(1170, 544), At2(1090, 544), At2(1210, 544))),
                opacity: Animated(InOut(26, 40, o, o + 14, Ease.Out, Ease.In, [0], [100], [0]))),
            "Food, games and a short talk for the whole family. Everyone welcome.", "Montserrat-SemiBold", 38, "#FFFFFF", 620, 184, lineHeight: 46));
        b.Layer(b.TextLayer("Title", Transform(Animated(InOut(20, 48, o, o + 18, Ease.Back, Ease.BackIn, At2(1170, 338), At2(1090, 338), At2(1210, 338))),
                opacity: Animated(InOut(20, 32, o, o + 14, Ease.Out, Ease.In, [0], [100], [0]))),
            "New Year Family Party", "Montserrat-Black", 66, "#FFFFFF", 620, 184, lineHeight: 78));
        b.Layer(b.TextLayer("Kicker", Transform(Animated(InOut(16, 40, o, o + 16, Ease.Out, Ease.In, At2(1170, 280), At2(1090, 280), At2(1210, 280))),
                opacity: Animated(InOut(16, 30, o, o + 12, Ease.Out, Ease.In, [0], [100], [0]))),
            "COMING UP", "Montserrat-Bold", 34, "#FBBF25", 620, 44, tracking: 200));
        // The card snaps in with an overshoot; its coloured shadow card follows a beat later, offset, for depth.
        b.Layer(b.ShapeLayer("Card", Transform(Animated(InOut(6, 36, o + 10, o + 40, Ease.Back, Ease.BackIn, At2(2400, 540), At2(1390, 540), At2(2400, 540)))),
            Group("Card", Rect(0, 0, 760, 640, 28), Fill(Violet))));
        b.Layer(b.ShapeLayer("Shadow Card", Transform(Animated(InOut(12, 44, o + 6, o + 42, Ease.Back, Ease.BackIn, At2(2420, 540), At2(1414, 564), At2(2420, 540))),
                rotation: Animated(InOut(12, 44, o + 6, o + 42, Ease.Out, Ease.In, [8], [3], [8]))),
            Group("Shadow Card", Rect(0, 0, 760, 640, 28), Fill(Rose))));
        return b.Document();
    }

    /// <summary>1920 × 1080 at 60 fps, 5 s: In 0–56, Hold 56–252, Out 252–300. A band across the bottom for the offering.</summary>
    public static LottieDocument Offering()
    {
        const double frames = 300, o = 252;
        const string gold = "#D4AF37";
        var b = new LottieBuilder("Offering", 1920, 1080, 60, frames)
            .Font("Montserrat-Bold", "Montserrat", "Bold")
            .Font("Montserrat-SemiBold", "Montserrat", "SemiBold")
            .Marker("In", 0, 56).Marker("Hold", 56, o - 56).Marker("Out", o, frames - o);

        b.Layer(b.TextLayer("Giving", Transform(Animated(InOut(26, 52, o, o + 16, Ease.Out, Ease.In, [260, 934, 0], [260, 920, 0], [260, 908, 0])),
                opacity: Animated(InOut(26, 42, o, o + 14, Ease.Out, Ease.In, [0], [100], [0]))),
            "Give at the welcome desk, or by card at the back of the hall", "Montserrat-SemiBold", 42, "#E2E8F0", 1460, 56));
        b.Layer(b.TextLayer("Title", Transform(Animated(InOut(18, 46, o, o + 16, Ease.Out, Ease.In, [260, 856, 0], [260, 836, 0], [260, 826, 0])),
                opacity: Animated(InOut(18, 34, o, o + 14, Ease.Out, Ease.In, [0], [100], [0]))),
            "Tithes & Offering", "Montserrat-Bold", 62, "#FFFFFF", 1460, 78));
        // A gold diamond pops at the band's left.
        b.Layer(b.ShapeLayer("Diamond", Transform(Static(200, 900, 0),
                scale: Animated(InOut(14, 36, o + 10, o + 26, Ease.Back, Ease.BackIn, [0, 0, 100], [100, 100, 100], [0, 0, 100])),
                rotation: Static(45)),
            Group("Diamond", Rect(0, 0, 30, 30, 2), Fill(gold))));
        // The rule draws out from the middle, then the band rises behind it; out, the band sinks and the rule closes.
        b.Layer(b.ShapeLayer("Rule", Transform(Static(960, 802, 0),
                scale: Animated(InOut(0, 26, o + 14, o + 40, Ease.Out, Ease.In, [0, 100, 100], [100, 100, 100], [0, 100, 100]))),
            Group("Rule", Rect(0, 0, 1640, 4), Fill("#D4AF38"))));
        b.Layer(b.ShapeLayer("Band", Transform(Animated(InOut(8, 40, o + 6, o + 38, Ease.Out, Ease.In, [960, 944, 0], [960, 902, 0], [960, 944, 0])),
                opacity: Animated(InOut(8, 30, o + 10, o + 38, Ease.Out, Ease.In, [0], [100], [0]))),
            Group("Band", Rect(0, 0, 1640, 196, 4), Fill("#140C06", 88))));
        return b.Document();
    }

    /// <summary>
    /// 1920 × 1080 at 60 fps, 6 s: In 0–64, Hold 64–312, Out 312–360. A big WELCOME on a dark plate,
    /// so the white words read over a bright camera shot and a keyer sees a clean edge (no glow).
    /// </summary>
    public static LottieDocument Welcome()
    {
        const double frames = 360, o = 312;
        var b = new LottieBuilder("Welcome", 1920, 1080, 60, frames)
            .Font("Montserrat-Black", "Montserrat", "Black")
            .Font("Montserrat-SemiBold", "Montserrat", "SemiBold")
            .Font("Montserrat-Bold", "Montserrat", "Bold")
            .Marker("In", 0, 64).Marker("Hold", 64, o - 64).Marker("Out", o, frames - o);

        b.Layer(b.TextLayer("Subtitle", Transform(Animated(InOut(28, 58, o, o + 16, Ease.Out, Ease.In, [210, 690, 0], [210, 668, 0], [210, 654, 0])),
                opacity: Animated(InOut(28, 44, o, o + 14, Ease.Out, Ease.In, [0], [100], [0]))),
            "We're so glad you're here", "Montserrat-SemiBold", 48, "#F1F5F9", 1500, 64, justify: 2));
        // The big word settles from too big (pinned at its middle), and swells away on the way out.
        b.Layer(b.TextLayer("Title", Transform(Static(960, 520, 0),
                scale: Animated(InOut(6, 40, o, o + 24, Ease.Back, Ease.In, [135, 135, 100], [100, 100, 100], [112, 112, 100])),
                opacity: Animated(InOut(6, 22, o + 4, o + 24, Ease.Out, Ease.In, [0], [100], [0])),
                anchor: Static(750, 110, 0)),
            "WELCOME", "Montserrat-Black", 190, "#FFFFFF", 1500, 220, justify: 2, tracking: 60));
        b.Layer(b.TextLayer("Kicker", Transform(Animated(InOut(20, 46, o, o + 12, Ease.Out, Ease.In, [210, 324, 0], [210, 340, 0], [210, 350, 0])),
                opacity: Animated(InOut(20, 36, o, o + 10, Ease.Out, Ease.In, [0], [100], [0]))),
            "SUNDAY SERVICE", "Montserrat-Bold", 36, Sun, 1500, 48, justify: 2, tracking: 300));
        // A short rule above the kicker draws out from the middle: clear of the words, however long they are.
        b.Layer(b.ShapeLayer("Rule", Transform(Static(960, 316, 0),
                scale: Animated(InOut(24, 50, o, o + 20, Ease.Out, Ease.In, [0, 100, 100], [100, 100, 100], [0, 100, 100]))),
            Group("Rule", Rect(0, 0, 160, 4), Fill("#FBBF25"))));
        // The dark plate opens behind the words first, and closes last.
        b.Layer(b.ShapeLayer("Plate", Transform(Static(960, 510, 0),
                scale: Animated(InOut(0, 30, o + 10, o + 40, Ease.Out, Ease.In, [100, 0, 100], [100, 100, 100], [100, 0, 100])),
                opacity: Animated(InOut(0, 20, o + 20, o + 44, Ease.Out, Ease.In, [0], [100], [0]))),
            Group("Plate", Rect(0, 0, 1600, 500, 24), Fill("#0B1220", 82))));
        return b.Document();
    }
}
