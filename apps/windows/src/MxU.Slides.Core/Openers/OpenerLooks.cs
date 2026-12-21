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

    /// <summary>Phase 25: the shelf it sits on in "Make an opener…".</summary>
    public LookGroup Group { get; init; } = LookGroup.Everyday;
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
            Group = LookGroup.Everyday,
        },
        new("bold", "Bold", "Tall Bebas Neue capitals that slam in letter by letter, with a glint and rising embers. Good for countdowns.",
            new("BebasNeue-Regular", "Bebas Neue", "Regular"), new("Montserrat-Bold", "Montserrat", "Bold"),
            Left: false, Caps: true, TitleSize: 0.17, TitleTracking: 0.03, Rule: false, OpenerEntrance.Zoom, "light-rays", "Golden Hour")
        {
            Style = new() { Title = TextAnimator.Settle, TitleUnit = TextUnit.Letter, Text = TextAnimator.Rise, Push = 0.06, Sweep = true, Bloom = 0.35, Particles = ParticleKind.Embers },
            Group = LookGroup.Youth,
        },
        new("serif", "Serif", "DM Serif Display with an italic second line. Words come into focus; soft bokeh drifts behind.",
            new("DMSerifDisplay-Regular", "DM Serif Display", "Regular"), new("DMSerifDisplay-Italic", "DM Serif Display", "Italic"),
            Left: false, Caps: false, TitleSize: 0.12, TitleTracking: 0, Rule: false, OpenerEntrance.Fade, "bokeh", "Rose Gold")
        {
            Style = new() { Title = TextAnimator.Blur, TitleUnit = TextUnit.Word, Text = TextAnimator.Blur, TextUnit = TextUnit.Word, Push = 0.03, Drift = 0.008, Particles = ParticleKind.Bokeh, Bloom = 0.15 },
            Group = LookGroup.Worship,
        },
        new("broadcast", "Broadcast", "Heavy Poppins set left beside an accent bar. Words slide in behind a wipe; a colour tag under the title.",
            new("Poppins-ExtraBold", "Poppins", "ExtraBold"), new("Poppins-Medium", "Poppins", "Medium"),
            Left: true, Caps: false, TitleSize: 0.11, TitleTracking: -0.015, Rule: false, OpenerEntrance.Slide, "waves", "Ocean")
        {
            Style = new() { Title = TextAnimator.Slide, TitleUnit = TextUnit.Word, Text = TextAnimator.Slide, Shape = AccentShape.Block, Drift = 0.002, Sweep = true },
            Group = LookGroup.Everyday,
        },
        new("minimal", "Minimal", "Small, widely spaced Poppins capitals that spread out slowly, inside a frame that draws itself.",
            new("Poppins-Medium", "Poppins", "Medium"), new("Poppins-Regular", "Poppins", "Regular"),
            Left: false, Caps: true, TitleSize: 0.066, TitleTracking: 0.32, Rule: true, OpenerEntrance.Fade, "smoke", "Silver")
        {
            Style = new() { Title = TextAnimator.Track, TitleUnit = TextUnit.Letter, Text = TextAnimator.Blur, Shape = AccentShape.Frame, Push = 0.02, Particles = ParticleKind.Dust },
            Group = LookGroup.Solemn,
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
            Group = LookGroup.Word,
        },
        new("vibrant", "Vibrant", "Colourful gradient shapes and bold Poppins that pops in word by word. For announcements and youth.",
            new("Poppins-Black", "Poppins", "Black"), new("Poppins-SemiBold", "Poppins", "SemiBold"),
            Left: true, Caps: false, TitleSize: 0.12, TitleTracking: -0.02, Rule: false, OpenerEntrance.Zoom, "gradient-flow", "Carnival")
        {
            Style = new() { Title = TextAnimator.Pop, TitleUnit = TextUnit.Word, Text = TextAnimator.Slide, Shape = AccentShape.Blobs, Push = 0.03, Drift = 0.006, Particles = ParticleKind.Bokeh },
            Transition = OpenerTransition.Flash,
            Group = LookGroup.Celebrations,
        },

        // Phase 25: the title collection. Each is built round a set piece (TitleScene) drawn by
        // OpenerRenderer.Scenes.cs. Every typed word in a font without Yoruba's under-dotted
        // letters falls back to one that has them (Montserrat, or Cambria for a serif).
        new("glass", "Glass", "A frosted glass panel glides in and softens the light behind it; crisp words sit on the glass.",
            Montserrat("SemiBold"), Montserrat("Regular"),
            Left: false, Caps: false, TitleSize: 0.1, TitleTracking: -0.01, Rule: false, OpenerEntrance.Rise, "gradient-flow", "Dawn")
        {
            Style = new() { Scene = TitleScene.Glass, Delay = 0.45, Title = TextAnimator.Rise, TitleUnit = TextUnit.Word, Text = TextAnimator.Rise, Push = 0.03, Drift = 0.004 },
            Transition = OpenerTransition.Push,
            Group = LookGroup.Everyday,
        },
        new("heritage", "Heritage", "Fine indigo lines in the spirit of Adire cloth draw themselves across the picture, round strong white capitals.",
            Montserrat("ExtraBold"), Montserrat("Regular"),
            Left: false, Caps: true, TitleSize: 0.1, TitleTracking: 0.06, Rule: false, OpenerEntrance.Rise, "smoke", "Indigo")
        {
            Style = new() { Scene = TitleScene.Heritage, Delay = 0.3, Title = TextAnimator.Rise, TitleUnit = TextUnit.Letter, Text = TextAnimator.Wipe, Push = 0.03, Drift = 0.003 },
            Group = LookGroup.Everyday,
        },
        new("lightleak", "Light Leak", "Warm film light washes across the screen and uncovers a serif title as it passes. Grain, dust, a slow push.",
            new("DMSerifDisplay-Regular", "DM Serif Display", "Regular"), Montserrat("Regular"),
            Left: false, Caps: false, TitleSize: 0.13, TitleTracking: -0.005, Rule: false, OpenerEntrance.Fade, "film-wash", "Golden Hour")
        {
            Style = new() { Scene = TitleScene.LightLeak, Delay = 0.35, Title = TextAnimator.Reveal, TitleUnit = TextUnit.Line, Text = TextAnimator.Reveal, Push = 0.05, Drift = 0.003, Grain = true, Particles = ParticleKind.Dust, Bloom = 0.12 },
            Group = LookGroup.Worship,
        },
        new("aurora", "Aurora", "Slow ribbons of colour sway behind airy, widely spaced words that come into focus. Unhurried, for worship.",
            Montserrat("Regular"), Montserrat("Regular"),
            Left: false, Caps: false, TitleSize: 0.105, TitleTracking: 0.04, Rule: false, OpenerEntrance.Fade, "starfield", "Northern Lights")
        {
            Style = new() { Scene = TitleScene.Aurora, Delay = 0.6, Title = TextAnimator.Blur, TitleUnit = TextUnit.Word, Text = TextAnimator.Blur, Push = 0.035, Drift = 0.004, Bloom = 0.18 },
            Group = LookGroup.Worship,
        },
        new("halo", "Halo", "A ring of light draws itself round a serif title, then breathes gently while it holds.",
            new("DMSerifDisplay-Regular", "DM Serif Display", "Regular"), Montserrat("Regular"),
            Left: false, Caps: false, TitleSize: 0.115, TitleTracking: 0, Rule: false, OpenerEntrance.Fade, "light-rays", "Easter")
        {
            Style = new() { Scene = TitleScene.Halo, Delay = 0.7, Title = TextAnimator.Blur, TitleUnit = TextUnit.Word, Text = TextAnimator.Rise, Push = 0.03, Bloom = 0.22, Particles = ParticleKind.Dust },
            Group = LookGroup.Seasons,
        },
        new("editorial", "Editorial", "A magazine page: a huge initial, fine rules, small capitals and a serif title set off-centre.",
            new("DMSerifDisplay-Regular", "DM Serif Display", "Regular"), Montserrat("SemiBold"),
            Left: true, Caps: false, TitleSize: 0.125, TitleTracking: -0.01, Rule: false, OpenerEntrance.Rise, "smoke", "Silver")
        {
            Style = new() { Scene = TitleScene.Editorial, Delay = 0.5, Title = TextAnimator.Rise, TitleUnit = TextUnit.Word, Text = TextAnimator.Wipe, Push = 0.025, Drift = 0.002 },
            Group = LookGroup.Word,
        },
        new("monolith", "Monolith", "Two tall dark slabs part like doors, light spilling through, to reveal wide capitals. They stay as pillars.",
            Montserrat("ExtraBold"), Montserrat("Regular"),
            Left: false, Caps: true, TitleSize: 0.095, TitleTracking: 0.14, Rule: false, OpenerEntrance.Fade, "smoke", "Ember")
        {
            Style = new() { Scene = TitleScene.Monolith, Delay = 0.8, Title = TextAnimator.Track, TitleUnit = TextUnit.Letter, Text = TextAnimator.Blur, Push = 0.04, Bloom = 0.15, Grain = true },
            Group = LookGroup.Word,
        },
        new("stack", "Kinetic Stack", "The words lock into a tight, justified block, each row a different weight, shooting in from alternate sides.",
            Montserrat("Black"), Montserrat("Regular"),
            Left: false, Caps: true, TitleSize: 0.15, TitleTracking: 0, Rule: false, OpenerEntrance.Slide, "geometric", "Midnight")
        {
            Style = new() { Scene = TitleScene.Stack, Title = TextAnimator.Shutter, TitleUnit = TextUnit.Line, Text = TextAnimator.Shutter, Push = 0.035, Drift = 0.002 },
            Transition = OpenerTransition.Push,
            Group = LookGroup.Word,
        },
        new("ink", "Ink", "The title is written as a fine stroke, then filled like wet ink; a flourish signs the church's name beneath.",
            new("DMSerifDisplay-Italic", "DM Serif Display", "Italic"), Montserrat("Regular"),
            Left: false, Caps: false, TitleSize: 0.15, TitleTracking: 0, Rule: false, OpenerEntrance.Fade, "smoke", "Rose Gold")
        {
            Style = new() { Scene = TitleScene.Ink, Delay = 0.2, Title = TextAnimator.Trace, TitleUnit = TextUnit.Line, Text = TextAnimator.Reveal, Push = 0.03, Drift = 0.002, Grain = true },
            Group = LookGroup.Word,
        },
        new("royal", "Royal", "Gold-foil serif capitals in a fine ornamental frame, a sheen sweeping across. For the big Sundays.",
            new("DMSerifDisplay-Regular", "DM Serif Display", "Regular"), Montserrat("Regular"),
            Left: false, Caps: true, TitleSize: 0.105, TitleTracking: 0.08, Rule: false, OpenerEntrance.Fade, "liquid", "Royal")
        {
            Style = new() { Scene = TitleScene.Royal, Delay = 0.5, Title = TextAnimator.Track, TitleUnit = TextUnit.Letter, Text = TextAnimator.Blur, Push = 0.03, Drift = 0.002, Ink = TitleInk.Gold, Particles = ParticleKind.Dust, Sweep = true, Bloom = 0.1 },
            Group = LookGroup.Celebrations,
        },
        new("celebration", "Celebration", "Heavy words land with a burst of light and a shower of confetti. For anniversaries, thanksgiving and birthdays.",
            Montserrat("Black"), Montserrat("Bold"),
            Left: false, Caps: false, TitleSize: 0.14, TitleTracking: -0.02, Rule: false, OpenerEntrance.Zoom, "gradient-flow", "Carnival")
        {
            Style = new() { Scene = TitleScene.Celebration, Delay = 0.25, Title = TextAnimator.Settle, TitleUnit = TextUnit.Word, Text = TextAnimator.Rise, Push = 0.03, Drift = 0.004, Bloom = 0.25 },
            Transition = OpenerTransition.Push,
            Group = LookGroup.Celebrations,
        },
        new("constellation", "Constellation", "Points of light gather on the title's outline and join up, then the title glows into being. For Advent and evenings.",
            Montserrat("SemiBold"), Montserrat("Regular"),
            Left: false, Caps: true, TitleSize: 0.105, TitleTracking: 0.12, Rule: false, OpenerEntrance.Fade, "starfield", "Advent")
        {
            Style = new() { Scene = TitleScene.Constellation, Delay = 1.5, Title = TextAnimator.Blur, TitleUnit = TextUnit.Line, Text = TextAnimator.Blur, Push = 0.03, Drift = 0.003, Bloom = 0.3 },
            Group = LookGroup.Seasons,
        },
        new("neon", "Neon Line", "A bright line traces every letter, then the tubes flicker on and hum. For youth nights and evenings.",
            Montserrat("Regular"), Montserrat("SemiBold"),
            Left: false, Caps: true, TitleSize: 0.13, TitleTracking: 0.06, Rule: false, OpenerEntrance.Fade, "smoke", "Neon")
        {
            Style = new() { Scene = TitleScene.Neon, Delay = 0.2, Title = TextAnimator.Trace, TitleUnit = TextUnit.Line, Text = TextAnimator.Blur, Push = 0.025, Drift = 0.003 },
            Group = LookGroup.Youth,
        },
        new("paper", "Paper", "Layers of cut paper slide up with soft shadows and a little depth; bold words sit on a paper card. Friendly, for children and families.",
            Montserrat("ExtraBold"), Montserrat("SemiBold"),
            Left: false, Caps: false, TitleSize: 0.105, TitleTracking: -0.015, Rule: false, OpenerEntrance.Zoom, "gradient-flow", "Easter Morning")
        {
            Style = new() { Scene = TitleScene.Paper, Delay = 0.55, Title = TextAnimator.Pop, TitleUnit = TextUnit.Word, Text = TextAnimator.Rise, Drift = 0.004, Ink = TitleInk.Deep },
            Group = LookGroup.Youth,
        },
        new("vigil", "Vigil", "A single warm light glows and breathes beneath quiet serif words. Restrained: for prayer, Good Friday and remembering a life.",
            new("DMSerifDisplay-Regular", "DM Serif Display", "Regular"), Montserrat("Regular"),
            Left: false, Caps: false, TitleSize: 0.1, TitleTracking: 0.01, Rule: true, OpenerEntrance.Fade, "smoke", "Silver")
        {
            Style = new() { Scene = TitleScene.Vigil, Delay = 0.6, Title = TextAnimator.Blur, TitleUnit = TextUnit.Line, Text = TextAnimator.Blur, Push = 0.02, Drift = 0.002, Particles = ParticleKind.Dust },
            Group = LookGroup.Solemn,
        },
    ];

    /// <summary>A bundled Montserrat weight: the one family the app ships with every Yoruba letter.</summary>
    private static OpenerFont Montserrat(string style) => new($"Montserrat-{style}", "Montserrat", style);

    /// <summary>The shelves of the gallery, in order, each with its looks.</summary>
    public static IEnumerable<(LookGroup Group, IReadOnlyList<OpenerLook> Looks)> Shelves() =>
        Enum.GetValues<LookGroup>().Select(g => (g, (IReadOnlyList<OpenerLook>)All.Where(l => l.Group == g).ToList())).Where(s => s.Item2.Count > 0);

    /// <summary>The look with this id, or null (a recipe from a newer version, say).</summary>
    public static OpenerLook? Find(string? id) => All.FirstOrDefault(l => l.Id == id);
}
