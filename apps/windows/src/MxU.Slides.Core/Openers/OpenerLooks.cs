namespace MxU.Slides.Core.Openers;

/// <summary>A font the app ships (Core/Library/BundledFonts.cs), by the names its file carries.</summary>
public sealed record OpenerFont(string PostScriptName, string Family, string Style);

/// <summary>How a look's words arrive (they leave the same way, onward).</summary>
public enum OpenerEntrance
{
    /// <summary>Each line fades in while rising a little.</summary>
    Rise,

    /// <summary>Each line fades in while settling from slightly too big.</summary>
    Zoom,

    /// <summary>A plain, slow fade.</summary>
    Fade,

    /// <summary>Each line slides in from the left behind an accent bar.</summary>
    Slide,
}

/// <summary>
/// One look: the fonts, the layout and the way the words move. A look is typography only, so
/// every look works over every motion background; each just suggests one
/// (<see cref="Background"/>, <see cref="Palette"/>) to start from. Sizes are fractions of the
/// picture's height, so a look is the same at any size.
/// </summary>
/// <param name="Left">Words are set left, beside an accent bar (otherwise centred).</param>
/// <param name="Caps">Titles are set in capitals.</param>
/// <param name="TitleSize">The title's letter height, as a fraction of the picture's height.</param>
/// <param name="TitleTracking">Extra space between a title's letters, in ems.</param>
/// <param name="Rule">A short thin rule sits under the title (centred looks).</param>
/// <para>
/// <see cref="Style"/> (Phase 19) is the look's motion: kinetic type, camera, light and extras.
/// <see cref="Transition"/> is how its videos start and end when the recipe doesn't say.
/// </para>
public sealed record OpenerLook(string Id, string Name, string Description, OpenerFont TitleFont, OpenerFont TextFont,
    bool Left, bool Caps, double TitleSize, double TitleTracking, bool Rule, OpenerEntrance Entrance, string Background, string Palette)
{
    public OpenerStyle Style { get; init; } = OpenerStyle.Plain;

    public OpenerTransition Transition { get; init; } = OpenerTransition.Fade;
}

/// <summary>The looks "Make an opener…" offers: a few good ones rather than a free-form editor.</summary>
public static class OpenerLooks
{
    /// <summary>
    /// The first five are Phase 13's, with Phase 19's motion added: the same fonts, layout and
    /// colours, so an old recipe still makes the video it was meant to, only better made. The
    /// last two are new.
    /// </summary>
    public static readonly IReadOnlyList<OpenerLook> All =
    [
        new("clean", "Clean", "Montserrat, centred, with a thin rule. Words rise into place one by one; a slow push in.",
            new("Montserrat-SemiBold", "Montserrat", "SemiBold"), new("Montserrat-Regular", "Montserrat", "Regular"),
            Left: false, Caps: false, TitleSize: 0.105, TitleTracking: -0.01, Rule: true, OpenerEntrance.Rise, "gradient-flow", "Midnight")
        {
            Style = new() { Title = TextAnimator.Rise, TitleUnit = TextUnit.Word, Text = TextAnimator.Rise, Push = 0.04, Drift = 0.003, Sweep = true, Particles = ParticleKind.Dust },
        },
        new("bold", "Bold", "Tall Bebas Neue capitals that slam in letter by letter, with a glint and rising embers. Good for countdowns.",
            new("BebasNeue-Regular", "Bebas Neue", "Regular"), new("Montserrat-Bold", "Montserrat", "Bold"),
            Left: false, Caps: true, TitleSize: 0.17, TitleTracking: 0.03, Rule: false, OpenerEntrance.Zoom, "light-rays", "Golden Hour")
        {
            Style = new() { Title = TextAnimator.Settle, TitleUnit = TextUnit.Letter, Text = TextAnimator.Rise, Push = 0.06, Sweep = true, Bloom = 0.35, Particles = ParticleKind.Embers },
        },
        new("serif", "Serif", "DM Serif Display with an italic second line. Words come into focus; soft bokeh drifts behind.",
            new("DMSerifDisplay-Regular", "DM Serif Display", "Regular"), new("DMSerifDisplay-Italic", "DM Serif Display", "Italic"),
            Left: false, Caps: false, TitleSize: 0.12, TitleTracking: 0, Rule: false, OpenerEntrance.Fade, "bokeh", "Rose Gold")
        {
            Style = new() { Title = TextAnimator.Blur, TitleUnit = TextUnit.Word, Text = TextAnimator.Blur, TextUnit = TextUnit.Word, Push = 0.03, Drift = 0.008, Particles = ParticleKind.Bokeh, Bloom = 0.15 },
        },
        new("broadcast", "Broadcast", "Heavy Poppins set left beside an accent bar. Words slide in behind a wipe; a colour tag under the title.",
            new("Poppins-ExtraBold", "Poppins", "ExtraBold"), new("Poppins-Medium", "Poppins", "Medium"),
            Left: true, Caps: false, TitleSize: 0.11, TitleTracking: -0.015, Rule: false, OpenerEntrance.Slide, "waves", "Ocean")
        {
            Style = new() { Title = TextAnimator.Slide, TitleUnit = TextUnit.Word, Text = TextAnimator.Slide, Shape = AccentShape.Block, Drift = 0.002, Sweep = true },
        },
        new("minimal", "Minimal", "Small, widely spaced Poppins capitals that spread out slowly, inside a frame that draws itself.",
            new("Poppins-Medium", "Poppins", "Medium"), new("Poppins-Regular", "Poppins", "Regular"),
            Left: false, Caps: true, TitleSize: 0.066, TitleTracking: 0.32, Rule: true, OpenerEntrance.Fade, "smoke", "Silver")
        {
            Style = new() { Title = TextAnimator.Track, TitleUnit = TextUnit.Letter, Text = TextAnimator.Blur, Shape = AccentShape.Frame, Push = 0.02, Particles = ParticleKind.Dust },
        },
        new("cinematic", "Cinematic", "A film title: cinema bars, wide serif capitals coming into focus, a slow push, a light sweep and fine grain.",
            new("DMSerifDisplay-Regular", "DM Serif Display", "Regular"), new("Montserrat-Regular", "Montserrat", "Regular"),
            Left: false, Caps: true, TitleSize: 0.1, TitleTracking: 0.14, Rule: false, OpenerEntrance.Fade, "smoke", "Golden Hour")
        {
            Style = new()
            {
                Title = TextAnimator.Track, TitleUnit = TextUnit.Letter, Text = TextAnimator.Blur, Push = 0.08, Drift = 0.004, Sweep = true, Bloom = 0.3,
                Letterbox = true, Grain = true, Particles = ParticleKind.Dust, Shape = AccentShape.Wings,
            },
            Transition = OpenerTransition.Push,
        },
        new("vibrant", "Vibrant", "Colourful gradient shapes and bold Poppins that pops in word by word. For announcements and youth.",
            new("Poppins-Black", "Poppins", "Black"), new("Poppins-SemiBold", "Poppins", "SemiBold"),
            Left: true, Caps: false, TitleSize: 0.12, TitleTracking: -0.02, Rule: false, OpenerEntrance.Zoom, "gradient-flow", "Carnival")
        {
            Style = new() { Title = TextAnimator.Pop, TitleUnit = TextUnit.Word, Text = TextAnimator.Slide, Shape = AccentShape.Blobs, Push = 0.03, Drift = 0.006, Particles = ParticleKind.Bokeh },
            Transition = OpenerTransition.Flash,
        },
    ];

    /// <summary>The look with this id, or null (a recipe from a newer version, say).</summary>
    public static OpenerLook? Find(string? id) => All.FirstOrDefault(l => l.Id == id);
}
