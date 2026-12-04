using MxU.Slides.Core.Animation;
using MxU.Slides.Core.Model;

namespace MxU.Slides.Core.Library;

// The four worship looks Windows adds to the starter packs: Arena (big, bold, in capitals),
// Broadcast (built for the livestream's lower third), Modern Serif (refined, editorial) and
// Minimal Sans (quiet and modern). Each has the same set of designs as the Mac's four
// (Lyrics, its lower and side thirds, Verse + Reference, Name + Title, Point(s), Quote, Section
// Title, Call to Action…) plus a pre-service Countdown, and the same eleven overlays.
//
// Everything here is ordinary shared-format content: fonts named by their PostScript names (the
// bundled ones, which travel with an exported deck), the step kinds the Mac already plays. The one
// Windows-only part is the kinetic build on the lyrics: the theme itself carries a whole-text rise
// the Mac plays, and KineticBuilds() lists the line-by-line builds the seeder saves beside it as
// Windows extras (see KineticExtras), so on Windows the lines rise in one after another.
//
// Covenant and Anthem (Phase 16) are the church's two house looks, built the same way:
// Covenant is elegant and calm, for hymns and scripture; Anthem is bold and modern, for
// contemporary songs and announcements. Both set every word people type in Montserrat, the one
// bundled family with Yoruba's under-dotted letters (ẹ ọ ṣ): DM Serif Display, Bebas Neue and
// Poppins don't have them, so a Yoruba line in those fonts would show a different font's letter in
// the middle of a word. DM Serif Display appears only as Covenant's big gold quotation mark, and
// Bebas Neue only for the countdown's digits. Both looks also add three camera designs.
public static partial class StarterPacks
{
    /// <summary>True for the looks Windows adds (built here); the first four packs are the Mac's own.</summary>
    public static bool IsWorshipLook(this StarterPack pack) => pack >= StarterPack.Arena;

    /// <summary>The church's two house looks (Phase 16): every word in a font with Yoruba's letters, and camera designs.</summary>
    public static bool IsHouseLook(this StarterPack pack) => pack is StarterPack.Covenant or StarterPack.Anthem;

    /// <summary>
    /// How far a house look's lyrics may shrink to keep a line unbroken: to 72 % of their size (Covenant's
    /// 150 pt to 108 pt, whose capitals are still 6.5 cm tall on the 75-inch TV). "Thy kingdom come, O God,"
    /// is a little too wide at full size; a touch smaller on one line reads far better than broken in two.
    /// A line too long even at 72 % wraps at full size instead.
    /// </summary>
    public const double HouseWholeLineFloor = 0.72;

    /// <summary>
    /// Goes up whenever Covenant's or Anthem's designs change, so libraries that already hold them get the
    /// new ones (<see cref="LibrarySeeder.RefreshHouseLooks"/>; designs edited by hand are kept).
    /// 2 (2026-12-04): verses at 84 pt full screen, 60 pt on the lower third and 50 pt on the side third;
    /// lyrics keep short lines whole. 3 (2026-12-04): lyrics and verses take one press of Next per slide.
    /// 4 (2026-12-04): and nothing on those slides leaves by itself (the reference line stays).
    /// 5 (2026-12-04): the full-screen verse box starts lower (<see cref="HouseVerseTop"/>), clear of a LIVE tag.
    /// </summary>
    public const int HouseLookRevision = 5;

    /// <summary>
    /// Where the house looks' full-screen verse box starts. The gallery's LIVE tags sit in the top left
    /// corner down to y = 120, and a verse that filled its box (two languages side by side) had its first
    /// line right under the tag, touching it (seen on the church TV, 2026-12-04). Starting 40 px lower
    /// keeps them apart and still holds five lines of an 84 pt verse.
    /// </summary>
    public const double HouseVerseTop = 160;

    /// <summary>Where that box ends (just above the rule and the reference line).</summary>
    public const double HouseVerseBottom = 730;

    /// <summary>The whole-line floor for a theme: the house looks' own, 0 (the Mac's rule) for every other.</summary>
    public static double WholeLineFloorFor(string? themeId) =>
        themeId is not null && (themeId == StarterPack.Covenant.ThemeId() || themeId == StarterPack.Anthem.ThemeId()) ? HouseWholeLineFloor : 0;

    /// <summary>The camera designs' names (the house looks only), in the order they're listed.</summary>
    public static readonly string[] CameraDesigns = ["Camera (Picture in Picture)", "Camera + Words", "Camera (Full) + Lower Third"];

    /// <summary>The extra overlay item the house looks add beside the eleven every pack has: a framed camera box.</summary>
    public const string CameraOverlayItem = "camera";

    /// <summary>
    /// The kinetic builds a worship look's designs carry on Windows: each placeholder (as the theme
    /// makes it, with its shared steps) and the build to save for it. None for the Mac's packs.
    /// </summary>
    public static IReadOnlyList<(SlideObject Placeholder, KineticBuild Build)> KineticBuilds(this StarterPack pack)
    {
        if (!pack.IsWorshipLook()) return [];
        var builder = new WorshipBuilder(pack);
        builder.MakeTheme();
        return builder.Kinetic;
    }

    /// <summary>
    /// How a look's words arrive. Each is one step per object (or per line): two Ins on one object
    /// would play together, but the Mac's editor flags the second as "already shown", so they're avoided.
    /// </summary>
    private enum Motion
    {
        /// <summary>A clean rise with a fade.</summary>
        Rise,

        /// <summary>A long, weighty rise: the arena look.</summary>
        BigRise,

        /// <summary>A slow focus pull out of a blur: refined, for the serif look.</summary>
        Focus,

        /// <summary>A slow dissolve with the smallest drift upward: Covenant's calm, like breath.</summary>
        Dissolve,

        /// <summary>A confident lift: quicker than Arena's, with a longer fade so it never snaps (Anthem).</summary>
        Lift,
    }

    /// <summary>
    /// A worship look: its fonts (PostScript names of the bundled fonts), colours and motion.
    /// <paramref name="Soft"/> is the secondary ink (titles, small print); <paramref name="Plate"/> and
    /// <paramref name="Plate2"/> the panels' colours; <paramref name="Rise"/> how far words travel (canvas
    /// units); <paramref name="Stagger"/> how far apart lines start in the kinetic build.
    /// </summary>
    private sealed record WorshipLook(
        string Lyric, string Display, string Body, string Kicker, string Quote, string Title,
        string Ink, string Soft, string Accent, string InkOnAccent, string Plate, string Plate2, string Backdrop,
        bool Caps, bool Centered, double LyricSize, double LyricLine, double LyricTracking, double KickerTracking,
        double Radius, Motion Motion, double Rise, double Stagger, string Shadow);

    /// <summary>The countdown digits: Bebas Neue's figures are all the same width, so a ticking clock never shifts.</summary>
    private const string CountdownDigits = "BebasNeue-Regular";

    /// <summary>Anthem's colour bars run from this sky blue…</summary>
    private const string AnthemAccent = "#3DB8FFFF";

    /// <summary>…to this violet (a gradient reads as modern without a second loud colour).</summary>
    private const string AnthemAccent2 = "#7C6CFFFF";

    private static WorshipLook WorshipLookOf(StarterPack pack) => pack switch
    {
        StarterPack.Arena => new(
            Lyric: "Montserrat-Black", Display: "Montserrat-Black", Body: "Montserrat-SemiBold", Kicker: "Montserrat-Bold",
            Quote: "Montserrat-Bold", Title: "BebasNeue-Regular",
            Ink: "#FFFFFFFF", Soft: "#FFFFFFBF", Accent: "#FFB547FF", InkOnAccent: "#0A0A0AFF",
            Plate: "#050608EB", Plate2: "#0E1116EB", Backdrop: "#060709FF",
            Caps: true, Centered: true, LyricSize: 100, LyricLine: 1.02, LyricTracking: 1.5, KickerTracking: 12,
            Radius: 0, Motion: Motion.BigRise, Rise: 70, Stagger: 0.2, Shadow: "#000000B3"),
        StarterPack.Broadcast => new(
            Lyric: "Poppins-SemiBold", Display: "Poppins-Bold", Body: "Poppins-Medium", Kicker: "Poppins-SemiBold",
            Quote: "Poppins-Medium", Title: "Poppins-Bold",
            Ink: "#FFFFFFFF", Soft: "#FFFFFFC4", Accent: "#FF5A4EFF", InkOnAccent: "#FFFFFFFF",
            Plate: "#0B0E14F2", Plate2: "#161B26F2", Backdrop: "#0A0C10FF",
            Caps: false, Centered: true, LyricSize: 72, LyricLine: 1.18, LyricTracking: 0, KickerTracking: 5,
            Radius: 6, Motion: Motion.Rise, Rise: 30, Stagger: 0.16, Shadow: "#00000099"),
        StarterPack.ModernSerif => new(
            Lyric: "DMSerifDisplay-Regular", Display: "DMSerifDisplay-Regular", Body: "Montserrat-Regular", Kicker: "Montserrat-SemiBold",
            Quote: "DMSerifDisplay-Italic", Title: "DMSerifDisplay-Regular",
            Ink: "#F6F0E6FF", Soft: "#F6F0E6B8", Accent: "#D8B47AFF", InkOnAccent: "#15120EFF",
            Plate: "#110F0CE6", Plate2: "#1E1A15E6", Backdrop: "#0F0D0BFF",
            Caps: false, Centered: true, LyricSize: 86, LyricLine: 1.12, LyricTracking: 0, KickerTracking: 10,
            Radius: 0, Motion: Motion.Focus, Rise: 22, Stagger: 0.32, Shadow: "#00000080"),
        // Covenant: warm ivory words, a muted gold accent, generous spacing (Yoruba's tone marks
        // above and under-dots below need the room).
        // Sized for the church's room (2026-12-02): a 75-inch TV read from up to 30 m. There a 1080-line
        // picture is 0.93 m tall, so 1 canvas point is about 0.86 mm, and comfortable reading at 30 m
        // wants capitals of roughly 9-10 cm. Montserrat's capitals are 0.7 of the size, so lyrics are
        // 150 pt (capitals about 9 cm), in SemiBold: Regular's thin strokes are the first to blur at the back.
        StarterPack.Covenant => new(
            Lyric: "Montserrat-SemiBold", Display: "Montserrat-SemiBold", Body: "Montserrat-Regular", Kicker: "Montserrat-SemiBold",
            Quote: "Montserrat-Regular", Title: "Montserrat-Regular",
            Ink: "#FBF5EAFF", Soft: "#FBF5EABF", Accent: "#CDAE72FF", InkOnAccent: "#1A140CFF",
            Plate: "#110D09E6", Plate2: "#1E1811E6", Backdrop: "#0F0C09FF",
            Caps: false, Centered: true, LyricSize: 150, LyricLine: 1.14, LyricTracking: 0.6, KickerTracking: 10,
            Radius: 0, Motion: Motion.Dissolve, Rise: 14, Stagger: 0.42, Shadow: "#000000C7"),
        // Anthem: big white capitals in Montserrat Black, crisp sky-to-violet colour bars. Sized for
        // the same 75-inch TV read from 30 m (see Covenant): 136 pt capitals are about 8 cm, and
        // Black's heavy strokes and all-capitals read at least as well as Covenant's larger lower case.
        StarterPack.Anthem => new(
            Lyric: "Montserrat-Black", Display: "Montserrat-Black", Body: "Montserrat-SemiBold", Kicker: "Montserrat-ExtraBold",
            Quote: "Montserrat-Bold", Title: "Montserrat-Black",
            Ink: "#FFFFFFFF", Soft: "#FFFFFFC7", Accent: AnthemAccent, InkOnAccent: "#06121CFF",
            Plate: "#07090EF0", Plate2: "#121725F0", Backdrop: "#07080CFF",
            Caps: true, Centered: true, LyricSize: 136, LyricLine: 1.1, LyricTracking: 1, KickerTracking: 8,
            Radius: 0, Motion: Motion.Lift, Rise: 46, Stagger: 0.15, Shadow: "#000000C2"),
        _ => new(
            Lyric: "Poppins-Medium", Display: "Poppins-SemiBold", Body: "Poppins-Regular", Kicker: "Poppins-Medium",
            Quote: "Poppins-Italic", Title: "Poppins-SemiBold",
            Ink: "#FFFFFFFF", Soft: "#FFFFFFA8", Accent: "#A9BCFFFF", InkOnAccent: "#0B0D12FF",
            Plate: "#0C0D10D9", Plate2: "#16181DD9", Backdrop: "#0B0C0EFF",
            Caps: false, Centered: false, LyricSize: 66, LyricLine: 1.3, LyricTracking: 0, KickerTracking: 6,
            Radius: 14, Motion: Motion.Rise, Rise: 26, Stagger: 0.14, Shadow: "#00000073"),
    };

    private sealed class WorshipBuilder(StarterPack pack)
    {
        private readonly WorshipLook look = WorshipLookOf(pack);

        /// <summary>The kinetic builds the theme's designs asked for while being made (KineticBuilds).</summary>
        public List<(SlideObject Placeholder, KineticBuild Build)> Kinetic { get; } = [];

        private string ThemeId => pack.ThemeId();
        private bool Arena => pack == StarterPack.Arena;
        private bool Broadcast => pack == StarterPack.Broadcast;
        private bool Serif => pack == StarterPack.ModernSerif;
        private bool Minimal => pack == StarterPack.MinimalSans;
        private bool Covenant => pack == StarterPack.Covenant;
        private bool Anthem => pack == StarterPack.Anthem;

        /// <summary>The refined looks (Modern Serif, Covenant): hairline rules, square buttons, words over a soft floor.</summary>
        private bool Elegant => Serif || Covenant;

        /// <summary>The loud looks (Arena, Anthem): capitals, thick bars, heavy weights.</summary>
        private bool Loud => Arena || Anthem;

        /// <summary>A rule's thickness: a hairline for the refined looks, a solid bar for the loud ones.</summary>
        private double RuleWeight => Elegant ? 1.5 : Anthem ? 8 : Arena ? 6 : 4;

        /// <summary>Anthem's colour bar fill (sky to violet); the plain accent elsewhere.</summary>
        private ObjectFill AccentFill(double angle = 0) => Anthem ? Gradient(angle, (AnthemAccent, 0), (AnthemAccent2, 1)) : Fill(look.Accent);

        private TextHorizontalAlignment Align => look.Centered ? TextHorizontalAlignment.Center : TextHorizontalAlignment.Left;

        // MARK: Building blocks

        private static ObjectFill Fill(string hex) => new() { FillKind = FillKind.Solid, ColorHex = hex };

        private static ObjectFill Gradient(double angle, params (string Hex, double At)[] stops) => new()
        {
            FillKind = FillKind.LinearGradient,
            GradientAngleDegrees = angle,
            GradientStops = [.. stops.Select(s => new GradientStop { ColorHex = s.Hex, Position = s.At })],
        };

        /// <summary>A band that fades from clear to the look's plate: the soft floor lower-third words sit on.</summary>
        private ObjectFill Floor(double angle = 90) => Gradient(angle, (WithAlpha(look.Plate, 0), 0), (WithAlpha(look.Plate, 0.72), 0.45), (look.Plate, 1));

        private static string WithAlpha(string hex, double alpha) => hex[..7] + ((int)Math.Round(alpha * 255)).ToString("X2");

        private ObjectShadow TextShadow(double blur = 26, double y = 4) => new() { ColorHex = look.Shadow, BlurRadius = blur, OffsetX = 0, OffsetY = y };

        private SlideObject Block(string id, string name, double x, double y, double w, double h, ObjectFill? fill = null, string? color = null,
            double? radius = null, ObjectStroke? stroke = null, ObjectShadow? shadow = null, bool ellipse = false, List<AnimationStep>? steps = null)
        {
            var r = radius ?? look.Radius;
            return new SlideObject
            {
                Id = id, ObjectKind = SlideObjectKind.Shape, Name = name, Text = "", X = x, Y = y, Width = w, Height = h,
                ShapeKind = ellipse ? ShapeKind.Ellipse : r > 0 ? ShapeKind.RoundedRectangle : ShapeKind.Rectangle, CornerRadius = r,
                Fill = fill ?? Fill(color ?? look.Plate), Stroke = stroke, Shadow = shadow,
                AnimationSteps = steps is { Count: > 0 } ? steps : null,
            };
        }

        private SlideObject Label(string id, string name, string text, double x, double y, double w, double h, double size, string font,
            string? color = null, TextHorizontalAlignment align = TextHorizontalAlignment.Left, TextVerticalAlignment valign = TextVerticalAlignment.Middle,
            double tracking = 0, bool caps = false, double lineHeight = 1, bool shrink = false, bool page = false, ObjectShadow? shadow = null,
            TextLink? link = null, bool balanced = true, List<AnimationStep>? steps = null, bool whole = false) => new()
        {
            Id = id, ObjectKind = SlideObjectKind.Text, Name = name, Text = text, X = x, Y = y, Width = w, Height = h,
            TextLink = link,
            TextStyle = new TextStyle
            {
                // The house looks never set lines tighter than 1.04: Yoruba's tone marks and
                // under-dots need the room between lines (HouseLookTests checks it).
                FontName = font, FontSize = size, ColorHex = color ?? look.Ink, Tracking = tracking,
                LineHeightMultiple = pack.IsHouseLook() ? Math.Max(lineHeight, 1.04) : lineHeight,
                HorizontalAlignment = align, VerticalAlignment = valign, TextTransform = caps ? TextTransform.Uppercase : null,
                // Text that pages shrinks to three quarters of its size, then turns the page instead of turning tiny.
                // Text that can't page (the full-screen lyrics) shrinks as far as it must, as the Mac's starter themes
                // do: a long lyric on the projector must still fit on the screen.
                AutoShrink = shrink ? true : null, MinFontSize = shrink && page ? Math.Round(size * 0.75) : null, PageOnClick = page ? true : null, Shadow = shadow,
                // Even lines: no word left alone on the last line of a lyric (the Mac's balanced wrap).
                BalancedWrap = balanced && link is null ? true : null,
                // Whole lines: shrink a little rather than break a short line in two (see HouseWholeLineFloor).
                KeepLinesWhole = whole ? true : null,
                TabularFigures = link is { Source: TextSourceKind.Timer } ? true : null,
                InsetLeft = 0, InsetRight = 0,
            },
            AnimationSteps = steps is { Count: > 0 } ? steps : null,
        };

        private static AnimationStep Step(string id, AnimationKind kind, StepAnimation animation, AnimationTrigger trigger, double? delay = null,
            double duration = 0.5, AnimationRamp? ramp = null, bool? fade = null, AnimationEdge? edge = null, double? dx = null, double? dy = null,
            double? fromScale = null, double? amount = null, double? softEdge = null, bool? cursor = null, double? drawStart = null) => new()
        {
            Id = id, Kind = kind, Animation = animation, Trigger = trigger, DelaySeconds = delay, DurationSeconds = duration, Ramp = ramp,
            WithFade = fade, Edge = edge, OffsetX = dx ?? (dy is null ? null : 0), OffsetY = dy ?? (dx is null ? null : 0),
            FromScale = fromScale, Amount = amount, SoftEdge = softEdge, Cursor = cursor, DrawStart = drawStart,
        };

        // MARK: Motion

        /// <summary>
        /// Words arriving, the look's way: a rise, a long weighty rise, or a slow focus pull. Text
        /// always floats in place (an offset, never "from the screen's edge"). A list, so a design
        /// can splice it in with the steps around it.
        /// </summary>
        private List<AnimationStep> TextIn(string id, AnimationTrigger trigger = AnimationTrigger.AfterPrevious, double? delay = null, double? rise = null)
        {
            var distance = rise ?? look.Rise;
            double? lag = trigger == AnimationTrigger.AfterPrevious ? Math.Max(delay ?? 0, -0.6) : delay;
            return look.Motion switch
            {
                Motion.Focus => [Step(id, AnimationKind.In, StepAnimation.Blur, trigger, lag, 1.1, AnimationRamp.Out, true, amount: Math.Max(distance, 16))],
                Motion.BigRise => [Step(id, AnimationKind.In, StepAnimation.Move, trigger, lag, 0.85, AnimationRamp.Out, true, dy: distance)],
                // Covenant: well over a second, so the words seem to appear rather than move.
                Motion.Dissolve => [Step(id, AnimationKind.In, StepAnimation.Move, trigger, lag, 1.3, AnimationRamp.Out, true, dy: distance)],
                Motion.Lift => [Step(id, AnimationKind.In, StepAnimation.Move, trigger, lag, 0.7, AnimationRamp.Out, true, dy: distance)],
                _ => [Step(id, AnimationKind.In, StepAnimation.Move, trigger, lag, 0.6, AnimationRamp.Out, true, dy: distance)],
            };
        }

        /// <summary>Words leaving: a short lift and fade (a blur for the serif look).</summary>
        /// <summary>
        /// The words leaving a lyric or verse design. In the house looks there is none: every Out step is a
        /// press of its own (AnimationSequence.AdvanceCount), so with one each lyric slide took two presses of
        /// Next, the first leaving a blank screen (seen live on 2026-12-04). The slide transition changes the
        /// words instead, one press per slide, as volunteers used to OpenLP expect. The other looks keep theirs.
        /// </summary>
        private List<AnimationStep> WordsOut(string id) => pack.IsHouseLook() ? [] : TextOut(id);

        private List<AnimationStep> TextOut(string id, AnimationTrigger trigger = AnimationTrigger.OnClick, double? delay = null) => look.Motion switch
        {
            Motion.Focus => [Step(id, AnimationKind.Out, StepAnimation.Blur, trigger, delay, 0.6, AnimationRamp.In, true, amount: 16)],
            Motion.BigRise => [Step(id, AnimationKind.Out, StepAnimation.Move, trigger, delay, 0.45, AnimationRamp.In, true, dy: -28)],
            Motion.Dissolve => [Step(id, AnimationKind.Out, StepAnimation.Fade, trigger, delay, 0.8, AnimationRamp.In)],
            Motion.Lift => [Step(id, AnimationKind.Out, StepAnimation.Move, trigger, delay, 0.4, AnimationRamp.In, true, dy: -24)],
            _ => [Step(id, AnimationKind.Out, StepAnimation.Move, trigger, delay, 0.4, AnimationRamp.In, true, dy: -look.Rise / 2)],
        };

        /// <summary>A panel arriving: a soft-edged wipe (broadcast and arena), a fade (serif), a gentle settle (minimal).</summary>
        private List<AnimationStep> PlateIn(string id, AnimationTrigger trigger = AnimationTrigger.WithPrevious, double? delay = null,
            AnimationEdge edge = AnimationEdge.Left) => pack switch
        {
            StarterPack.Arena => [Step(id, AnimationKind.In, StepAnimation.Wipe, trigger, delay, 0.7, AnimationRamp.Out, edge: edge, softEdge: 120)],
            StarterPack.Broadcast => [Step(id, AnimationKind.In, StepAnimation.Wipe, trigger, delay, 0.5, AnimationRamp.Out, edge: edge, softEdge: 40)],
            StarterPack.ModernSerif => [Step(id, AnimationKind.In, StepAnimation.Fade, trigger, delay, 0.9, AnimationRamp.Out)],
            StarterPack.Covenant => [Step(id, AnimationKind.In, StepAnimation.Fade, trigger, delay, 1.1, AnimationRamp.Out)],
            // Anthem's bars wipe on crisply (no soft edge): a clean line, like a broadcast graphic.
            StarterPack.Anthem => [Step(id, AnimationKind.In, StepAnimation.Wipe, trigger, delay, 0.5, AnimationRamp.Out, edge: edge, softEdge: 0)],
            _ => [Step(id, AnimationKind.In, StepAnimation.Scale, trigger, delay, 0.55, AnimationRamp.Out, true, fromScale: 0.97)],
        };

        private List<AnimationStep> PlateOut(string id, AnimationTrigger trigger = AnimationTrigger.AfterPrevious, double? delay = -0.1,
            AnimationEdge edge = AnimationEdge.Left) => pack switch
        {
            StarterPack.Arena => [Step(id, AnimationKind.Out, StepAnimation.Wipe, trigger, delay, 0.5, AnimationRamp.In, edge: edge, softEdge: 120)],
            StarterPack.Broadcast => [Step(id, AnimationKind.Out, StepAnimation.Wipe, trigger, delay, 0.4, AnimationRamp.In, edge: edge, softEdge: 40)],
            StarterPack.ModernSerif => [Step(id, AnimationKind.Out, StepAnimation.Fade, trigger, delay, 0.6, AnimationRamp.In)],
            StarterPack.Covenant => [Step(id, AnimationKind.Out, StepAnimation.Fade, trigger, delay, 0.8, AnimationRamp.In)],
            StarterPack.Anthem => [Step(id, AnimationKind.Out, StepAnimation.Wipe, trigger, delay, 0.4, AnimationRamp.In, edge: edge, softEdge: 0)],
            _ => [Step(id, AnimationKind.Out, StepAnimation.Scale, trigger, delay, 0.4, AnimationRamp.In, true, fromScale: 0.97)],
        };

        private static List<AnimationStep> RuleIn(string id, AnimationTrigger trigger = AnimationTrigger.AfterPrevious, double? delay = -0.3,
            AnimationEdge edge = AnimationEdge.Left, double duration = 0.6) =>
            [Step(id, AnimationKind.In, StepAnimation.Wipe, trigger, delay, duration, AnimationRamp.Out, edge: edge, softEdge: 0)];

        private static List<AnimationStep> RuleOut(string id, AnimationTrigger trigger = AnimationTrigger.WithPrevious, double? delay = null,
            AnimationEdge edge = AnimationEdge.Left) =>
            [Step(id, AnimationKind.Out, StepAnimation.Wipe, trigger, delay, 0.35, AnimationRamp.In, edge: edge, softEdge: 0)];

        private static List<AnimationStep> FadeIn(string id, AnimationTrigger trigger = AnimationTrigger.WithPrevious, double? delay = null, double duration = 0.6) =>
            [Step(id, AnimationKind.In, StepAnimation.Fade, trigger, delay, duration, AnimationRamp.Out)];

        private static List<AnimationStep> FadeOut(string id, AnimationTrigger trigger = AnimationTrigger.WithPrevious, double? delay = null, double duration = 0.45) =>
            [Step(id, AnimationKind.Out, StepAnimation.Fade, trigger, delay, duration, AnimationRamp.In)];

        private static List<AnimationStep> PopIn(string id, AnimationTrigger trigger = AnimationTrigger.AfterPrevious, double? delay = -0.2, double from = 0.6) =>
            [Step(id, AnimationKind.In, StepAnimation.Scale, trigger, delay, 0.5, AnimationRamp.Out, true, fromScale: from)];

        private static List<AnimationStep> PopOut(string id, AnimationTrigger trigger = AnimationTrigger.WithPrevious, double? delay = null) =>
            [Step(id, AnimationKind.Out, StepAnimation.Scale, trigger, delay, 0.35, AnimationRamp.In, true, fromScale: 0.8)];

        private static List<string> Ids(params List<AnimationStep>[] groups) => [.. groups.SelectMany(g => g.Select(s => s.Id))];

        /// <summary>Asks for the line-by-line build on a lyric placeholder (saved as a Windows extra by the seeder).</summary>
        private void Kinetically(SlideObject placeholder, string id)
        {
            var templates = TextIn($"{id}.kinetic", AnimationTrigger.OnClick);
            Kinetic.Add((placeholder, new KineticBuild(KineticSplit.Lines, look.Stagger, templates)));
        }

        // MARK: Theme

        public Theme MakeTheme()
        {
            Slide FromOverlay(Overlay overlay, string item, string name, string folder)
            {
                // Used as a slide, a house look's lyric or verse third drops its words' clicked exit (see WordsOut):
                // one press of Next per slide. As an overlay it keeps it, to leave when it is taken down.
                if (pack.IsHouseLook() && (item.StartsWith("lyrics", StringComparison.Ordinal) || item.StartsWith("verse", StringComparison.Ordinal)))
                {
                    var exits = overlay.Objects.SelectMany(o => o.AnimationSteps ?? [])
                        .Where(st => st.Kind == AnimationKind.Out && st.Trigger == AnimationTrigger.OnClick && (st.Id.EndsWith(".text.out", StringComparison.Ordinal) || st.Id.EndsWith(".verse.out", StringComparison.Ordinal)))
                        .Select(st => st.Id).ToHashSet(StringComparer.Ordinal);
                    foreach (var o in overlay.Objects.Where(o => o.AnimationSteps is not null))
                    {
                        o.AnimationSteps = [.. o.AnimationSteps!.Where(st => !exits.Contains(st.Id))];
                        if (o.AnimationSteps.Count == 0) o.AnimationSteps = null;
                    }
                    overlay.AnimationOrder = overlay.AnimationOrder?.Where(id => !exits.Contains(id)).ToList();
                }
                return new()
                {
                    Id = $"{ThemeId}.{item}", Name = name, Objects = overlay.Objects, AnimationOrder = overlay.AnimationOrder, Folder = folder,
                };
            }
            var slides = new List<Slide>
            {
                LyricsSlide(), PointsSlide(), SectionTitleSlide(), VerseSlide(), PointSlide(), QuoteSlide(),
                CallToActionSlide(), CountdownSlide(),
            };
            slides.AddRange(PhotoDesigns("Full Slide"));
            if (pack.IsHouseLook()) slides.AddRange(MakeCameraDesigns());
            slides.AddRange(
            [
                FromOverlay(PointLowerThird($"{ThemeId}.lowerDefault", simple: true), "lowerDefault", "Lower Third", "Lower Thirds"),
                FromOverlay(LyricsLowerThird($"{ThemeId}.lyricsLower"), "lyricsLower", "Lyrics (Lower Third)", "Lower Thirds"),
                FromOverlay(NamePlate($"{ThemeId}.name", timed: false), "name", "Name + Title", "Lower Thirds"),
                FromOverlay(VerseLowerThird($"{ThemeId}.verseLower"), "verseLower", "Verse + Reference (Lower Third)", "Lower Thirds"),
                FromOverlay(PointLowerThird($"{ThemeId}.pointLower"), "pointLower", "Point (Lower Third)", "Lower Thirds"),
                FromOverlay(CallToActionLower($"{ThemeId}.ctaLower"), "ctaLower", "Call to Action (Lower Third)", "Lower Thirds"),
            ]);
            slides.AddRange(PhotoDesigns("Lower Thirds"));
            slides.AddRange(
            [
                FromOverlay(PointSideThird($"{ThemeId}.sideDefault", simple: true), "sideDefault", "Side Third", "Side Thirds"),
                FromOverlay(LyricsSideThird($"{ThemeId}.lyricsSide"), "lyricsSide", "Lyrics (Side Third)", "Side Thirds"),
                FromOverlay(PointSideThird($"{ThemeId}.pointSide"), "pointSide", "Point (Side Third)", "Side Thirds"),
                FromOverlay(VerseSideThird($"{ThemeId}.verseSide"), "verseSide", "Verse + Reference (Side Third)", "Side Thirds"),
                FromOverlay(CallToActionSide($"{ThemeId}.ctaSide"), "ctaSide", "Call to Action (Side Third)", "Side Thirds"),
            ]);
            slides.AddRange(PhotoDesigns("Side Thirds"));
            if (pack.IsHouseLook()) foreach (var slide in slides) StayingUntilTheNextSlide(slide);
            return new Theme
            {
                Id = ThemeId, Name = pack.Title(), FontFamily = look.Body, FontSize = 72,
                TextColorHex = look.Ink, BackgroundColorHex = look.Backdrop, Slides = slides,
            };
        }

        /// <summary>
        /// A house look's lyric and verse slide designs have no exits at all. Every clicked exit is a press of
        /// Next of its own, and once the words' exit is gone, the rule's, plate's and reference's exits that
        /// were chained to it would play straight after their entrances and leave the words alone (seen on the
        /// TV, 2026-12-04: the reference line vanished). The slide transition takes everything away instead.
        /// </summary>
        private static void StayingUntilTheNextSlide(Slide slide)
        {
            if (!slide.Name.StartsWith("Lyrics", StringComparison.Ordinal) && !slide.Name.StartsWith("Verse", StringComparison.Ordinal)) return;
            var exits = new HashSet<string>(StringComparer.Ordinal);
            foreach (var o in slide.Objects.Where(o => o.AnimationSteps is not null))
            {
                foreach (var st in o.AnimationSteps!.Where(st => st.Kind == AnimationKind.Out)) exits.Add(st.Id);
                o.AnimationSteps = [.. o.AnimationSteps!.Where(st => st.Kind != AnimationKind.Out)];
                if (o.AnimationSteps.Count == 0) o.AnimationSteps = null;
            }
            slide.AnimationOrder = slide.AnimationOrder?.Where(id => !exits.Contains(id)).ToList();
        }

        public List<Overlay> MakeOverlays()
        {
            Overlay Group(Overlay overlay, string folder)
            {
                overlay.Folder = $"{pack.Title()}/{folder}";
                return overlay;
            }
            List<Overlay> extras = pack.IsHouseLook() ? [Group(CameraBox(), "Full Screen")] : [];
            return
            [
                Group(NamePlate(pack.OverlayId("name"), timed: false), "Lower Thirds"),
                Group(NamePlate(pack.OverlayId("nameTimed"), timed: true), "Lower Thirds"),
                Group(VerseLowerThird(pack.OverlayId("scriptureVerse")), "Lower Thirds"),
                Group(PointLowerThird(pack.OverlayId("point")), "Lower Thirds"),
                Group(CallToActionLower(pack.OverlayId("ctaLower")), "Lower Thirds"),
                Group(Ticker(), "Lower Thirds"),
                Group(VerseSideThird(pack.OverlayId("verseSide")), "Side Thirds"),
                Group(PointSideThird(pack.OverlayId("pointSide")), "Side Thirds"),
                Group(CallToActionSide(pack.OverlayId("cta")), "Side Thirds"),
                Group(SearchCard(), "Full Screen"),
                Group(CinematicBars(), "Full Screen"),
                .. extras,
            ];
        }

        private Slide FullSlide(string item, string name, List<SlideObject> objects, List<string> order) => new()
        {
            Id = $"{ThemeId}.{item}", Name = name, Objects = objects, BackgroundFill = Fill(look.Backdrop), AnimationOrder = order, Folder = "Full Slide",
        };

        // MARK: Photo designs

        /// <summary>
        /// The Mac's picture designs (same ids, names, places and spots as StarterPacks.cs), in this
        /// look's colours and motion, so Make Slides finds a photo design in every starter theme.
        /// </summary>
        private List<Slide> PhotoDesigns(string folder)
        {
            const string caption = "Baptism Sunday";
            SlideObject Spot(string id, double x, double y, double w, double h, List<AnimationStep> steps, double? radius = null)
            {
                var spot = Block(id, "Photo", x, y, w, h, color: look.Plate2, radius: radius, steps: steps);
                spot.PhotoSpot = true;
                return spot;
            }
            Slide Design(string item, string name, List<SlideObject> objects, List<string> order, bool full) => new()
            {
                Id = $"{ThemeId}.{item}", Name = name, Objects = objects, AnimationOrder = order, Folder = folder,
                BackgroundFill = full ? Fill(look.Backdrop) : null,
            };
            switch (folder)
            {
                case "Full Slide":
                {
                    Slide Photos(string item, string name, (double X, double Y, double W, double H)[] frames)
                    {
                        var b = $"{ThemeId}.{item}";
                        var ins = frames.Select((_, i) => PlateIn($"{b}.spot{i}.in", delay: i == 0 ? null : 0.12 * i)).ToList();
                        var objects = frames.Select((f, i) => Spot($"{b}.spot{i}", f.X, f.Y, f.W, f.H, ins[i])).ToList();
                        return Design(item, name, objects, Ids([.. ins]), full: true);
                    }
                    var t = $"{ThemeId}.photoText";
                    var spotIn = PlateIn($"{t}.spot.in");
                    var textIn = TextIn($"{t}.text.in", AnimationTrigger.AfterPrevious, -0.05);
                    var photoText = Design("photoText", "Photo + Text",
                    [
                        Spot($"{t}.spot", 100, 100, 1000, 880, spotIn),
                        Label($"{t}.text", "Text", caption, 1180, 140, 640, 800, 72, look.Display, caps: look.Caps, lineHeight: 1.08, steps: textIn),
                    ], Ids(spotIn, textIn), full: true);
                    return
                    [
                        Photos("photo", "Photo", [(120, 90, 1680, 900)]),
                        photoText,
                        Photos("photo2", "2 Photos", [(100, 170, 840, 740), (980, 170, 840, 740)]),
                        Photos("photo3", "3 Photos", [(100, 240, 550, 600), (685, 240, 550, 600), (1270, 240, 550, 600)]),
                    ];
                }
                case "Lower Thirds":
                {
                    var b = $"{ThemeId}.photoTextLower";
                    var bandIn = PlateIn($"{b}.band.in", edge: AnimationEdge.Bottom);
                    var spotIn = PopIn($"{b}.spot.in", delay: -0.05);
                    var textIn = TextIn($"{b}.text.in", AnimationTrigger.AfterPrevious, -0.2);
                    var photoText = Design("photoTextLower", "Photo + Text (Lower Third)",
                    [
                        Block($"{b}.band", "Band", 0, 760, 1920, 240, fill: Floor(), radius: 0, steps: bandIn),
                        Spot($"{b}.spot", 160, 785, 190, 190, spotIn),
                        Label($"{b}.text", "Text", "Scan to give, or visit our website", 390, 800, 1370, 160, 48, look.Display,
                            caps: look.Caps, lineHeight: 1.08, shrink: true, page: true, steps: textIn),
                    ], Ids(bandIn, spotIn, textIn), full: false);
                    var f = $"{ThemeId}.photoLower";
                    var frameIn = PlateIn($"{f}.frame.in", edge: AnimationEdge.Right);
                    var tileIn = PopIn($"{f}.spot.in", delay: -0.05);
                    var photo = Design("photoLower", "Photo (Lower Third)",
                    [
                        Block($"{f}.frame", "Frame", 1540, 640, 300, 300, color: look.Plate, steps: frameIn),
                        Spot($"{f}.spot", 1556, 656, 268, 268, tileIn),
                    ], Ids(frameIn, tileIn), full: false);
                    return [photoText, photo];
                }
                default:
                {
                    var s = $"{ThemeId}.photoSide";
                    var (sideIn, _) = PanelSteps(s);
                    sideIn[0].Id = $"{s}.spot.in";
                    var photo = Design("photoSide", "Photo (Side Third)", [Spot($"{s}.spot", 1280, 0, 640, 1080, sideIn, radius: 0)], Ids(sideIn), full: false);
                    var b = $"{ThemeId}.photoTextSide";
                    var (panelIn, _) = PanelSteps(b);
                    var barIn = RuleIn($"{b}.bar.in", delay: -0.3, edge: AnimationEdge.Top, duration: 0.9);
                    var spotPop = PopIn($"{b}.spot.in", delay: -0.3, from: 0.8);
                    var textIn = TextIn($"{b}.text.in", AnimationTrigger.AfterPrevious, -0.05);
                    var photoText = Design("photoTextSide", "Photo + Text (Side Third)",
                    [
                        Panel(b, panelIn),
                        Block($"{b}.bar", "Bar", 1280, 0, Arena ? 12 : Anthem ? 10 : Covenant ? 2 : 4, 1080, fill: AccentFill(90), radius: 0, steps: barIn),
                        Spot($"{b}.spot", 1340, 120, 520, 440, spotPop),
                        Label($"{b}.text", "Text", caption, 1340, 600, 520, 380, 44, look.Display, valign: TextVerticalAlignment.Top,
                            caps: look.Caps, lineHeight: 1.1, shrink: true, page: true, steps: textIn),
                    ], Ids(panelIn, barIn, spotPop, textIn), full: false);
                    return [photo, photoText];
                }
            }
        }

        // MARK: Full-slide designs

        private const string SampleLyrics = "Amazing grace, how sweet the sound\nThat saved a wretch like me\nI once was lost, but now am found\nWas blind, but now I see";

        private Slide LyricsSlide()
        {
            var b = $"{ThemeId}.lyrics";
            var textIn = TextIn($"{b}.text.in", AnimationTrigger.WithPrevious, 0);
            var textOut = WordsOut($"{b}.text.out");
            var (x, y, w, h) = pack switch
            {
                StarterPack.Arena => (140.0, 140.0, 1640.0, 800.0),
                StarterPack.MinimalSans => (192.0, 190.0, 1400.0, 700.0),
                // The house looks use nearly the full width: at a size read from 30 m, every word per line counts.
                StarterPack.Covenant => (110.0, 140.0, 1700.0, 800.0),
                StarterPack.Anthem => (90.0, 140.0, 1740.0, 800.0),
                _ => (180.0, 160.0, 1560.0, 760.0),
            };
            // Full-screen lyrics never turn pages (a hidden second page would surprise a volunteer's Next):
            // a long lyric shrinks to fit. With two lines per slide most lyrics stay at full size.
            var text = Label($"{b}.text", "Lyrics", SampleLyrics, x, y, w, h, look.LyricSize, look.Lyric, align: Align,
                tracking: look.LyricTracking, caps: look.Caps, lineHeight: look.LyricLine, shrink: true, shadow: TextShadow(), steps: [.. textIn, .. textOut], whole: pack.IsHouseLook());
            Kinetically(text, b);
            var objects = new List<SlideObject> { text };
            var order = Ids(textIn, textOut);
            if (Covenant)
            {
                // A gentle shade behind the words, darkest in the middle and clear at the top and
                // bottom, so a lyric reads over a busy picture. It stops short of the canvas's top
                // and bottom edges on purpose: a key feed takes a full-canvas shape for a background.
                var shadeIn = FadeIn($"{b}.shade.in", AnimationTrigger.WithPrevious, 0, 1.2);
                var shadeOut = FadeOut($"{b}.shade.out", AnimationTrigger.WithPrevious, null, 0.8);
                objects.Insert(0, Block($"{b}.shade", "Shade", 0, 110, 1920, 860,
                    fill: Gradient(90, (WithAlpha(look.Plate, 0), 0), (WithAlpha(look.Plate, 0.5), 0.3), (WithAlpha(look.Plate, 0.5), 0.7), (WithAlpha(look.Plate, 0), 1)),
                    radius: 0, steps: [.. shadeIn, .. shadeOut]));
                order = Ids(shadeIn, textIn, textOut, shadeOut);
            }
            if (Broadcast)
            {
                // The broadcast look's small brand mark under the words.
                var ruleIn = RuleIn($"{b}.rule.in", delay: -0.4, edge: AnimationEdge.Left, duration: 0.5);
                var ruleOut = RuleOut($"{b}.rule.out");
                objects.Add(Block($"{b}.rule", "Rule", 912, 940, 96, 6, color: look.Accent, radius: 3, steps: [.. ruleIn, .. ruleOut]));
                order = Ids(textIn, ruleIn, textOut, ruleOut);
            }
            return FullSlide("lyrics", "Lyrics", objects, order);
        }

        private Slide PointsSlide()
        {
            var b = $"{ThemeId}.points";
            var kickIn = TextIn($"{b}.kicker.in", AnimationTrigger.WithPrevious, 0, rise: 16);
            var kickOut = FadeOut($"{b}.kicker.out");
            var ruleIn = RuleIn($"{b}.rule.in");
            var ruleOut = RuleOut($"{b}.rule.out");
            var textIn = TextIn($"{b}.text.in", AnimationTrigger.AfterPrevious, -0.3);
            var textOut = TextOut($"{b}.text.out");
            var size = Arena ? 70 : Serif ? 74 : Broadcast ? 64 : Anthem ? 72 : Covenant ? 66 : 60;
            var points = Label($"{b}.text", "Points", "First point\nSecond point\nThird point", 192, 300, 1536, 600, size,
                Loud ? "Montserrat-ExtraBold" : Covenant ? "Montserrat-SemiBold" : look.Lyric, caps: Loud, tracking: Loud ? 1 : 0,
                lineHeight: Loud ? 1.3 : 1.4, valign: TextVerticalAlignment.Top, shadow: TextShadow(18, 3), steps: [.. textIn, .. textOut]);
            Kinetically(points, b);
            return FullSlide("points", "Points",
            [
                points,
                Label($"{b}.kicker", "Kicker", "Today's message", 192, 180, 1536, 60, Loud ? 30 : 28, look.Kicker, look.Accent,
                    tracking: look.KickerTracking, caps: true, steps: [.. kickIn, .. kickOut]),
                Block($"{b}.rule", "Rule", 192, 250, 120, Arena ? 6 : Anthem ? 8 : Covenant ? 1.5 : 3, fill: AccentFill(), radius: 0, steps: [.. ruleIn, .. ruleOut]),
            ], Ids(kickIn, ruleIn, textIn, textOut, kickOut, ruleOut));
        }

        private Slide SectionTitleSlide()
        {
            var b = $"{ThemeId}.section";
            var kickIn = TextIn($"{b}.kicker.in", AnimationTrigger.WithPrevious, 0, rise: 14);
            var kickOut = FadeOut($"{b}.kicker.out");
            var titleIn = TextIn($"{b}.in", AnimationTrigger.AfterPrevious, -0.35);
            var titleOut = TextOut($"{b}.out");
            var ruleIn = RuleIn($"{b}.rule.in", delay: -0.35, edge: Minimal ? AnimationEdge.Left : AnimationEdge.Right);
            var ruleOut = RuleOut($"{b}.rule.out");
            var center = !Minimal;
            var align = center ? TextHorizontalAlignment.Center : TextHorizontalAlignment.Left;
            var (titleFont, titleSize, titleTracking) = pack switch
            {
                StarterPack.Arena => ("BebasNeue-Regular", 250.0, 6.0),
                StarterPack.Broadcast => ("Poppins-Bold", 132.0, 0.0),
                StarterPack.ModernSerif => ("DMSerifDisplay-Regular", 150.0, 0.0),
                // Covenant's titles are engraved capitals: a light weight, spaced wide.
                StarterPack.Covenant => ("Montserrat-Regular", 112.0, 18.0),
                StarterPack.Anthem => ("Montserrat-Black", 160.0, 2.0),
                _ => ("Poppins-SemiBold", 124.0, -1.0),
            };
            var title = Label($"{b}.text", "Section Title", "Section Title", center ? 160 : 192, 370, center ? 1600 : 1536, 300, titleSize, titleFont,
                align: align, tracking: titleTracking, caps: Arena || pack.IsHouseLook(), lineHeight: pack.IsHouseLook() ? 1.05 : 0.95, shadow: TextShadow(30, 5), steps: [.. titleIn, .. titleOut]);
            var kicker = Serif
                ? Label($"{b}.kicker", "Kicker", "Part one", 160, 300, 1600, 70, 46, "DMSerifDisplay-Italic", look.Accent, align, steps: [.. kickIn, .. kickOut])
                : Label($"{b}.kicker", "Kicker", "Part one", center ? 160 : 192, 320, center ? 1600 : 1536, 50, 28, look.Kicker, look.Accent, align,
                    tracking: look.KickerTracking, caps: true, steps: [.. kickIn, .. kickOut]);
            var rule = center
                ? Block($"{b}.rule", "Rule", Elegant ? 900 : 880, pack.IsHouseLook() ? 628 : 700, Elegant ? 120 : 160, RuleWeight, fill: AccentFill(), radius: 0, steps: [.. ruleIn, .. ruleOut])
                : Block($"{b}.rule", "Rule", 192, 690, 96, 4, color: look.Accent, radius: 2, steps: [.. ruleIn, .. ruleOut]);
            return FullSlide("section", "Section Title", [title, kicker, rule], Ids(kickIn, titleIn, ruleIn, titleOut, kickOut, ruleOut));
        }

        private Slide VerseSlide()
        {
            var b = $"{ThemeId}.verse";
            var verseIn = TextIn($"{b}.verse.in", AnimationTrigger.WithPrevious, 0);
            var verseOut = WordsOut($"{b}.verse.out");
            var ruleIn = RuleIn($"{b}.rule.in", delay: -0.4, edge: look.Centered ? AnimationEdge.Right : AnimationEdge.Left, duration: 0.5);
            var ruleOut = RuleOut($"{b}.rule.out");
            var refIn = TextIn($"{b}.ref.in", AnimationTrigger.WithPrevious, 0.15, rise: 14);
            var refOut = FadeOut($"{b}.ref.out");
            const string verse = "For God so loved the world, that he gave his only Son, that whoever believes in him should not perish but have eternal life.";
            var objects = new List<SlideObject>();
            List<string> order;
            if (Broadcast)
            {
                var barIn = RuleIn($"{b}.bar.in", AnimationTrigger.WithPrevious, null, AnimationEdge.Top, 0.6);
                var barOut = RuleOut($"{b}.bar.out", edge: AnimationEdge.Top);
                verseIn[0].Trigger = AnimationTrigger.AfterPrevious;
                verseIn[0].DelaySeconds = -0.35;
                objects.Add(Label($"{b}.verse", "Verse", verse, 240, 250, 1450, 470, 58, "Poppins-Medium", lineHeight: 1.22,
                    valign: TextVerticalAlignment.Bottom, shadow: TextShadow(18, 3), steps: [.. verseIn, .. verseOut]));
                objects.Add(Block($"{b}.bar", "Bar", 192, 260, 8, 560, color: look.Accent, radius: 4, steps: [.. barIn, .. barOut]));
                objects.Add(Block($"{b}.rule", "Rule", 240, 752, 64, 4, color: look.Accent, radius: 2, steps: [.. ruleIn, .. ruleOut]));
                objects.Add(Label($"{b}.ref", "Reference", "John 3:16 (ESV)", 240, 772, 1450, 50, 30, "Poppins-SemiBold", look.Accent,
                    tracking: 3, caps: true, steps: [.. refIn, .. refOut]));
                order = Ids(barIn, verseIn, ruleIn, refIn, verseOut, refOut, ruleOut, barOut);
                return FullSlide("verse", "Verse + Reference", objects, order);
            }
            var (font, size, line) = pack switch
            {
                StarterPack.Arena => ("Montserrat-SemiBold", 60.0, 1.2),
                StarterPack.ModernSerif => ("DMSerifDisplay-Italic", 68.0, 1.14),
                // The house looks are read on a 75-inch TV from up to 30 m (see Covenant's lyrics). A verse is
                // longer than a lyric line, so it can't be as big: 84 pt (capitals about 5 cm) in a heavier
                // weight and a taller box; a long passage goes on to the next slide rather than shrinking.
                StarterPack.Covenant => ("Montserrat-SemiBold", 84.0, 1.22),
                StarterPack.Anthem => ("Montserrat-Bold", 84.0, 1.16),
                _ => ("Poppins-Regular", 56.0, 1.32),
            };
            var center = look.Centered;
            var house = pack.IsHouseLook();
            objects.Add(Label($"{b}.verse", "Verse", verse, house ? 130 : center ? 220 : 192, house ? HouseVerseTop : 220, house ? 1660 : center ? 1480 : 1400, house ? HouseVerseBottom - HouseVerseTop : 500, size, font, align: Align,
                lineHeight: line, valign: TextVerticalAlignment.Bottom, shadow: TextShadow(20, 3), steps: [.. verseIn, .. verseOut]));
            objects.Add(Block($"{b}.rule", "Rule", center ? 920 : 192, 768, center ? 80 : 64, Elegant ? 1.5 : Anthem ? 6 : 4, fill: AccentFill(), radius: 0, steps: [.. ruleIn, .. ruleOut]));
            objects.Add(Label($"{b}.ref", "Reference", "John 3:16 (ESV)", house ? 130 : center ? 220 : 192, 790, house ? 1660 : center ? 1480 : 1400, house ? 70 : 50, house ? 42 : Elegant ? 26 : 30, look.Kicker, look.Accent,
                align: Align, tracking: look.KickerTracking - 2, caps: true, steps: [.. refIn, .. refOut]));
            order = Ids(verseIn, ruleIn, refIn, verseOut, refOut, ruleOut);
            return FullSlide("verse", "Verse + Reference", objects, order);
        }

        private Slide PointSlide()
        {
            var b = $"{ThemeId}.point";
            var kickIn = TextIn($"{b}.kicker.in", AnimationTrigger.WithPrevious, 0, rise: 14);
            var kickOut = FadeOut($"{b}.kicker.out");
            var textIn = TextIn($"{b}.text.in", AnimationTrigger.AfterPrevious, -0.3);
            var textOut = TextOut($"{b}.text.out");
            var ruleIn = RuleIn($"{b}.rule.in", delay: -0.5);
            var ruleOut = RuleOut($"{b}.rule.out");
            var center = look.Centered;
            var (font, size, line) = pack switch
            {
                StarterPack.Arena => ("Montserrat-Black", 96.0, 1.02),
                StarterPack.Broadcast => ("Poppins-Bold", 84.0, 1.1),
                StarterPack.ModernSerif => ("DMSerifDisplay-Regular", 96.0, 1.06),
                StarterPack.Covenant => ("Montserrat-SemiBold", 84.0, 1.16),
                StarterPack.Anthem => ("Montserrat-Black", 100.0, 1.1),
                _ => ("Poppins-SemiBold", 80.0, 1.15),
            };
            var text = Label($"{b}.text", "Point", "Faith is not the absence of fear — it is trust that outlasts it.",
                center ? 200 : 192, 330, center ? 1520 : 1450, 470, size, font, align: Align, caps: Loud, tracking: Loud ? 1 : 0,
                lineHeight: line, valign: TextVerticalAlignment.Top, shadow: TextShadow(), steps: [.. textIn, .. textOut]);
            return FullSlide("point", "Point",
            [
                text,
                Label($"{b}.kicker", "Kicker", "Point 1", center ? 200 : 192, 240, center ? 1520 : 1450, 50, 28, look.Kicker, look.Accent,
                    align: Align, tracking: look.KickerTracking, caps: true, steps: [.. kickIn, .. kickOut]),
                Block($"{b}.rule", "Rule", center ? 900 : 192, 300, center ? 120 : 96, Elegant ? 1.5 : Anthem ? 8 : 4, fill: AccentFill(), radius: 0, steps: [.. ruleIn, .. ruleOut]),
            ], Ids(kickIn, textIn, ruleIn, textOut, kickOut, ruleOut));
        }

        private Slide QuoteSlide()
        {
            var b = $"{ThemeId}.quote";
            var markIn = PopIn($"{b}.mark.in", AnimationTrigger.WithPrevious, null, 0.7);
            var markOut = FadeOut($"{b}.mark.out", AnimationTrigger.AfterPrevious, -0.2);
            var bodyIn = TextIn($"{b}.body.in", AnimationTrigger.AfterPrevious, -0.25);
            var bodyOut = TextOut($"{b}.body.out");
            var ruleIn = RuleIn($"{b}.rule.in", delay: -0.5);
            var ruleOut = RuleOut($"{b}.rule.out");
            var sourceIn = TextIn($"{b}.source.in", AnimationTrigger.WithPrevious, 0.15, rise: 12);
            var sourceOut = FadeOut($"{b}.source.out");
            var center = look.Centered;
            // The mark is a fixed glyph (no one types into it), so Covenant can have DM Serif's lovely curl.
            var markFont = Elegant ? "DMSerifDisplay-Regular" : Loud ? "Montserrat-Black" : "Poppins-Bold";
            var (font, size) = pack switch
            {
                StarterPack.Arena => ("Montserrat-Bold", 62.0),
                StarterPack.ModernSerif => ("DMSerifDisplay-Italic", 68.0),
                StarterPack.Broadcast => ("Poppins-Medium", 58.0),
                StarterPack.Covenant => ("Montserrat-Regular", 60.0),
                StarterPack.Anthem => ("Montserrat-Bold", 62.0),
                _ => ("Poppins-Regular", 56.0),
            };
            var body = Label($"{b}.body", "Quote", "The quote goes here — long enough to wrap onto a second line, and it should still breathe.",
                center ? 260 : 192, 360, center ? 1400 : 1400, 340, size, font, align: Align, caps: false, lineHeight: Covenant ? 1.26 : 1.18,
                valign: TextVerticalAlignment.Top, shadow: TextShadow(20, 3), steps: [.. bodyIn, .. bodyOut]);
            return FullSlide("quote", "Quote",
            [
                body,
                Label($"{b}.mark", "Quote Mark", "“", center ? 860 : 180, 120, 200, 260, Elegant ? 300 : 260, markFont, look.Accent,
                    align: center ? TextHorizontalAlignment.Center : TextHorizontalAlignment.Left, steps: [.. markIn, .. markOut]),
                Block($"{b}.rule", "Rule", center ? 920 : 192, 742, center ? 80 : 64, Elegant ? 1.5 : Anthem ? 6 : 4, fill: AccentFill(), radius: 0, steps: [.. ruleIn, .. ruleOut]),
                Label($"{b}.source", "Source", "Attribution", center ? 260 : 192, 764, 1400, 50, 26, look.Kicker, look.Accent, align: Align,
                    tracking: look.KickerTracking - 2, caps: true, steps: [.. sourceIn, .. sourceOut]),
            ], Ids(markIn, bodyIn, ruleIn, sourceIn, bodyOut, sourceOut, ruleOut, markOut));
        }

        private Slide CallToActionSlide()
        {
            var b = $"{ThemeId}.ctaFull";
            var cardIn = PlateIn($"{b}.card.in");
            var cardOut = PlateOut($"{b}.card.out");
            var headIn = TextIn($"{b}.head.in", AnimationTrigger.AfterPrevious, -0.35);
            var headOut = TextOut($"{b}.head.out");
            var bodyIn = TextIn($"{b}.body.in", AnimationTrigger.WithPrevious, 0.12, rise: 16);
            var bodyOut = FadeOut($"{b}.body.out");
            var pillIn = PopIn($"{b}.pill.in", delay: -0.3, from: 0.85);
            var pillOut = PopOut($"{b}.pill.out");
            var pillTextIn = FadeIn($"{b}.pilltext.in", delay: 0.1, duration: 0.4);
            var pillTextOut = FadeOut($"{b}.pilltext.out");
            const double cx = 360, cy = 250, cw = 1200, ch = 580;
            var pillW = 340.0;
            var pillX = look.Centered ? cx + (cw - pillW) / 2 : cx + 80;
            var align = Align;
            // The card goes first so it draws behind the words; the heading is still the first text (the slide's text lands there).
            return FullSlide("ctaFull", "Call to Action",
            [
                Block($"{b}.card", "Card", cx, cy, cw, ch, fill: Gradient(135, (look.Plate2, 0), (look.Plate, 1)), radius: Minimal ? 28 : look.Radius,
                    stroke: Elegant ? new ObjectStroke { ColorHex = WithAlpha(look.Accent, 0.6), Width = 1.5 } : null,
                    shadow: new ObjectShadow { ColorHex = "#00000080", BlurRadius = 40, OffsetX = 0, OffsetY = 16 }, steps: [.. cardIn, .. cardOut]),
                Label($"{b}.head", "Heading", "Next Steps", cx + 80, cy + 80, cw - 160, 120, Loud ? 96 : 84, Loud ? "Montserrat-Black" : look.Display,
                    align: align, caps: Loud, steps: [.. headIn, .. headOut]),
                Label($"{b}.body", "Body", "Text NEXT to 555-0100 or stop by the Welcome Desk after the service.", cx + 80, cy + 220, cw - 160, 150,
                    40, look.Body, look.Soft, align, lineHeight: 1.25, valign: TextVerticalAlignment.Top, steps: [.. bodyIn, .. bodyOut]),
                Block($"{b}.pill", "Button", pillX, cy + ch - 150, pillW, 76, fill: AccentFill(), radius: Loud || Elegant ? 0 : 38, steps: [.. pillIn, .. pillOut]),
                Label($"{b}.pilltext", "Button Label", "Text NEXT", pillX, cy + ch - 150, pillW, 76, 28, look.Kicker, look.InkOnAccent,
                    TextHorizontalAlignment.Center, tracking: 3, caps: true, steps: [.. pillTextIn, .. pillTextOut]),
            ], Ids(cardIn, headIn, bodyIn, pillIn, pillTextIn, headOut, bodyOut, pillTextOut, pillOut, cardOut));
        }

        /// <summary>
        /// The pre-service countdown: "Service starts in" over big digits linked to a timer (the one
        /// running, or the first, unless the box names one). The digits come from the design itself,
        /// so a slide only needs its two lines of words.
        /// </summary>
        private Slide CountdownSlide()
        {
            var b = $"{ThemeId}.countdown";
            var kickIn = TextIn($"{b}.kicker.in", AnimationTrigger.WithPrevious, 0, rise: 18);
            var kickOut = FadeOut($"{b}.kicker.out");
            // The digits come into focus (one In: a second on the same object reads as "already shown" on the Mac).
            var digitsIn = new List<AnimationStep>
            {
                Step($"{b}.digits.in", AnimationKind.In, StepAnimation.Blur, AnimationTrigger.AfterPrevious, -0.4, 1.0, AnimationRamp.Out, true, amount: 30),
            };
            var digitsOut = TextOut($"{b}.digits.out");
            var ruleIn = RuleIn($"{b}.rule.in", delay: -0.5, edge: AnimationEdge.Right);
            var ruleOut = RuleOut($"{b}.rule.out");
            var messageIn = TextIn($"{b}.message.in", AnimationTrigger.WithPrevious, 0.1, rise: 14);
            var messageOut = FadeOut($"{b}.message.out");
            var digits = Label($"{b}.digits", "Countdown", "5:00", 160, 330, 1600, 430, Serif ? 400 : Loud ? 440 : 400, CountdownDigits,
                align: TextHorizontalAlignment.Center, tracking: Loud ? 8 : 4, lineHeight: 0.9, shadow: TextShadow(40, 8),
                link: new TextLink { Source = TextSourceKind.Timer, TimerPattern = "MM:ss", UsesWarningColor = false },
                steps: [.. digitsIn, .. digitsOut]);
            // The small words sit on a busy background, so they get a soft shadow too.
            var kicker = Serif
                ? Label($"{b}.kicker", "Kicker", "Service starts in", 160, 238, 1600, 90, 58, "DMSerifDisplay-Italic", look.Accent,
                    TextHorizontalAlignment.Center, shadow: TextShadow(16, 2), steps: [.. kickIn, .. kickOut])
                : Label($"{b}.kicker", "Kicker", "Service starts in", 160, 252, 1600, 60, Loud ? 34 : 30, look.Kicker, look.Accent,
                    TextHorizontalAlignment.Center, tracking: Loud ? 16 : look.KickerTracking + 4, caps: true, shadow: TextShadow(16, 2), steps: [.. kickIn, .. kickOut]);
            return FullSlide("countdown", "Countdown",
            [
                kicker,
                digits,
                Block($"{b}.rule", "Rule", 900, 780, 120, Elegant ? 1.5 : Anthem ? 6 : 4, fill: AccentFill(), radius: 0, steps: [.. ruleIn, .. ruleOut]),
                Label($"{b}.message", "Message", "Grab a coffee and find a seat. We're so glad you're here.", 260, 810, 1400, 60, 32, look.Body, look.Soft,
                    TextHorizontalAlignment.Center, tracking: 0.5, shadow: TextShadow(16, 2), steps: [.. messageIn, .. messageOut]),
            ], Ids(kickIn, digitsIn, ruleIn, messageIn, digitsOut, kickOut, messageOut, ruleOut));
        }

        // MARK: Lower thirds

        private Overlay LyricsLowerThird(string b)
        {
            var bandIn = Broadcast || Minimal ? PlateIn($"{b}.band.in") : FadeIn($"{b}.band.in", duration: 0.7);
            var bandOut = Broadcast || Minimal ? PlateOut($"{b}.band.out") : FadeOut($"{b}.band.out", AnimationTrigger.AfterPrevious, -0.1, 0.6);
            var textIn = TextIn($"{b}.text.in", AnimationTrigger.AfterPrevious, -0.45);
            var textOut = TextOut($"{b}.text.out");
            var objects = new List<SlideObject>();
            List<string> order;
            switch (pack)
            {
                case StarterPack.Arena:
                    objects.Add(Label($"{b}.text", "Lyrics", SampleLyrics, 192, 806, 1536, 196, 54, "Montserrat-ExtraBold", align: TextHorizontalAlignment.Center,
                        tracking: 1, caps: true, lineHeight: 1.06, shrink: true, page: true, shadow: TextShadow(22, 3), steps: [.. textIn, .. textOut]));
                    objects.Insert(0, Block($"{b}.band", "Band", 0, 560, 1920, 520, fill: Floor(), radius: 0, steps: [.. bandIn, .. bandOut]));
                    order = Ids(bandIn, textIn, textOut, bandOut);
                    break;
                case StarterPack.Broadcast:
                {
                    var barIn = RuleIn($"{b}.bar.in", AnimationTrigger.WithPrevious, 0.15, AnimationEdge.Top, 0.45);
                    var barOut = RuleOut($"{b}.bar.out", edge: AnimationEdge.Top);
                    objects.Add(Label($"{b}.text", "Lyrics", SampleLyrics, 206, 826, 1520, 164, 46, "Poppins-SemiBold", lineHeight: 1.16,
                        shrink: true, page: true, steps: [.. textIn, .. textOut]));
                    objects.Insert(0, Block($"{b}.band", "Plate", 150, 812, 1620, 192, fill: Gradient(0, (look.Plate, 0), (look.Plate2, 1)),
                        shadow: new ObjectShadow { ColorHex = "#00000066", BlurRadius = 24, OffsetX = 0, OffsetY = 8 }, steps: [.. bandIn, .. bandOut]));
                    objects.Insert(1, Block($"{b}.bar", "Accent Bar", 150, 812, 10, 192, color: look.Accent, radius: 0, steps: [.. barIn, .. barOut]));
                    order = Ids(bandIn, barIn, textIn, textOut, bandOut, barOut);
                    break;
                }
                case StarterPack.Covenant:
                {
                    // Words straight on the picture over a deep, soft floor; a gold hairline above them.
                    var ruleIn = RuleIn($"{b}.rule.in", AnimationTrigger.WithPrevious, 0.35, AnimationEdge.Right, 1.0);
                    var ruleOut = RuleOut($"{b}.rule.out");
                    objects.Add(Label($"{b}.text", "Lyrics", SampleLyrics, 240, 828, 1440, 176, 50, "Montserrat-Regular", align: TextHorizontalAlignment.Center,
                        tracking: 0.3, lineHeight: 1.12, shrink: true, page: true, shadow: TextShadow(22, 2), steps: [.. textIn, .. textOut]));
                    objects.Insert(0, Block($"{b}.band", "Band", 0, 560, 1920, 520, fill: Floor(), radius: 0, steps: [.. bandIn, .. bandOut]));
                    objects.Insert(1, Block($"{b}.rule", "Hairline", 900, 806, 120, 1.5, color: look.Accent, radius: 0, steps: [.. ruleIn, .. ruleOut]));
                    order = Ids(bandIn, ruleIn, textIn, textOut, bandOut, ruleOut);
                    break;
                }
                case StarterPack.Anthem:
                {
                    // Big capitals over a floor, under a short sky-to-violet bar.
                    var barIn = RuleIn($"{b}.bar.in", AnimationTrigger.WithPrevious, 0.15, AnimationEdge.Left, 0.45);
                    var barOut = RuleOut($"{b}.bar.out");
                    objects.Add(Label($"{b}.text", "Lyrics", SampleLyrics, 160, 826, 1600, 180, 52, "Montserrat-ExtraBold", align: TextHorizontalAlignment.Center,
                        tracking: 1, caps: true, lineHeight: 1.12, shrink: true, page: true, shadow: TextShadow(22, 3), steps: [.. textIn, .. textOut]));
                    objects.Insert(0, Block($"{b}.band", "Band", 0, 540, 1920, 540, fill: Floor(), radius: 0, steps: [.. bandIn, .. bandOut]));
                    objects.Insert(1, Block($"{b}.bar", "Accent Bar", 880, 800, 160, 8, fill: AccentFill(), radius: 0, steps: [.. barIn, .. barOut]));
                    order = Ids(bandIn, barIn, textIn, textOut, bandOut, barOut);
                    break;
                }
                case StarterPack.ModernSerif:
                {
                    var ruleIn = RuleIn($"{b}.rule.in", AnimationTrigger.WithPrevious, 0.3, AnimationEdge.Right, 0.8);
                    var ruleOut = RuleOut($"{b}.rule.out");
                    objects.Add(Label($"{b}.text", "Lyrics", SampleLyrics, 240, 836, 1440, 160, 52, "DMSerifDisplay-Regular", align: TextHorizontalAlignment.Center,
                        lineHeight: 1.08, shrink: true, page: true, shadow: TextShadow(20, 2), steps: [.. textIn, .. textOut]));
                    objects.Insert(0, Block($"{b}.band", "Band", 0, 600, 1920, 480, fill: Floor(), radius: 0, steps: [.. bandIn, .. bandOut]));
                    objects.Insert(1, Block($"{b}.rule", "Hairline", 890, 816, 140, 1.5, color: look.Accent, radius: 0, steps: [.. ruleIn, .. ruleOut]));
                    order = Ids(bandIn, ruleIn, textIn, textOut, bandOut, ruleOut);
                    break;
                }
                default:
                    objects.Add(Label($"{b}.text", "Lyrics", SampleLyrics, 236, 842, 1448, 136, 42, "Poppins-Medium", lineHeight: 1.2,
                        shrink: true, page: true, steps: [.. textIn, .. textOut]));
                    objects.Insert(0, Block($"{b}.band", "Plate", 192, 826, 1536, 168, color: look.Plate,
                        stroke: new ObjectStroke { ColorHex = "#FFFFFF1F", Width = 1 }, steps: [.. bandIn, .. bandOut]));
                    order = Ids(bandIn, textIn, textOut, bandOut);
                    break;
            }
            return new Overlay { Id = b, Name = "Lyrics (Lower Third)", Objects = objects, AnimationOrder = order };
        }

        private Overlay NamePlate(string b, bool timed)
        {
            var outTrigger = timed ? AnimationTrigger.AfterPrevious : AnimationTrigger.OnClick;
            double? outDelay = timed ? 6 : null;
            var nameIn = TextIn($"{b}.name.in", AnimationTrigger.AfterPrevious, -0.3);
            var nameOut = TextOut($"{b}.name.out", outTrigger, outDelay);
            var titleIn = TextIn($"{b}.title.in", AnimationTrigger.WithPrevious, 0.12, rise: 14);
            var titleOut = FadeOut($"{b}.title.out");
            var objects = new List<SlideObject>();
            List<string> order;
            switch (pack)
            {
                case StarterPack.Broadcast:
                {
                    var plateIn = PlateIn($"{b}.plate.in");
                    var plateOut = PlateOut($"{b}.plate.out", delay: -0.15);
                    var bandIn = PlateIn($"{b}.band.in", AnimationTrigger.WithPrevious, 0.1);
                    var bandOut = PlateOut($"{b}.band.out", AnimationTrigger.WithPrevious, 0.05);
                    objects =
                    [
                        Block($"{b}.plate", "Plate", 150, 826, 820, 100, fill: Gradient(0, (look.Plate, 0), (look.Plate2, 1)), radius: 0, steps: [.. plateIn, .. plateOut]),
                        Block($"{b}.band", "Title Band", 150, 926, 820, 52, color: look.Accent, radius: 0, steps: [.. bandIn, .. bandOut]),
                        Label($"{b}.name", "Name", "Full Name", 190, 826, 760, 100, 54, "Poppins-Bold", shrink: true, page: true, steps: [.. nameIn, .. nameOut]),
                        Label($"{b}.title", "Title", "Title or role", 190, 926, 760, 52, 24, "Poppins-SemiBold", look.InkOnAccent, tracking: 3, caps: true,
                            steps: [.. titleIn, .. titleOut]),
                    ];
                    order = Ids(plateIn, bandIn, nameIn, titleIn, nameOut, titleOut, bandOut, plateOut);
                    break;
                }
                case StarterPack.MinimalSans:
                {
                    var plateIn = PlateIn($"{b}.plate.in");
                    var plateOut = PlateOut($"{b}.plate.out", delay: -0.15);
                    var dotIn = PopIn($"{b}.dot.in", AnimationTrigger.WithPrevious, 0.2, 0.2);
                    var dotOut = PopOut($"{b}.dot.out");
                    objects =
                    [
                        Block($"{b}.plate", "Plate", 192, 832, 780, 138, color: look.Plate, stroke: new ObjectStroke { ColorHex = "#FFFFFF1F", Width = 1 },
                            steps: [.. plateIn, .. plateOut]),
                        Block($"{b}.dot", "Dot", 232, 868, 14, 14, color: look.Accent, ellipse: true, steps: [.. dotIn, .. dotOut]),
                        Label($"{b}.name", "Name", "Full Name", 262, 844, 680, 64, 46, "Poppins-SemiBold", shrink: true, page: true, steps: [.. nameIn, .. nameOut]),
                        Label($"{b}.title", "Title", "Title or role", 262, 906, 680, 44, 26, "Poppins-Regular", look.Soft, steps: [.. titleIn, .. titleOut]),
                    ];
                    order = Ids(plateIn, dotIn, nameIn, titleIn, nameOut, titleOut, dotOut, plateOut);
                    break;
                }
                case StarterPack.Anthem:
                {
                    // A dark name plate over a sky-to-violet title bar, both wiping on crisply.
                    var plateIn = PlateIn($"{b}.plate.in");
                    var plateOut = PlateOut($"{b}.plate.out", delay: -0.15);
                    var barIn = PlateIn($"{b}.bar.in", AnimationTrigger.WithPrevious, 0.12);
                    var barOut = PlateOut($"{b}.bar.out", AnimationTrigger.WithPrevious, 0.05);
                    objects =
                    [
                        Block($"{b}.plate", "Plate", 150, 822, 880, 104, fill: Gradient(0, (look.Plate, 0), (look.Plate2, 1)), radius: 0,
                            shadow: new ObjectShadow { ColorHex = "#00000066", BlurRadius = 28, OffsetX = 0, OffsetY = 10 }, steps: [.. plateIn, .. plateOut]),
                        Block($"{b}.bar", "Title Bar", 150, 926, 560, 50, fill: AccentFill(), radius: 0, steps: [.. barIn, .. barOut]),
                        Label($"{b}.name", "Name", "Full Name", 186, 822, 820, 104, 54, "Montserrat-Black", caps: true, tracking: 1, shrink: true, page: true,
                            steps: [.. nameIn, .. nameOut]),
                        Label($"{b}.title", "Title", "Title or role", 186, 926, 500, 50, 22, "Montserrat-ExtraBold", look.InkOnAccent, tracking: 4, caps: true,
                            steps: [.. titleIn, .. titleOut]),
                    ];
                    order = Ids(plateIn, barIn, nameIn, titleIn, nameOut, titleOut, barOut, plateOut);
                    break;
                }
                default:
                {
                    // Arena, Modern Serif and Covenant: words straight on the picture, over a soft floor, with an accent line.
                    var floorIn = FadeIn($"{b}.floor.in", duration: 0.7);
                    var floorOut = FadeOut($"{b}.floor.out", AnimationTrigger.AfterPrevious, -0.2, 0.6);
                    var ruleIn = RuleIn($"{b}.rule.in", AnimationTrigger.WithPrevious, 0.1, duration: 0.6);
                    var ruleOut = RuleOut($"{b}.rule.out");
                    objects =
                    [
                        Block($"{b}.floor", "Floor", 0, 640, 1920, 440, fill: Floor(), radius: 0, steps: [.. floorIn, .. floorOut]),
                        Block($"{b}.rule", "Accent", 192, Arena ? 832 : Covenant ? 984 : 968, Arena ? 72 : 240, Arena ? 6 : 1.5, color: look.Accent, radius: 0, steps: [.. ruleIn, .. ruleOut]),
                        Label($"{b}.name", "Name", "Full Name", 192, Covenant ? 836 : 846, 1200, 86, Arena ? 68 : Covenant ? 62 : 70, Arena ? "Montserrat-Black" : Covenant ? "Montserrat-SemiBold" : "DMSerifDisplay-Regular",
                            caps: Arena, tracking: Arena ? 1 : 0, shrink: true, page: true, shadow: TextShadow(20, 3), steps: [.. nameIn, .. nameOut]),
                        Label($"{b}.title", "Title", "Title or role", 192, Arena ? 926 : Covenant ? 930 : 918, 1200, 44, Arena ? 26 : 24, look.Kicker, look.Accent,
                            tracking: look.KickerTracking - 2, caps: true, shadow: TextShadow(14, 2), steps: [.. titleIn, .. titleOut]),
                    ];
                    order = Ids(floorIn, ruleIn, nameIn, titleIn, nameOut, titleOut, ruleOut, floorOut);
                    break;
                }
            }
            return new Overlay { Id = b, Name = timed ? "Name + Title (timed)" : "Name + Title", Objects = objects, AnimationOrder = order };
        }

        private Overlay VerseLowerThird(string b)
        {
            var bandIn = Broadcast || Minimal ? PlateIn($"{b}.band.in") : FadeIn($"{b}.band.in", duration: 0.7);
            var bandOut = Broadcast || Minimal ? PlateOut($"{b}.band.out") : FadeOut($"{b}.band.out", AnimationTrigger.AfterPrevious, -0.1, 0.6);
            var verseIn = TextIn($"{b}.verse.in", AnimationTrigger.AfterPrevious, -0.45);
            var verseOut = TextOut($"{b}.verse.out");
            var refIn = TextIn($"{b}.ref.in", AnimationTrigger.WithPrevious, 0.2, rise: 12);
            var refOut = FadeOut($"{b}.ref.out");
            const string verse = "For God so loved the world, that he gave his only Son, that whoever believes in him should not perish but have eternal life.";
            List<SlideObject> objects;
            List<string> order;
            switch (pack)
            {
                case StarterPack.Broadcast:
                {
                    var barIn = RuleIn($"{b}.bar.in", AnimationTrigger.WithPrevious, 0.15, AnimationEdge.Top, 0.45);
                    var barOut = RuleOut($"{b}.bar.out", edge: AnimationEdge.Top);
                    var tagIn = PlateIn($"{b}.tag.in", AnimationTrigger.AfterPrevious, -0.3, AnimationEdge.Right);
                    var tagOut = PlateOut($"{b}.tag.out", AnimationTrigger.WithPrevious, null, AnimationEdge.Right);
                    objects =
                    [
                        Block($"{b}.band", "Plate", 150, 800, 1620, 204, fill: Gradient(0, (look.Plate, 0), (look.Plate2, 1)),
                            shadow: new ObjectShadow { ColorHex = "#00000066", BlurRadius = 24, OffsetX = 0, OffsetY = 8 }, steps: [.. bandIn, .. bandOut]),
                        Block($"{b}.bar", "Accent Bar", 150, 800, 10, 204, color: look.Accent, radius: 0, steps: [.. barIn, .. barOut]),
                        Label($"{b}.verse", "Verse", verse, 206, 818, 1500, 120, 38, "Poppins-Medium", lineHeight: 1.16, valign: TextVerticalAlignment.Top,
                            shrink: true, page: true, steps: [.. verseIn, .. verseOut]),
                        Block($"{b}.tag", "Reference Plate", 1410, 946, 360, 58, color: look.Accent, radius: 0, steps: [.. tagIn, .. tagOut]),
                        Label($"{b}.ref", "Reference", "John 3:16 (ESV)", 1410, 946, 360, 58, 24, "Poppins-SemiBold", look.InkOnAccent,
                            TextHorizontalAlignment.Center, tracking: 2, caps: true, steps: [.. refIn, .. refOut]),
                    ];
                    order = Ids(bandIn, barIn, verseIn, tagIn, refIn, verseOut, refOut, tagOut, bandOut, barOut);
                    break;
                }
                case StarterPack.MinimalSans:
                    objects =
                    [
                        Block($"{b}.band", "Plate", 192, 800, 1536, 196, color: look.Plate, stroke: new ObjectStroke { ColorHex = "#FFFFFF1F", Width = 1 },
                            steps: [.. bandIn, .. bandOut]),
                        Label($"{b}.verse", "Verse", verse, 236, 822, 1448, 110, 36, "Poppins-Regular", lineHeight: 1.25, valign: TextVerticalAlignment.Top,
                            shrink: true, page: true, steps: [.. verseIn, .. verseOut]),
                        Label($"{b}.ref", "Reference", "John 3:16 (ESV)", 236, 938, 1448, 40, 24, "Poppins-Medium", look.Accent, tracking: 4, caps: true,
                            steps: [.. refIn, .. refOut]),
                    ];
                    order = Ids(bandIn, verseIn, refIn, verseOut, refOut, bandOut);
                    break;
                default:
                {
                    var ruleIn = RuleIn($"{b}.rule.in", AnimationTrigger.WithPrevious, 0.25, AnimationEdge.Right, 0.6);
                    var ruleOut = RuleOut($"{b}.rule.out");
                    // The house looks are read on the room's 75-inch TV from up to 30 m, not over a camera picture on a
                    // phone: their verse is 60 pt (capitals about 3.6 cm) in a heavier weight, in a wider, taller box
                    // that holds three lines; a longer verse turns the page. The others keep the broadcast size.
                    var house = pack.IsHouseLook();
                    objects =
                    [
                        Block($"{b}.band", "Band", 0, house ? 470 : 560, 1920, house ? 610 : 520, fill: Floor(), radius: 0, steps: [.. bandIn, .. bandOut]),
                        Label($"{b}.verse", "Verse", verse, house ? 150 : 260, house ? 690 : 790, house ? 1620 : 1400, house ? 232 : 132, house ? 60 : Serif ? 44 : 40,
                            Serif ? "DMSerifDisplay-Italic" : Covenant ? "Montserrat-SemiBold" : Anthem ? "Montserrat-Bold" : "Montserrat-SemiBold",
                            align: TextHorizontalAlignment.Center, lineHeight: Covenant ? 1.22 : 1.14, valign: TextVerticalAlignment.Bottom,
                            shrink: true, page: true, shadow: TextShadow(20, 2), steps: [.. verseIn, .. verseOut]),
                        Block($"{b}.rule", "Hairline", 920, 938, 80, Elegant ? 1.5 : Anthem ? 6 : 4, fill: AccentFill(), radius: 0, steps: [.. ruleIn, .. ruleOut]),
                        Label($"{b}.ref", "Reference", "John 3:16 (ESV)", house ? 150 : 260, 952, house ? 1620 : 1400, house ? 48 : 40, house ? 32 : Elegant ? 22 : 24, look.Kicker, look.Accent,
                            TextHorizontalAlignment.Center, tracking: look.KickerTracking - 2, caps: true, shadow: TextShadow(12, 2), steps: [.. refIn, .. refOut]),
                    ];
                    order = Ids(bandIn, verseIn, ruleIn, refIn, verseOut, refOut, ruleOut, bandOut);
                    break;
                }
            }
            return new Overlay { Id = b, Name = "Verse + Reference", Objects = objects, AnimationOrder = order };
        }

        /// <summary>A point on the lower third: its tag ("POINT 1") and the words. <paramref name="simple"/> drops the tag (the default "Lower Third" design).</summary>
        private Overlay PointLowerThird(string b, bool simple = false)
        {
            var bandIn = Broadcast || Minimal ? PlateIn($"{b}.band.in") : FadeIn($"{b}.band.in", duration: 0.7);
            var bandOut = Broadcast || Minimal ? PlateOut($"{b}.band.out") : FadeOut($"{b}.band.out", AnimationTrigger.AfterPrevious, -0.1, 0.6);
            var textIn = TextIn($"{b}.text.in", AnimationTrigger.AfterPrevious, -0.45);
            var textOut = TextOut($"{b}.text.out");
            var tagIn = PopIn($"{b}.tag.in", AnimationTrigger.WithPrevious, 0, 0.7);
            var tagOut = PopOut($"{b}.tag.out");
            var kickIn = FadeIn($"{b}.kicker.in", delay: 0.1, duration: 0.4);
            var kickOut = FadeOut($"{b}.kicker.out");
            var objects = new List<SlideObject>();
            var textY = simple ? 846.0 : 880.0;
            var (font, size) = pack switch
            {
                StarterPack.Arena => ("Montserrat-ExtraBold", 50.0),
                StarterPack.Broadcast => ("Poppins-SemiBold", 44.0),
                StarterPack.ModernSerif => ("DMSerifDisplay-Regular", 52.0),
                StarterPack.Covenant => ("Montserrat-SemiBold", 48.0),
                StarterPack.Anthem => ("Montserrat-ExtraBold", 50.0),
                _ => ("Poppins-Medium", 42.0),
            };
            var x = Broadcast ? 206.0 : Minimal ? 236 : 192;
            var w = Broadcast ? 1520.0 : Minimal ? 1448 : 1536;
            var text = Label($"{b}.text", "Point", "Faith is not the absence of fear — it is trust that outlasts it.", x, textY, w, simple ? 140 : 108,
                size, font, caps: Loud, tracking: Loud ? 1 : 0, lineHeight: Covenant ? 1.16 : 1.08, shrink: true, page: true,
                shadow: Broadcast || Minimal ? null : TextShadow(20, 2), steps: [.. textIn, .. textOut]);
            objects.Add(Broadcast
                ? Block($"{b}.band", "Plate", 150, 812, 1620, 192, fill: Gradient(0, (look.Plate, 0), (look.Plate2, 1)), steps: [.. bandIn, .. bandOut])
                : Minimal
                    ? Block($"{b}.band", "Plate", 192, 826, 1536, 168, color: look.Plate, stroke: new ObjectStroke { ColorHex = "#FFFFFF1F", Width = 1 }, steps: [.. bandIn, .. bandOut])
                    : Block($"{b}.band", "Band", 0, 600, 1920, 480, fill: Floor(), radius: 0, steps: [.. bandIn, .. bandOut]));
            List<string> order;
            if (simple)
            {
                objects.Add(text);
                order = Ids(bandIn, textIn, textOut, bandOut);
            }
            else
            {
                var tagX = Broadcast ? 206.0 : Minimal ? 236 : 192;
                objects.Add(text);
                objects.Add(Block($"{b}.tag", "Tag", tagX, 832, 168, 40, fill: AccentFill(), radius: Minimal ? 20 : Broadcast ? 4 : 0, steps: [.. tagIn, .. tagOut]));
                objects.Add(Label($"{b}.kicker", "Kicker", "Point 1", tagX, 832, 168, 40, 20, look.Kicker, look.InkOnAccent, TextHorizontalAlignment.Center,
                    tracking: 3, caps: true, steps: [.. kickIn, .. kickOut]));
                order = Ids(bandIn, tagIn, kickIn, textIn, textOut, kickOut, tagOut, bandOut);
            }
            return new Overlay { Id = b, Name = "Point", Objects = objects, AnimationOrder = order };
        }

        private Overlay CallToActionLower(string b)
        {
            var cardIn = PlateIn($"{b}.card.in");
            var cardOut = PlateOut($"{b}.card.out");
            var headIn = TextIn($"{b}.head.in", AnimationTrigger.AfterPrevious, -0.35);
            var headOut = TextOut($"{b}.head.out");
            var bodyIn = TextIn($"{b}.body.in", AnimationTrigger.WithPrevious, 0.12, rise: 12);
            var bodyOut = FadeOut($"{b}.body.out");
            var pillIn = PopIn($"{b}.pill.in", delay: -0.3, from: 0.85);
            var pillOut = PopOut($"{b}.pill.out");
            var pillTextIn = FadeIn($"{b}.pilltext.in", delay: 0.1, duration: 0.4);
            var pillTextOut = FadeOut($"{b}.pilltext.out");
            const double cx = 192, cy = 812, cw = 1536, ch = 180;
            return new Overlay
            {
                Id = b, Name = "Call to Action",
                Objects =
                [
                    Block($"{b}.card", "Card", cx, cy, cw, ch, fill: Gradient(0, (look.Plate, 0), (look.Plate2, 1)), radius: Minimal ? 18 : look.Radius,
                        stroke: Elegant ? new ObjectStroke { ColorHex = WithAlpha(look.Accent, 0.6), Width = 1.5 } : Minimal ? new ObjectStroke { ColorHex = "#FFFFFF1F", Width = 1 } : null,
                        steps: [.. cardIn, .. cardOut]),
                    Label($"{b}.head", "Heading", "Next Steps", cx + 48, cy + 26, cw - 460, 70, Loud ? 50 : 46, Loud ? "Montserrat-Black" : look.Display,
                        caps: Loud, shrink: true, page: true, steps: [.. headIn, .. headOut]),
                    Label($"{b}.body", "Body", "Text NEXT to 555-0100 or stop by the Welcome Desk after the service.", cx + 48, cy + 98, cw - 460, 56, 26,
                        look.Body, look.Soft, shrink: true, page: true, steps: [.. bodyIn, .. bodyOut]),
                    Block($"{b}.pill", "Button", cx + cw - 360, cy + (ch - 72) / 2, 312, 72, fill: AccentFill(), radius: Loud || Elegant ? 0 : 36, steps: [.. pillIn, .. pillOut]),
                    Label($"{b}.pilltext", "Button Label", "Text NEXT", cx + cw - 360, cy + (ch - 72) / 2, 312, 72, 26, look.Kicker, look.InkOnAccent,
                        TextHorizontalAlignment.Center, tracking: 3, caps: true, steps: [.. pillTextIn, .. pillTextOut]),
                ],
                AnimationOrder = Ids(cardIn, headIn, bodyIn, pillIn, pillTextIn, headOut, bodyOut, pillTextOut, pillOut, cardOut),
            };
        }

        private Overlay Ticker()
        {
            var b = pack.OverlayId("ticker");
            var plateIn = PlateIn($"{b}.plate.in");
            var plateOut = PlateOut($"{b}.plate.out");
            var tagIn = PopIn($"{b}.tag.in", AnimationTrigger.WithPrevious, 0.1, 0.8);
            var tagOut = PopOut($"{b}.tag.out");
            var tagTextIn = FadeIn($"{b}.tagtext.in", delay: 0.1, duration: 0.4);
            var tagTextOut = FadeOut($"{b}.tagtext.out");
            var lineIn = FadeIn($"{b}.text.in", AnimationTrigger.AfterPrevious, -0.1, 0.4);
            var lineOut = FadeOut($"{b}.text.out", AnimationTrigger.OnDismiss);
            var line = Label($"{b}.text", "Ticker Text",
                "Welcome — service times, upcoming events and announcements scroll here.   •   Next Steps class Sunday 9am   •   Text NEXT to 555-0100",
                320, 992, 1600, 76, 34, look.Body, steps: [.. lineIn, .. lineOut]);
            line.TextStyle!.Scroll = new BlockScroll { Axis = BlockScrollAxis.Left, Speed = 150 };
            return new Overlay
            {
                Id = b, Name = "Ticker",
                Objects =
                [
                    Block($"{b}.plate", "Plate", 0, 992, 1920, 76, fill: Gradient(0, (look.Plate, 0), (look.Plate2, 1)), radius: 0, steps: [.. plateIn, .. plateOut]),
                    line,
                    Block($"{b}.tag", "Tag", 0, 992, 300, 76, fill: AccentFill(), radius: 0, steps: [.. tagIn, .. tagOut]),
                    Label($"{b}.tagtext", "Tag Text", "Announcements", 0, 992, 300, 76, 22, look.Kicker, look.InkOnAccent, TextHorizontalAlignment.Center,
                        tracking: 3, caps: true, steps: [.. tagTextIn, .. tagTextOut]),
                ],
                AnimationOrder = Ids(plateIn, tagIn, tagTextIn, lineIn, lineOut, tagTextOut, tagOut, plateOut),
            };
        }

        // MARK: Side thirds

        private SlideObject Panel(string b, List<AnimationStep> steps) =>
            Block($"{b}.panel", "Panel", 1280, 0, 640, 1080, fill: Elegant || Loud
                ? Gradient(0, (WithAlpha(look.Plate, 0), 0), (WithAlpha(look.Plate, 0.85), 0.35), (look.Plate, 1))
                : Gradient(90, (look.Plate2, 0), (look.Plate, 1)), radius: 0, steps: steps);

        private static VideoPush Push => new() { Zoom = 1.05, Backdrop = true };

        private (List<AnimationStep> In, List<AnimationStep> Out) PanelSteps(string b)
        {
            var panelIn = Step($"{b}.panel.in", AnimationKind.In, StepAnimation.Move, AnimationTrigger.WithPrevious, null, 0.7, AnimationRamp.Out, edge: AnimationEdge.Right);
            var panelOut = Step($"{b}.panel.out", AnimationKind.Out, StepAnimation.Move, AnimationTrigger.AfterPrevious, -0.05, 0.6, AnimationRamp.In, edge: AnimationEdge.Right);
            panelIn.VideoPush = Push;
            panelOut.VideoPush = Push;
            return ([panelIn], [panelOut]);
        }

        private Overlay LyricsSideThird(string b)
        {
            var (panelIn, panelOut) = PanelSteps(b);
            var ruleIn = RuleIn($"{b}.rule.in", delay: -0.35, duration: 0.6);
            var ruleOut = RuleOut($"{b}.rule.out");
            var textIn = TextIn($"{b}.text.in", AnimationTrigger.AfterPrevious, -0.3);
            var textOut = TextOut($"{b}.text.out");
            return new Overlay
            {
                Id = b, Name = "Lyrics (Side Third)",
                Objects =
                [
                    Panel(b, [.. panelIn, .. panelOut]),
                    Block($"{b}.rule", "Rule", 1360, 240, 64, Elegant ? 1.5 : Anthem ? 6 : 4, fill: AccentFill(), radius: 0, steps: [.. ruleIn, .. ruleOut]),
                    Label($"{b}.text", "Lyrics", SampleLyrics, 1360, 270, 480, 600, Loud ? 46 : 44, Loud ? "Montserrat-ExtraBold" : look.Lyric,
                        caps: Loud, lineHeight: Covenant ? 1.26 : 1.2, valign: TextVerticalAlignment.Top, shrink: true, page: true, steps: [.. textIn, .. textOut]),
                ],
                AnimationOrder = Ids(panelIn, ruleIn, textIn, textOut, ruleOut, panelOut),
            };
        }

        private Overlay PointSideThird(string b, bool simple = false)
        {
            var (panelIn, panelOut) = PanelSteps(b);
            var kickIn = FadeIn($"{b}.kicker.in", AnimationTrigger.AfterPrevious, -0.3, 0.5);
            var kickOut = FadeOut($"{b}.kicker.out");
            var textIn = TextIn($"{b}.text.in", AnimationTrigger.WithPrevious, 0.12);
            var textOut = TextOut($"{b}.text.out");
            var text = Label($"{b}.text", "Point", "Faith is not the absence of fear — it is trust that outlasts it.", 1360, 360, 480, 480,
                Loud ? 50 : 48, Loud ? "Montserrat-ExtraBold" : look.Display, caps: Loud, lineHeight: Covenant ? 1.2 : 1.12, valign: TextVerticalAlignment.Top,
                shrink: true, page: true, steps: [.. textIn, .. textOut]);
            if (simple)
            {
                textIn[0].Trigger = AnimationTrigger.AfterPrevious;
                textIn[0].DelaySeconds = -0.3;
                return new Overlay { Id = b, Name = "Point (Side Third)", Objects = [Panel(b, [.. panelIn, .. panelOut]), text], AnimationOrder = Ids(panelIn, textIn, textOut, panelOut) };
            }
            return new Overlay
            {
                Id = b, Name = "Point (Side Third)",
                Objects =
                [
                    Panel(b, [.. panelIn, .. panelOut]),
                    text,
                    Label($"{b}.kicker", "Kicker", "Point 1", 1360, 300, 480, 44, 24, look.Kicker, look.Accent, tracking: look.KickerTracking, caps: true,
                        steps: [.. kickIn, .. kickOut]),
                ],
                AnimationOrder = Ids(panelIn, kickIn, textIn, textOut, kickOut, panelOut),
            };
        }

        private Overlay VerseSideThird(string b)
        {
            var (panelIn, panelOut) = PanelSteps(b);
            var verseIn = TextIn($"{b}.verse.in", AnimationTrigger.AfterPrevious, -0.3);
            var verseOut = TextOut($"{b}.verse.out");
            var ruleIn = RuleIn($"{b}.rule.in", delay: -0.3);
            var ruleOut = RuleOut($"{b}.rule.out");
            var refIn = TextIn($"{b}.ref.in", AnimationTrigger.WithPrevious, 0.1, rise: 12);
            var refOut = FadeOut($"{b}.ref.out");
            return new Overlay
            {
                Id = b, Name = "Verse + Reference (Side Third)",
                Objects =
                [
                    Panel(b, [.. panelIn, .. panelOut]),
                    Label($"{b}.verse", "Verse", "For God so loved the world, that he gave his only Son, that whoever believes in him should not perish but have eternal life.",
                        // House looks: 50 pt in a heavier weight for the room's TV (see the lower third); a long verse pages.
                        1360, 250, 480, 500, pack.IsHouseLook() ? 50 : Serif ? 44 : 38,
                        Serif ? "DMSerifDisplay-Italic" : Covenant ? "Montserrat-SemiBold" : Anthem ? "Montserrat-Bold" : look.Body,
                        lineHeight: Covenant ? 1.24 : 1.2, valign: TextVerticalAlignment.Top,
                        shrink: true, page: true, steps: [.. verseIn, .. verseOut]),
                    Block($"{b}.rule", "Rule", 1360, 776, 64, Elegant ? 1.5 : Anthem ? 6 : 4, fill: AccentFill(), radius: 0, steps: [.. ruleIn, .. ruleOut]),
                    Label($"{b}.ref", "Reference", "John 3:16 (ESV)", 1360, 796, 480, 44, pack.IsHouseLook() ? 26 : 22, look.Kicker, look.Accent, tracking: look.KickerTracking - 4,
                        caps: true, steps: [.. refIn, .. refOut]),
                ],
                AnimationOrder = Ids(panelIn, verseIn, ruleIn, refIn, verseOut, refOut, ruleOut, panelOut),
            };
        }

        private Overlay CallToActionSide(string b)
        {
            var (panelIn, panelOut) = PanelSteps(b);
            var headIn = TextIn($"{b}.head.in", AnimationTrigger.AfterPrevious, -0.3);
            var headOut = TextOut($"{b}.head.out");
            var bodyIn = TextIn($"{b}.body.in", AnimationTrigger.WithPrevious, 0.12, rise: 12);
            var bodyOut = FadeOut($"{b}.body.out");
            var pillIn = PopIn($"{b}.pill.in", delay: -0.3, from: 0.85);
            var pillOut = PopOut($"{b}.pill.out");
            var pillTextIn = FadeIn($"{b}.pilltext.in", delay: 0.1, duration: 0.4);
            var pillTextOut = FadeOut($"{b}.pilltext.out");
            return new Overlay
            {
                Id = b, Name = "Call to Action",
                Objects =
                [
                    Panel(b, [.. panelIn, .. panelOut]),
                    Label($"{b}.head", "Heading", "Next Steps", 1360, 330, 480, 80, Loud ? 58 : 54, Loud ? "Montserrat-Black" : look.Display, caps: Loud,
                        shrink: true, page: true, steps: [.. headIn, .. headOut]),
                    Label($"{b}.body", "Body", "Text NEXT to 555-0100 or stop by the Welcome Desk after the service.", 1360, 430, 480, 180, 30, look.Body, look.Soft,
                        lineHeight: 1.25, valign: TextVerticalAlignment.Top, shrink: true, page: true, steps: [.. bodyIn, .. bodyOut]),
                    Block($"{b}.pill", "Button", 1360, 650, 300, 70, fill: AccentFill(), radius: Loud || Elegant ? 0 : 35, steps: [.. pillIn, .. pillOut]),
                    Label($"{b}.pilltext", "Button Label", "Text NEXT", 1360, 650, 300, 70, 24, look.Kicker, look.InkOnAccent, TextHorizontalAlignment.Center,
                        tracking: 3, caps: true, steps: [.. pillTextIn, .. pillTextOut]),
                ],
                AnimationOrder = Ids(panelIn, headIn, bodyIn, pillIn, pillTextIn, headOut, bodyOut, pillTextOut, pillOut, panelOut),
            };
        }

        // MARK: Camera designs (the house looks)

        /// <summary>
        /// A camera box: a shape whose fill is a live input. It's made with no camera chosen
        /// (the shared format's "a camera, which one not set yet"), so the editor and thumbnails
        /// show the striped camera placeholder until someone picks the church's camera for it in
        /// the theme editor. Every slide made from the design then shows that camera. Nothing
        /// here is new to the shared format: the Mac's picture-in-picture objects are the same.
        /// </summary>
        private SlideObject Camera(string id, double x, double y, double w, double h, double radius = 0, ObjectStroke? stroke = null,
            ObjectShadow? shadow = null, List<AnimationStep>? steps = null)
        {
            var box = Block(id, "Camera", x, y, w, h, radius: radius, stroke: stroke, shadow: shadow, steps: steps);
            box.Fill = new ObjectFill { FillKind = FillKind.Media, CaptureSourceKind = CaptureSourceKind.Camera, CaptureSourceId = "", MediaScaleMode = MediaScaleMode.Fill };
            return box;
        }

        /// <summary>The framed camera's border: a thin gold line for Covenant, a crisp sky-blue one for Anthem.</summary>
        private ObjectStroke CameraBorder => Covenant
            ? new ObjectStroke { ColorHex = WithAlpha(look.Accent, 0.85), Width = 2 }
            : new ObjectStroke { ColorHex = look.Accent, Width = 4 };

        /// <summary>The soft shadow that lifts a framed camera off the background.</summary>
        private static ObjectShadow CameraShadow => new() { ColorHex = "#000000A6", BlurRadius = 48, OffsetX = 0, OffsetY = 18 };

        private double CameraRadius => Covenant ? 20 : 8;

        /// <summary>
        /// The three ways to show a live camera on a slide: framed beside the words, filling one
        /// side with the words on the other, and filling the screen under a lower third. Like the
        /// photo designs, nothing leaves on a click: the picture stays until the next slide.
        /// </summary>
        private List<Slide> MakeCameraDesigns()
        {
            var textFont = Covenant ? "Montserrat-Regular" : "Montserrat-Black";
            var captionFont = look.Kicker;

            // 1. Picture in picture: the camera framed (rounded corners, a soft shadow, a thin
            //    accent border) on the right, the words on the left.
            var p = $"{ThemeId}.cameraPip";
            var (cx, cy, cw, ch) = Covenant ? (1020.0, 300.0, 760.0, 428.0) : (960.0, 250.0, 820.0, 461.0);
            var pipCamIn = PlateIn($"{p}.camera.in");
            var pipTextIn = TextIn($"{p}.text.in", AnimationTrigger.AfterPrevious, -0.4);
            var pipCapIn = FadeIn($"{p}.caption.in", delay: 0.2, duration: 0.6);
            var pipObjects = new List<SlideObject>
            {
                Camera($"{p}.camera", cx, cy, cw, ch, CameraRadius, CameraBorder, CameraShadow, pipCamIn),
                Label($"{p}.text", "Text", "Welcome to the family", Covenant ? 150 : 140, cy, Covenant ? 820 : 780, ch, Covenant ? 64 : 70, textFont,
                    caps: Anthem, tracking: Anthem ? 1 : 0.3, lineHeight: Covenant ? 1.18 : 1.06, shrink: true, shadow: TextShadow(), steps: pipTextIn),
                Label($"{p}.caption", "Caption", "Live from the sanctuary", cx, cy + ch + (Anthem ? 30 : 22), cw, 44, 24, captionFont, look.Accent,
                    tracking: look.KickerTracking - 2, caps: true, shadow: TextShadow(14, 2), steps: pipCapIn),
            };
            var pipOrder = Ids(pipCamIn, pipTextIn, pipCapIn);
            if (Anthem)
            {
                var barIn = RuleIn($"{p}.bar.in", AnimationTrigger.WithPrevious, 0.1, AnimationEdge.Left, 0.45);
                pipObjects.Insert(1, Block($"{p}.bar", "Accent Bar", cx, cy + ch + 14, 200, 8, fill: AccentFill(), radius: 0, steps: barIn));
                pipOrder = Ids(pipCamIn, barIn, pipTextIn, pipCapIn);
            }
            var pip = FullSlide("cameraPip", CameraDesigns[0], pipObjects, pipOrder);

            // 2. Split: the camera fills the left of the screen; the words sit on the right.
            var s = $"{ThemeId}.cameraSplit";
            var splitCamIn = Covenant ? FadeIn($"{s}.camera.in", duration: 1.0) : PlateIn($"{s}.camera.in", edge: AnimationEdge.Left);
            var edgeIn = RuleIn($"{s}.edge.in", AnimationTrigger.AfterPrevious, -0.5, AnimationEdge.Top, Covenant ? 1.0 : 0.5);
            var splitCapIn = TextIn($"{s}.caption.in", AnimationTrigger.AfterPrevious, -0.3, rise: 12);
            var splitTextIn = TextIn($"{s}.text.in", AnimationTrigger.WithPrevious, 0.12);
            var split = FullSlide("cameraSplit", CameraDesigns[1],
            [
                Camera($"{s}.camera", 0, 0, 1000, 1080, steps: splitCamIn),
                Covenant
                    ? Block($"{s}.edge", "Edge", 1000, 140, 1.5, 800, color: look.Accent, radius: 0, steps: edgeIn)
                    : Block($"{s}.edge", "Edge", 1000, 0, 12, 1080, fill: AccentFill(90), radius: 0, steps: edgeIn),
                Label($"{s}.text", "Text", "Welcome to the family", 1090, 300, 700, 560, Covenant ? 60 : 66, textFont, valign: TextVerticalAlignment.Top,
                    caps: Anthem, tracking: Anthem ? 1 : 0.3, lineHeight: Covenant ? 1.2 : 1.06, shrink: true, shadow: TextShadow(18, 3), steps: splitTextIn),
                Label($"{s}.caption", "Caption", "Live from the sanctuary", 1090, 230, 700, 44, 24, captionFont, look.Accent,
                    tracking: look.KickerTracking - 2, caps: true, steps: splitCapIn),
            ], Ids(splitCamIn, edgeIn, splitCapIn, splitTextIn));

            // 3. The camera full screen, a lower third over it (Covenant: words on a soft floor
            //    with a gold hairline; Anthem: a dark plate over a colour bar). On a key feed the
            //    full-screen camera counts as a background, so only the lower third goes out.
            var f = $"{ThemeId}.cameraFull";
            var fullCamIn = FadeIn($"{f}.camera.in", duration: Covenant ? 1.0 : 0.6);
            List<SlideObject> fullObjects;
            List<string> fullOrder;
            if (Covenant)
            {
                var floorIn = FadeIn($"{f}.floor.in", AnimationTrigger.AfterPrevious, -0.4, 1.0);
                var ruleIn = RuleIn($"{f}.rule.in", AnimationTrigger.WithPrevious, 0.2, duration: 0.9);
                var textIn = TextIn($"{f}.text.in", AnimationTrigger.AfterPrevious, -0.6);
                var capIn = TextIn($"{f}.caption.in", AnimationTrigger.WithPrevious, 0.15, rise: 10);
                fullObjects =
                [
                    Camera($"{f}.camera", 0, 0, 1920, 1080, steps: fullCamIn),
                    Block($"{f}.floor", "Floor", 0, 620, 1920, 460, fill: Floor(), radius: 0, steps: floorIn),
                    Block($"{f}.rule", "Hairline", 192, 834, 240, 1.5, color: look.Accent, radius: 0, steps: ruleIn),
                    Label($"{f}.text", "Text", "Pastor Adébáyọ̀ Ọlọ́láolúwa", 192, 846, 1300, 86, 58, "Montserrat-SemiBold", shrink: true, page: true,
                        shadow: TextShadow(20, 3), steps: textIn),
                    Label($"{f}.caption", "Caption", "Senior Pastor", 192, 934, 1300, 44, 24, captionFont, look.Accent, tracking: look.KickerTracking - 2,
                        caps: true, shadow: TextShadow(14, 2), steps: capIn),
                ];
                fullOrder = Ids(fullCamIn, floorIn, ruleIn, textIn, capIn);
            }
            else
            {
                var plateIn = PlateIn($"{f}.plate.in", AnimationTrigger.AfterPrevious, -0.2);
                var barIn = PlateIn($"{f}.bar.in", AnimationTrigger.WithPrevious, 0.12);
                var textIn = TextIn($"{f}.text.in", AnimationTrigger.AfterPrevious, -0.3);
                var capIn = FadeIn($"{f}.caption.in", delay: 0.1, duration: 0.4);
                fullObjects =
                [
                    Camera($"{f}.camera", 0, 0, 1920, 1080, steps: fullCamIn),
                    Block($"{f}.plate", "Plate", 150, 822, 1000, 104, fill: Gradient(0, (look.Plate, 0), (look.Plate2, 1)), radius: 0,
                        shadow: new ObjectShadow { ColorHex = "#00000066", BlurRadius = 28, OffsetX = 0, OffsetY = 10 }, steps: plateIn),
                    Block($"{f}.bar", "Title Bar", 150, 926, 560, 50, fill: AccentFill(), radius: 0, steps: barIn),
                    Label($"{f}.text", "Text", "Pastor Adébáyọ̀ Ọlọ́láolúwa", 186, 822, 940, 104, 50, "Montserrat-Black", caps: true, tracking: 1,
                        shrink: true, page: true, steps: textIn),
                    Label($"{f}.caption", "Caption", "Senior Pastor", 186, 926, 500, 50, 22, "Montserrat-ExtraBold", look.InkOnAccent, tracking: 4,
                        caps: true, steps: capIn),
                ];
                fullOrder = Ids(fullCamIn, plateIn, barIn, textIn, capIn);
            }
            return [pip, split, FullSlide("cameraFull", CameraDesigns[2], fullObjects, fullOrder)];
        }

        /// <summary>
        /// The camera box overlay: a framed camera in the bottom-right corner with a caption, to put
        /// a live picture over whatever slide is up (a reading, the announcements).
        /// </summary>
        private Overlay CameraBox()
        {
            var b = pack.OverlayId(CameraOverlayItem);
            var camIn = Covenant ? FadeIn($"{b}.camera.in", duration: 0.9) : PopIn($"{b}.camera.in", AnimationTrigger.WithPrevious, null, 0.92);
            var camOut = Covenant ? FadeOut($"{b}.camera.out", AnimationTrigger.AfterPrevious, -0.1, 0.6) : PopOut($"{b}.camera.out", AnimationTrigger.AfterPrevious, -0.1);
            var capIn = TextIn($"{b}.caption.in", AnimationTrigger.AfterPrevious, -0.3, rise: 10);
            var capOut = FadeOut($"{b}.caption.out", AnimationTrigger.OnDismiss);
            return new Overlay
            {
                Id = b, Name = "Camera Box",
                Objects =
                [
                    Camera($"{b}.camera", 1220, 520, 600, 338, CameraRadius, CameraBorder, CameraShadow, [.. camIn, .. camOut]),
                    Label($"{b}.caption", "Caption", "Live", 1220, 874, 600, 44, 24, look.Kicker, look.Accent, TextHorizontalAlignment.Right,
                        tracking: look.KickerTracking - 2, caps: true, shadow: TextShadow(14, 2), steps: [.. capIn, .. capOut]),
                ],
                AnimationOrder = Ids(camIn, capIn, capOut, camOut),
            };
        }

        // MARK: Full screen

        private Overlay SearchCard()
        {
            var b = pack.OverlayId("search");
            var fieldIn = Step($"{b}.field.in", AnimationKind.In, StepAnimation.Draw, AnimationTrigger.WithPrevious, null, 1.0, drawStart: 0);
            var fieldOut = Step($"{b}.field.out", AnimationKind.Out, StepAnimation.Scale, AnimationTrigger.AfterPrevious, -0.15, 0.35, AnimationRamp.In, true, fromScale: 0.9);
            fieldIn.VideoPush = new VideoPush { Mode = VideoPushMode.BlurBackground, Zoom = 1.12 };
            fieldOut.VideoPush = new VideoPush { Mode = VideoPushMode.BlurBackground, Zoom = 1.12 };
            var glyphIn = PopIn($"{b}.glyph.in", delay: -0.2);
            var glyphOut = PopOut($"{b}.glyph.out");
            var queryIn = new List<AnimationStep> { Step($"{b}.query.in", AnimationKind.In, StepAnimation.Type, AnimationTrigger.AfterPrevious, -0.1, 1.6, cursor: true) };
            var queryOut = FadeOut($"{b}.query.out", AnimationTrigger.OnClick);
            return new Overlay
            {
                Id = b, Name = "Search",
                Objects =
                [
                    Block($"{b}.field", "Field", 460, 470, 1000, 120, color: WithAlpha(look.Plate, 0.85), radius: Minimal || Broadcast ? 60 : 0,
                        stroke: new ObjectStroke { ColorHex = look.Accent, Width = Elegant ? 1.5 : 2.5 }, steps: [fieldIn, fieldOut]),
                    new SlideObject
                    {
                        Id = $"{b}.glyph", ObjectKind = SlideObjectKind.Shape, Name = "Search Icon", Text = "", X = 506, Y = 502, Width = 56, Height = 56,
                        ShapeKind = ShapeKind.Path, PathData = Icons.Search, Fill = Fill(look.Accent), AnimationSteps = [.. glyphIn, .. glyphOut],
                    },
                    Label($"{b}.query", "Query", "how do I find peace?", 590, 470, 830, 120, 44, look.Body, steps: [.. queryIn, .. queryOut]),
                ],
                AnimationOrder = [fieldIn.Id, .. Ids(glyphIn, queryIn, queryOut, glyphOut), fieldOut.Id],
            };
        }

        private Overlay CinematicBars()
        {
            var b = pack.OverlayId("bars");
            var topIn = Step($"{b}.top.in", AnimationKind.In, StepAnimation.Move, AnimationTrigger.WithPrevious, duration: 3.0, ramp: AnimationRamp.Both, edge: AnimationEdge.Top);
            var bottomIn = Step($"{b}.bottom.in", AnimationKind.In, StepAnimation.Move, AnimationTrigger.WithPrevious, duration: 3.0, ramp: AnimationRamp.Both, edge: AnimationEdge.Bottom);
            var topOut = Step($"{b}.top.out", AnimationKind.Out, StepAnimation.Move, AnimationTrigger.OnDismiss, duration: 2.5, ramp: AnimationRamp.Both, edge: AnimationEdge.Top);
            var bottomOut = Step($"{b}.bottom.out", AnimationKind.Out, StepAnimation.Move, AnimationTrigger.WithPrevious, duration: 2.5, ramp: AnimationRamp.Both, edge: AnimationEdge.Bottom);
            return new Overlay
            {
                Id = b, Name = "Cinematic Bars",
                Objects =
                [
                    Block($"{b}.top", "Top Bar", 0, 0, 1920, 132, color: "#000000FF", radius: 0, steps: [topIn, topOut]),
                    Block($"{b}.bottom", "Bottom Bar", 0, 948, 1920, 132, color: "#000000FF", radius: 0, steps: [bottomIn, bottomOut]),
                ],
                AnimationOrder = [topIn.Id, bottomIn.Id, topOut.Id, bottomOut.Id],
            };
        }
    }
}
