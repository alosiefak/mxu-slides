using MxU.Slides.Core.Animation;
using MxU.Slides.Core.Model;

namespace MxU.Slides.Core.Library;

// The gallery's two house looks (Phase 16), matching the Covenant and Anthem themes, one design
// for every category the gallery has.
//
// Covenant: ivory words straight on the picture over a warm, soft floor; muted gold hairlines and
// small capitals; everything arrives slowly (long fades, a short drift), nothing snaps.
// Anthem: dark plates that wipe on crisply, sky-to-violet colour bars, Montserrat Black capitals
// whose words lift in one after another.
//
// Every word someone types is in Montserrat, the only bundled family with Yoruba's under-dotted
// letters (ẹ ọ ṣ); Bebas Neue is used only for digits (a countdown, a date). The full-screen
// titles shade a band behind their words instead of the whole picture, so a key feed's camera
// isn't dimmed all over.
public static partial class LowerThirdGallery
{
    private static IEnumerable<LowerThirdTemplate> HouseTemplates() =>
    [
        T("speaker.covenant", "Speaker", "Speaker", LowerThirdStyle.Covenant,
            "An ivory name over a gold hairline, the role in small gold capitals.", House.SpeakerCovenant),
        T("speaker.anthem", "Speaker", "Speaker", LowerThirdStyle.Anthem,
            "A dark name plate over a sky-to-violet title bar; the name rises out of it.", House.SpeakerAnthem),
        T("scripture.covenant", "Scripture", "Scripture", LowerThirdStyle.Covenant,
            "The verse centred on a soft floor, its reference under a gold hairline.", House.ScriptureCovenant),
        T("scripture.anthem", "Scripture", "Scripture", LowerThirdStyle.Anthem,
            "The verse on a wide dark plate with its reference on a colour tag.", House.ScriptureAnthem),
        T("point.covenant", "Sermon Point", "Sermon Point", LowerThirdStyle.Covenant,
            "A gold kicker and the point, settling in slowly.", House.PointCovenant),
        T("point.anthem", "Sermon Point", "Sermon Point", LowerThirdStyle.Anthem,
            "A colour tag and the point in capitals, word by word.", House.PointAnthem),
        T("credits.covenant", "Song Credits", "Song Credits", LowerThirdStyle.Covenant,
            "Title and writers centred, the CCLI numbers in gold beneath.", House.CreditsCovenant),
        T("credits.anthem", "Song Credits", "Song Credits", LowerThirdStyle.Anthem,
            "Title, writers and CCLI numbers on a plate with a colour edge.", House.CreditsAnthem),
        T("social.covenant", "Social Handle", "Social", LowerThirdStyle.Covenant,
            "\"Follow along\", your handle and three small gold icons.", House.SocialCovenant),
        T("social.anthem", "Social Handle", "Social", LowerThirdStyle.Anthem,
            "A colour block with a heart, your handle in bold beside it.", House.SocialAnthem),
        T("giving.covenant", "Giving", "Giving", LowerThirdStyle.Covenant,
            "How to give, quietly, with the web address beneath.", House.GivingCovenant),
        T("giving.anthem", "Giving", "Giving", LowerThirdStyle.Anthem,
            "GIVE ONLINE in capitals with a bright web-address button.", House.GivingAnthem),
        T("announcement.covenant", "Announcement", "Announcement", LowerThirdStyle.Covenant,
            "A kicker, the headline and the details, over a hairline.", House.AnnouncementCovenant),
        T("announcement.anthem", "Event", "Announcement", LowerThirdStyle.Anthem,
            "A colour date block beside the event's name, time and place.", House.AnnouncementAnthem),
        T("prayer.covenant", "Prayer", "Prayer", LowerThirdStyle.Covenant,
            "\"Let us pray\", each word coming slowly into focus.", House.PrayerCovenant),
        T("prayer.anthem", "Prayer", "Prayer", LowerThirdStyle.Anthem,
            "LET US PRAY in wide capitals over a short colour bar.", House.PrayerAnthem),
        T("celebration.covenant", "Celebration", "Celebration", LowerThirdStyle.Covenant,
            "A name in ivory between two gold sparkles, warm light passing over it.", House.CelebrationCovenant),
        T("celebration.anthem", "Celebration", "Celebration", LowerThirdStyle.Anthem,
            "Congratulations on a plate with a colour bar and a sparkle.", House.CelebrationAnthem),
        T("welcome.covenant", "Welcome Title", "Welcome", LowerThirdStyle.Covenant,
            "WELCOME in wide-spaced capitals across the middle of the screen.", House.WelcomeCovenant),
        T("welcome.anthem", "Welcome Title", "Welcome", LowerThirdStyle.Anthem,
            "WELCOME HOME in huge capitals, word by word, over a colour bar.", House.WelcomeAnthem),
        T("live.covenant", "LIVE Tag", "Live", LowerThirdStyle.Covenant,
            "A quiet dark tag with a gold edge and a red dot.", House.LiveCovenant),
        T("live.anthem", "LIVE Tag", "Live", LowerThirdStyle.Anthem,
            "A sky-to-violet LIVE pill with a pulsing dot.", House.LiveAnthem),
        T("soon.covenant", "Starting Soon", "Starting Soon", LowerThirdStyle.Covenant,
            "\"We're starting soon\" and the minutes left, along the bottom.", House.SoonCovenant),
        T("soon.anthem", "Starting Soon Title", "Starting Soon", LowerThirdStyle.Anthem,
            "STARTING SOON across the screen with the countdown beneath.", House.SoonAnthem),
        T("countdown.covenant", "Countdown", "Countdown", LowerThirdStyle.Covenant,
            "Big ivory digits in the middle of the screen, a gold line beneath.", House.CountdownCovenant),
        T("countdown.anthem", "Countdown Corner", "Countdown", LowerThirdStyle.Anthem,
            "A small dark card in the corner with a colour bar: SERVICE STARTS IN 04:59.", House.CountdownAnthem),
    ];

    /// <summary>The house looks' colours.</summary>
    private static class HouseInk
    {
        public const string Ivory = "#FBF5EAFF";
        public const string IvorySoft = "#FBF5EAC2";
        public const string Gold = "#CDAE72FF";
        public const string WarmGlow = "#F3DDB0FF";

        public const string Sky = "#3DB8FFFF";
        public const string Violet = "#7C6CFFFF";
        public const string OnAccent = "#06121CFF";
        public const string Plate = "#07090EF2";
        public const string Plate2 = "#121725F2";
    }

    private static class House
    {
        private const string Regular = "Montserrat-Regular";
        private const string SemiBold = "Montserrat-SemiBold";
        private const string Bold = "Montserrat-Bold";
        private const string ExtraBold = "Montserrat-ExtraBold";
        private const string Black = "Montserrat-Black";

        // MARK: Shared pieces

        /// <summary>Covenant's floor: a warm near-black that rises softly from the bottom of the screen.</summary>
        private static SlideObject WarmFloor(Composer c, string part, double top = 640, double strength = 0.85) =>
            c.Box(part, 0, top, 1920, 1080 - top, Composer.Gradient(90, ("#0F0B0700", 0), (Alpha("#0F0B07", strength * 0.6), 0.5), (Alpha("#0F0B07", strength), 1)),
                name: "Shadow");

        /// <summary>A soft band behind a full-screen title: darkest at its middle, clear at its top and bottom (never the whole canvas).</summary>
        private static SlideObject Band(Composer c, string part, double top, double height, string rgb = "#0A0806", double strength = 0.55) =>
            c.Box(part, 0, top, 1920, height, Composer.Gradient(90, (rgb + "00", 0), (Alpha(rgb, strength), 0.35), (Alpha(rgb, strength), 0.65), (rgb + "00", 1)), name: "Shade");

        private static ObjectFill Bar(double angle = 0) => Composer.Gradient(angle, (HouseInk.Sky, 0), (HouseInk.Violet, 1));

        private static ObjectFill DarkPlate => Composer.Gradient(0, (HouseInk.Plate, 0), (HouseInk.Plate2, 1));

        private static ObjectShadow PlateShadow => new() { ColorHex = "#00000073", BlurRadius = 30, OffsetX = 0, OffsetY = 10 };

        private static string Alpha(string rgb, double alpha) => rgb + ((int)Math.Round(Math.Clamp(alpha, 0, 1) * 255)).ToString("X2");

        // Covenant's motion: plates fade in over most of a second, words drift up a little while fading.
        private static AnimationStep Settle(double dy = 12, double duration = 1.0, AnimationTrigger trigger = AnimationTrigger.AfterPrevious, double? delay = -0.5) =>
            In.Rise(dy, duration, trigger, delay);

        // Anthem's: plates wipe on with a hard edge, words lift quickly.
        private static AnimationStep WipeOn(AnimationEdge edge = AnimationEdge.Left, double duration = 0.45, AnimationTrigger trigger = AnimationTrigger.WithPrevious, double? delay = null) =>
            In.Wipe(edge, 0, duration, trigger, delay);

        private static AnimationStep WipeOff(AnimationEdge edge = AnimationEdge.Right, double duration = 0.35, AnimationTrigger trigger = AnimationTrigger.AfterPrevious, double? delay = -0.15) =>
            Out.Wipe(edge, 0, duration, trigger, delay);

        // MARK: Speaker

        public static void SpeakerCovenant(Composer c)
        {
            c.Add(WarmFloor(c, "floor", 640), [In.Fade(0.9)], [Out.Fade(0.7, AnimationTrigger.AfterPrevious, -0.2)]);
            c.Add(c.Box("rule", 192, 846, 240, 1.5, Composer.Solid(HouseInk.Gold)), [In.Wipe(AnimationEdge.Left, 0, 0.9, AnimationTrigger.WithPrevious, 0.2)],
                [Out.Wipe(AnimationEdge.Left, 0, 0.4)]);
            c.Add(c.Text("name", "Name", "Pastor Ade Johnson", 192, 856, 1300, 82, 60, SemiBold, HouseInk.Ivory, shadow: true),
                [Settle(14, 1.1, AnimationTrigger.AfterPrevious, -0.6)], [Out.Fade(0.5)]);
            c.Add(c.Text("title", "Title", "Lead Pastor", 192, 940, 1300, 36, 21, SemiBold, HouseInk.Gold, caps: true, tracking: 8, shadow: true),
                [Settle(10, 0.9, AnimationTrigger.WithPrevious, 0.25)], [Out.Fade(0.4)]);
        }

        public static void SpeakerAnthem(Composer c)
        {
            c.Add(c.Box("plate", 150, 822, 880, 104, DarkPlate, shadow: PlateShadow), [WipeOn()], [WipeOff()]);
            c.Add(c.Box("bar", 150, 926, 560, 50, Bar()), [WipeOn(delay: 0.12)], [Out.Wipe(AnimationEdge.Right, 0, 0.3)]);
            c.Add(c.Matte("mask.name", 150, 822, 880, 104));
            c.Add(c.Text("name", "Name", "Pastor Ade Johnson", 186, 822, 820, 104, 52, Black, caps: true, tracking: 1, maskedBy: "mask.name"),
                [In.Rise(104, 0.55, AnimationTrigger.AfterPrevious, -0.25, fade: false)], [Out.Sink(-104, 0.35)]);
            c.Add(c.Text("title", "Title", "Lead Pastor", 186, 926, 500, 50, 21, ExtraBold, HouseInk.OnAccent, caps: true, tracking: 4),
                [In.Slide(-24, 0.45, AnimationTrigger.WithPrevious, 0.12)], [Out.Fade(0.25)]);
        }

        // MARK: Scripture

        public static void ScriptureCovenant(Composer c)
        {
            c.Add(WarmFloor(c, "floor", 540, 0.9), [In.Fade(1.0)], [Out.Fade(0.7, AnimationTrigger.AfterPrevious, -0.2)]);
            c.Add(c.Text("verse", "Verse", "Come to me, all who labor and are heavy laden, and I will give you rest.", 260, 760, 1400, 160, 42, Regular,
                    HouseInk.Ivory, TextHorizontalAlignment.Center, TextVerticalAlignment.Bottom, tracking: 0.3, lineHeight: 1.2, page: true, shadow: true),
                [Settle(12, 1.3, AnimationTrigger.AfterPrevious, -0.6)], [Out.Fade(0.6)]);
            c.Add(c.Box("rule", 930, 938, 60, 1.5, Composer.Solid(HouseInk.Gold)), [In.Wipe(AnimationEdge.Right, 0, 0.8, AnimationTrigger.AfterPrevious, -0.6)],
                [Out.Wipe(AnimationEdge.Left, 0, 0.3)]);
            c.Add(c.Text("ref", "Reference", "Matthew 11:28", 260, 950, 1400, 34, 20, SemiBold, HouseInk.Gold, TextHorizontalAlignment.Center,
                    caps: true, tracking: 8, shadow: true),
                [Settle(8, 0.9, AnimationTrigger.WithPrevious, 0.1)], [Out.Fade(0.4)]);
        }

        public static void ScriptureAnthem(Composer c)
        {
            c.Add(c.Box("plate", 150, 772, 1620, 198, DarkPlate, shadow: PlateShadow), [WipeOn(duration: 0.5)], [WipeOff()]);
            c.Add(c.Box("bar", 150, 772, 12, 198, Bar(90)), [WipeOn(AnimationEdge.Top, 0.35, AnimationTrigger.WithPrevious, 0.1)], [Out.Wipe(AnimationEdge.Top, 0, 0.3)]);
            c.Add(c.Text("verse", "Verse", "Come to me, all who labor and are heavy laden, and I will give you rest.", 200, 792, 1540, 112, 36, Bold,
                    lineHeight: 1.14, valign: TextVerticalAlignment.Top, page: true),
                [In.Rise(22, 0.6, AnimationTrigger.AfterPrevious, -0.25)], [Out.Fade(0.3)]);
            c.Add(c.Box("tag", 1440, 912, 330, 58, Bar()), [WipeOn(AnimationEdge.Right, 0.35, AnimationTrigger.AfterPrevious, -0.3)], [Out.Wipe(AnimationEdge.Right, 0, 0.3)]);
            c.Add(c.Text("ref", "Reference", "Matthew 11:28", 1440, 912, 330, 58, 21, ExtraBold, HouseInk.OnAccent, TextHorizontalAlignment.Center, caps: true, tracking: 2),
                [In.Fade(0.3, AnimationTrigger.WithPrevious, 0.15)], [Out.Fade(0.2)]);
        }

        // MARK: Sermon point

        public static void PointCovenant(Composer c)
        {
            c.Add(WarmFloor(c, "floor", 640), [In.Fade(0.9)], [Out.Fade(0.7, AnimationTrigger.AfterPrevious, -0.2)]);
            c.Add(c.Text("kicker", "Kicker", "Point 1", 192, 800, 800, 32, 20, SemiBold, HouseInk.Gold, caps: true, tracking: 9, shrink: false, shadow: true),
                [Settle(8, 0.9, AnimationTrigger.WithPrevious, 0.2)], [Out.Fade(0.4)]);
            c.Add(c.Box("rule", 192, 840, 64, 1.5, Composer.Solid(HouseInk.Gold)), [In.Wipe(AnimationEdge.Left, 0, 0.7, AnimationTrigger.WithPrevious, 0.3)],
                [Out.Wipe(AnimationEdge.Left, 0, 0.3)]);
            c.Add(c.Text("point", "Point", "Faith is trust that outlasts fear", 192, 852, 1536, 128, 50, SemiBold, HouseInk.Ivory, lineHeight: 1.16, page: true, shadow: true),
                [Settle(14, 1.2, AnimationTrigger.AfterPrevious, -0.6)], [Out.Fade(0.5)]);
        }

        public static void PointAnthem(Composer c)
        {
            c.Add(c.Box("plate", 150, 812, 1620, 158, Composer.Gradient(0, (HouseInk.Plate, 0), ("#121725E6", 0.7), ("#12172500", 1))),
                [WipeOn(duration: 0.55)], [WipeOff()]);
            c.Add(c.Box("tag", 150, 768, 196, 44, Bar()), [WipeOn(delay: 0.15, duration: 0.35)], [Out.Wipe(AnimationEdge.Left, 0, 0.3)]);
            c.Add(c.Text("kicker", "Kicker", "Point 1", 150, 768, 196, 44, 18, ExtraBold, HouseInk.OnAccent, TextHorizontalAlignment.Center, caps: true, tracking: 4, shrink: false),
                [In.Fade(0.3, AnimationTrigger.AfterPrevious, -0.1)], [Out.Fade(0.2)]);
            c.AddKinetic(c.Text("point", "Point", "Faith is trust that outlasts fear", 192, 826, 1540, 132, 48, Black, caps: true, tracking: 0.5, lineHeight: 1.08, page: true),
                KineticSplit.Words, 0.07, [In.Rise(30, 0.5, AnimationTrigger.AfterPrevious, -0.2)], [Out.Fade(0.3)]);
        }

        // MARK: Song credits (the field names are the ones FillCredits fills from a song)

        public static void CreditsCovenant(Composer c)
        {
            c.Add(WarmFloor(c, "floor", 700, 0.8), [In.Fade(0.9)], [Out.Fade(0.6, AnimationTrigger.AfterPrevious, -0.2)]);
            c.Add(c.Text("song", "Song Title", "Amazing Grace (My Chains Are Gone)", 260, 846, 1400, 50, 34, SemiBold, HouseInk.Ivory, TextHorizontalAlignment.Center, shadow: true),
                [Settle(10, 1.0, AnimationTrigger.AfterPrevious, -0.5)], [Out.Fade(0.4)]);
            c.Add(c.Text("writers", "Writers", "John Newton · Chris Tomlin · Louie Giglio", 260, 898, 1400, 30, 19, Regular, HouseInk.IvorySoft,
                    TextHorizontalAlignment.Center, tracking: 1.5, shadow: true),
                [Settle(8, 0.9, AnimationTrigger.WithPrevious, 0.15)], [Out.Fade(0.4)]);
            c.Add(c.Text("ccli", "CCLI Song", "CCLI Song # 4768151", 540, 942, 396, 26, 15, SemiBold, HouseInk.Gold, TextHorizontalAlignment.Right,
                    caps: true, tracking: 3, shadow: true),
                [In.Fade(0.6, AnimationTrigger.WithPrevious, 0.2)], [Out.Fade(0.3)]);
            c.Add(c.Box("dot", 957, 952, 6, 6, Composer.Solid(HouseInk.Gold), ellipse: true), [In.Fade(0.6, AnimationTrigger.WithPrevious, 0.05)], [Out.Fade(0.3)]);
            c.Add(c.Text("licence", "CCLI Licence", "CCLI License # 11223344", 984, 942, 396, 26, 15, SemiBold, HouseInk.Gold, caps: true, tracking: 3, shadow: true),
                [In.Fade(0.6, AnimationTrigger.WithPrevious, 0.05)], [Out.Fade(0.3)]);
        }

        public static void CreditsAnthem(Composer c)
        {
            c.Add(c.Box("plate", 150, 832, 880, 138, DarkPlate, shadow: PlateShadow), [WipeOn()], [WipeOff()]);
            c.Add(c.Box("edge", 150, 832, 10, 138, Bar(90)), [WipeOn(AnimationEdge.Top, 0.3, AnimationTrigger.WithPrevious, 0.1)], [Out.Wipe(AnimationEdge.Top, 0, 0.3)]);
            c.Add(c.Text("song", "Song Title", "Amazing Grace (My Chains Are Gone)", 190, 846, 810, 42, 28, ExtraBold, caps: true, tracking: 0.5),
                [In.Rise(18, 0.5, AnimationTrigger.AfterPrevious, -0.25)], [Out.Fade(0.25)]);
            c.Add(c.Text("writers", "Writers", "Words and music by John Newton, Chris Tomlin, Louie Giglio", 190, 888, 810, 30, 18, SemiBold, "#FFFFFFC7"),
                [In.Rise(12, 0.45, AnimationTrigger.WithPrevious, 0.1)], [Out.Fade(0.25)]);
            c.Add(c.Text("ccli", "CCLI Song", "CCLI Song # 4768151", 190, 928, 380, 28, 15, ExtraBold, HouseInk.Sky, caps: true, tracking: 2),
                [In.Fade(0.4, AnimationTrigger.WithPrevious, 0.1)], [Out.Fade(0.2)]);
            c.Add(c.Text("licence", "CCLI Licence", "CCLI License # 11223344", 600, 928, 400, 28, 15, ExtraBold, HouseInk.Violet, TextHorizontalAlignment.Right, caps: true, tracking: 2),
                [In.Fade(0.4, AnimationTrigger.WithPrevious, 0.05)], [Out.Fade(0.2)]);
        }

        // MARK: Social

        public static void SocialCovenant(Composer c)
        {
            c.Add(WarmFloor(c, "floor", 680), [In.Fade(0.9)], [Out.Fade(0.6, AnimationTrigger.AfterPrevious, -0.2)]);
            c.Add(c.Text("kicker", "Kicker", "Follow along", 192, 846, 800, 30, 19, SemiBold, HouseInk.Gold, caps: true, tracking: 9, shrink: false, shadow: true),
                [Settle(8, 0.9, AnimationTrigger.WithPrevious, 0.2)], [Out.Fade(0.4)]);
            c.Add(c.Text("handle", "Handle", "@gracechurch", 192, 878, 1000, 64, 46, SemiBold, HouseInk.Ivory, shadow: true),
                [Settle(12, 1.1, AnimationTrigger.AfterPrevious, -0.5)], [Out.Fade(0.4)]);
            double x = 192;
            foreach (var (part, glyph) in new[] { ("camera", Glyphs.Camera), ("video", Glyphs.Play), ("chat", Glyphs.Chat) })
            {
                c.Add(c.Icon(part, x, 954, 34, glyph, HouseInk.Gold), [In.Fade(0.6, AnimationTrigger.AfterPrevious, part == "camera" ? -0.4 : -0.45)], [Out.Fade(0.3)]);
                x += 48;
            }
            c.Add(c.Text("site", "Website", "gracechurch.org", 350, 954, 700, 34, 20, Regular, HouseInk.IvorySoft, tracking: 1, shadow: true),
                [In.Fade(0.6, AnimationTrigger.WithPrevious, 0.05)], [Out.Fade(0.3)]);
        }

        public static void SocialAnthem(Composer c)
        {
            c.Add(c.Box("plate", 150, 862, 900, 108, DarkPlate, shadow: PlateShadow), [WipeOn()], [WipeOff()]);
            c.Add(c.Box("block", 150, 862, 108, 108, Bar(135)), [In.Step(StepAnimation.Scale, 0.4, AnimationTrigger.WithPrevious, 0.1, fade: true, fromScale: 0.6)],
                [Out.Fade(0.25)]);
            c.Add(c.Icon("heart", 178, 890, 52, Glyphs.Heart, HouseInk.OnAccent),
                [In.Step(StepAnimation.Scale, 0.35, AnimationTrigger.AfterPrevious, -0.1, fade: true, fromScale: 0.3), In.Pulse(1.15, 0.5, AnimationTrigger.AfterPrevious, 0)], [Out.Fade(0.2)]);
            c.Add(c.Text("kicker", "Kicker", "Follow us", 286, 874, 740, 28, 17, ExtraBold, HouseInk.Sky, caps: true, tracking: 6, shrink: false),
                [In.Fade(0.3, AnimationTrigger.WithPrevious, -0.2)], [Out.Fade(0.2)]);
            c.Add(c.Text("handle", "Handle", "@gracechurch", 286, 900, 740, 58, 40, Black),
                [In.Slide(-30, 0.45, AnimationTrigger.WithPrevious, 0.05)], [Out.Fade(0.25)]);
        }

        // MARK: Giving

        public static void GivingCovenant(Composer c)
        {
            c.Add(WarmFloor(c, "floor", 640), [In.Fade(0.9)], [Out.Fade(0.6, AnimationTrigger.AfterPrevious, -0.2)]);
            c.Add(c.Text("kicker", "Kicker", "Generosity", 192, 806, 800, 30, 19, SemiBold, HouseInk.Gold, caps: true, tracking: 9, shrink: false, shadow: true),
                [Settle(8, 0.9, AnimationTrigger.WithPrevious, 0.2)], [Out.Fade(0.4)]);
            c.Add(c.Box("rule", 192, 846, 64, 1.5, Composer.Solid(HouseInk.Gold)), [In.Wipe(AnimationEdge.Left, 0, 0.7, AnimationTrigger.WithPrevious, 0.3)],
                [Out.Wipe(AnimationEdge.Left, 0, 0.3)]);
            c.Add(c.Text("head", "Heading", "Text GIVE to 555-0100", 192, 858, 1300, 68, 50, SemiBold, HouseInk.Ivory, shadow: true),
                [Settle(12, 1.1, AnimationTrigger.AfterPrevious, -0.6)], [Out.Fade(0.4)]);
            c.Add(c.Text("detail", "Detail", "or give online at gracechurch.org/give", 192, 930, 1300, 40, 24, Regular, HouseInk.IvorySoft, shadow: true),
                [Settle(8, 0.9, AnimationTrigger.WithPrevious, 0.15)], [Out.Fade(0.4)]);
        }

        public static void GivingAnthem(Composer c)
        {
            c.Add(c.Box("plate", 150, 820, 1110, 150, DarkPlate, shadow: PlateShadow), [WipeOn(duration: 0.5)], [WipeOff()]);
            c.Add(c.Box("edge", 150, 820, 12, 150, Bar(90)), [WipeOn(AnimationEdge.Top, 0.3, AnimationTrigger.WithPrevious, 0.1)], [Out.Wipe(AnimationEdge.Top, 0, 0.3)]);
            c.Add(c.Text("kicker", "Kicker", "Generosity", 196, 838, 700, 30, 18, ExtraBold, HouseInk.Sky, caps: true, tracking: 6, shrink: false),
                [In.Fade(0.35, AnimationTrigger.AfterPrevious, -0.25)], [Out.Fade(0.2)]);
            c.AddKinetic(c.Text("head", "Heading", "Give online", 196, 868, 700, 70, 54, Black, caps: true), KineticSplit.Words, 0.08,
                [In.Rise(30, 0.5, AnimationTrigger.WithPrevious, 0.05)], [Out.Fade(0.25)]);
            c.Add(c.Box("pill", 920, 862, 316, 66, Bar(), 33), [In.Step(StepAnimation.Scale, 0.4, AnimationTrigger.AfterPrevious, -0.2, fade: true, fromScale: 0.8)],
                [Out.Fade(0.25)]);
            c.Add(c.Text("site", "Website", "gracechurch.org/give", 920, 862, 316, 66, 21, ExtraBold, HouseInk.OnAccent, TextHorizontalAlignment.Center, tracking: 0.5),
                [In.Fade(0.3, AnimationTrigger.WithPrevious, 0.1)], [Out.Fade(0.2)]);
        }

        // MARK: Announcement

        public static void AnnouncementCovenant(Composer c)
        {
            c.Add(WarmFloor(c, "floor", 600, 0.88), [In.Fade(0.9)], [Out.Fade(0.6, AnimationTrigger.AfterPrevious, -0.2)]);
            c.Add(c.Text("kicker", "Kicker", "This week", 192, 790, 800, 30, 19, SemiBold, HouseInk.Gold, caps: true, tracking: 9, shrink: false, shadow: true),
                [Settle(8, 0.9, AnimationTrigger.WithPrevious, 0.2)], [Out.Fade(0.4)]);
            c.Add(c.Text("head", "Headline", "Serve Day is coming", 192, 826, 1400, 76, 56, SemiBold, HouseInk.Ivory, shadow: true),
                [Settle(12, 1.1, AnimationTrigger.AfterPrevious, -0.55)], [Out.Fade(0.4)]);
            c.Add(c.Box("rule", 192, 914, 64, 1.5, Composer.Solid(HouseInk.Gold)), [In.Wipe(AnimationEdge.Left, 0, 0.7, AnimationTrigger.AfterPrevious, -0.6)],
                [Out.Wipe(AnimationEdge.Left, 0, 0.3)]);
            c.Add(c.Text("detail", "Details", "Saturday 9 am — sign up at the Welcome Desk", 192, 928, 1400, 44, 25, Regular, HouseInk.IvorySoft, shadow: true),
                [Settle(8, 0.9, AnimationTrigger.WithPrevious, 0.1)], [Out.Fade(0.4)]);
        }

        public static void AnnouncementAnthem(Composer c)
        {
            c.Add(c.Box("date", 150, 820, 150, 150, Bar(135)),
                [In.Step(StepAnimation.Scale, 0.45, AnimationTrigger.WithPrevious, null, fade: true, fromScale: 0.7)], [Out.Fade(0.3, AnimationTrigger.AfterPrevious, -0.15)]);
            c.Add(c.Text("month", "Month", "Nov", 150, 834, 150, 34, 22, ExtraBold, HouseInk.OnAccent, TextHorizontalAlignment.Center, caps: true, tracking: 4, shrink: false),
                [In.Fade(0.3, AnimationTrigger.AfterPrevious, -0.15)], [Out.Fade(0.2)]);
            c.Add(c.Text("day", "Day", "16", 150, 860, 150, 100, 92, Fonts.Digits, HouseInk.OnAccent, TextHorizontalAlignment.Center, lineHeight: 0.9, shrink: false),
                [In.Rise(16, 0.45, AnimationTrigger.WithPrevious, 0.05)], [Out.Fade(0.2)]);
            c.Add(c.Box("plate", 300, 820, 980, 150, DarkPlate, shadow: PlateShadow), [WipeOn(delay: -0.1, duration: 0.5)], [Out.Wipe(AnimationEdge.Left, 0, 0.4)]);
            c.AddKinetic(c.Text("title", "Event", "Family Night of Worship", 336, 834, 920, 70, 44, Black, caps: true, tracking: 0.5),
                KineticSplit.Words, 0.07, [In.Rise(24, 0.45, AnimationTrigger.AfterPrevious, -0.3)], [Out.Fade(0.25)]);
            c.Add(c.Text("detail", "Details", "Sunday · 6:30 pm · Main Hall", 336, 906, 920, 42, 23, SemiBold, "#FFFFFFC7", tracking: 1),
                [In.Rise(12, 0.45, AnimationTrigger.WithPrevious, 0.1)], [Out.Fade(0.25)]);
        }

        // MARK: Prayer

        public static void PrayerCovenant(Composer c)
        {
            c.Add(WarmFloor(c, "floor", 580, 0.9), [In.Fade(1.0)], [Out.Fade(0.8, AnimationTrigger.AfterPrevious, -0.2)]);
            c.AddKinetic(c.Text("head", "Heading", "Let us pray", 260, 806, 1400, 100, 72, Regular, HouseInk.Ivory, TextHorizontalAlignment.Center, tracking: 1, shadow: true),
                KineticSplit.Words, 0.32, [In.Focus(18, 1.3, AnimationTrigger.AfterPrevious, -0.6)], [Out.Unfocus(12, 0.7)]);
            c.Add(c.Box("rule", 900, 920, 120, 1.5, Composer.Solid(HouseInk.Gold)), [In.Wipe(AnimationEdge.Right, 0, 0.9, AnimationTrigger.AfterPrevious, -0.7)],
                [Out.Wipe(AnimationEdge.Left, 0, 0.4)]);
            c.Add(c.Text("detail", "Details", "Prayer team available at the front", 260, 936, 1400, 34, 19, SemiBold, HouseInk.Gold, TextHorizontalAlignment.Center,
                    caps: true, tracking: 8, shadow: true),
                [Settle(8, 1.0, AnimationTrigger.WithPrevious, 0.2)], [Out.Fade(0.4)]);
        }

        public static void PrayerAnthem(Composer c)
        {
            c.Add(c.Floor("floor", 600, 0.85), [In.Fade(0.7)], [Out.Fade(0.5, AnimationTrigger.AfterPrevious, -0.2)]);
            c.AddKinetic(c.Text("head", "Heading", "Let us pray", 260, 806, 1400, 100, 76, Black, align: TextHorizontalAlignment.Center, caps: true, tracking: 6, shadow: true),
                KineticSplit.Words, 0.16, [In.Rise(36, 0.65, AnimationTrigger.WithPrevious, 0.15)], [Out.Fade(0.35)]);
            c.Add(c.Box("bar", 880, 918, 160, 8, Bar()), [In.Wipe(AnimationEdge.Left, 0, 0.45, AnimationTrigger.AfterPrevious, -0.3)], [Out.Wipe(AnimationEdge.Right, 0, 0.3)]);
            c.Add(c.Text("detail", "Details", "Prayer team available at the front", 260, 938, 1400, 36, 20, ExtraBold, "#FFFFFFD9", TextHorizontalAlignment.Center,
                    caps: true, tracking: 5, shadow: true),
                [In.Rise(12, 0.45, AnimationTrigger.WithPrevious, 0.1)], [Out.Fade(0.3)]);
        }

        // MARK: Celebration

        public static void CelebrationCovenant(Composer c)
        {
            c.Add(WarmFloor(c, "floor", 580, 0.9), [In.Fade(1.0)], [Out.Fade(0.7, AnimationTrigger.AfterPrevious, -0.2)]);
            c.Add(c.Text("kicker", "Kicker", "Celebrating the baptism of", 260, 784, 1400, 44, 24, SemiBold, HouseInk.Gold, TextHorizontalAlignment.Center,
                    caps: true, tracking: 7, shadow: true),
                [Settle(8, 1.0, AnimationTrigger.WithPrevious, 0.2)], [Out.Fade(0.4)]);
            c.AddKinetic(c.Text("name", "Name", "Grace Okafor", 260, 828, 1400, 104, 76, SemiBold, HouseInk.Ivory, TextHorizontalAlignment.Center, shadow: true),
                KineticSplit.Words, 0.24,
                // Each word settles in, then a warm light passes over it (a colour emphasis after its In).
                [Settle(14, 1.1, AnimationTrigger.AfterPrevious, -0.4),
                 In.Step(StepAnimation.Color, 1.0, AnimationTrigger.WithPrevious, 0.6, AnimationRamp.Both, kind: AnimationKind.Emphasis, color: HouseInk.WarmGlow)],
                [Out.Fade(0.5)]);
            c.Add(c.Icon("spark.left", 772, 946, 22, Glyphs.Sparkle, HouseInk.Gold), [In.Step(StepAnimation.Scale, 0.6, AnimationTrigger.AfterPrevious, -0.4, fade: true, fromScale: 0.2)],
                [Out.Fade(0.3)]);
            c.Add(c.Icon("spark.right", 1126, 946, 22, Glyphs.Sparkle, HouseInk.Gold), [In.Step(StepAnimation.Scale, 0.6, AnimationTrigger.WithPrevious, 0.08, fade: true, fromScale: 0.2)],
                [Out.Fade(0.3)]);
            c.Add(c.Text("date", "Date", "25 October 2026", 800, 940, 320, 34, 18, SemiBold, HouseInk.Gold, TextHorizontalAlignment.Center, caps: true, tracking: 6,
                    shadow: true, shrink: false),
                [In.Fade(0.7, AnimationTrigger.WithPrevious, 0)], [Out.Fade(0.3)]);
        }

        public static void CelebrationAnthem(Composer c)
        {
            c.Add(c.Box("plate", 150, 800, 880, 170, DarkPlate, shadow: PlateShadow), [WipeOn(duration: 0.5)], [WipeOff()]);
            c.Add(c.Box("bar", 150, 800, 880, 8, Bar()), [WipeOn(delay: 0.1, duration: 0.5)], [Out.Wipe(AnimationEdge.Right, 0, 0.3)]);
            c.Add(c.Icon("spark", 186, 840, 44, Glyphs.Sparkle, HouseInk.Sky),
                [In.Step(StepAnimation.Scale, 0.5, AnimationTrigger.AfterPrevious, -0.3, fade: true, fromScale: 0.2), In.Pulse(1.2, 0.6, AnimationTrigger.AfterPrevious, 0.05)],
                [Out.Fade(0.25)]);
            c.Add(c.Text("kicker", "Kicker", "Congratulations", 252, 824, 750, 28, 17, ExtraBold, HouseInk.Sky, caps: true, tracking: 6, shrink: false),
                [In.Fade(0.4, AnimationTrigger.WithPrevious, -0.4)], [Out.Fade(0.25)]);
            c.AddKinetic(c.Text("name", "Name", "Sarah & James", 252, 854, 750, 66, 48, Black, caps: true, tracking: 0.5), KineticSplit.Words, 0.09,
                [In.Rise(24, 0.5, AnimationTrigger.WithPrevious, 0.05)], [Out.Fade(0.25)]);
            c.Add(c.Text("detail", "Details", "Married 18 October 2026", 252, 922, 750, 34, 22, SemiBold, "#FFFFFFC7"),
                [In.Rise(12, 0.45, AnimationTrigger.WithPrevious, 0.12)], [Out.Fade(0.25)]);
        }

        // MARK: Welcome (full-screen titles)

        public static void WelcomeCovenant(Composer c)
        {
            c.Add(Band(c, "shade", 260, 560), [In.Fade(1.2)], [Out.Fade(0.9, AnimationTrigger.AfterPrevious, -0.3)]);
            c.Add(c.Text("kicker", "Kicker", "Good morning", 260, 388, 1400, 44, 26, SemiBold, HouseInk.Gold, TextHorizontalAlignment.Center, caps: true,
                    tracking: 14, shadow: true, shrink: false),
                [Settle(12, 1.1, AnimationTrigger.WithPrevious, 0.2)], [Out.Fade(0.5)]);
            // Wide-spaced capitals in the lightest weight: like letters cut into stone.
            c.AddKinetic(c.Text("head", "Heading", "Welcome", 160, 440, 1600, 170, 132, Regular, HouseInk.Ivory, TextHorizontalAlignment.Center, caps: true, tracking: 34,
                    shadow: true), KineticSplit.Words, 0.2, [In.Focus(24, 1.6, AnimationTrigger.AfterPrevious, -0.6)], [Out.Unfocus(18, 0.8)]);
            c.Add(c.Box("rule", 900, 636, 120, 1.5, Composer.Solid(HouseInk.Gold)), [In.Wipe(AnimationEdge.Right, 0, 1.0, AnimationTrigger.AfterPrevious, -0.8)],
                [Out.Wipe(AnimationEdge.Left, 0, 0.4)]);
            c.Add(c.Text("detail", "Details", "to Sunday at Grace Church", 260, 660, 1400, 56, 36, Regular, HouseInk.IvorySoft, TextHorizontalAlignment.Center, tracking: 1, shadow: true),
                [Settle(10, 1.0, AnimationTrigger.WithPrevious, 0.2)], [Out.Fade(0.5)]);
        }

        public static void WelcomeAnthem(Composer c)
        {
            c.Add(Band(c, "shade", 260, 560, "#05060A", 0.6), [In.Fade(0.8)], [Out.Fade(0.6, AnimationTrigger.AfterPrevious, -0.3)]);
            c.AddKinetic(c.Text("head", "Heading", "Welcome home", 160, 380, 1600, 200, 150, Black, align: TextHorizontalAlignment.Center, caps: true, tracking: 2,
                    lineHeight: 0.95, shadow: true), KineticSplit.Words, 0.16, [In.Rise(60, 0.7, AnimationTrigger.WithPrevious, 0.15)], [Out.Fade(0.4)]);
            c.Add(c.Box("bar", 860, 604, 200, 10, Bar()), [In.Wipe(AnimationEdge.Left, 0, 0.5, AnimationTrigger.AfterPrevious, -0.3)], [Out.Wipe(AnimationEdge.Right, 0, 0.35)]);
            c.Add(c.Text("detail", "Details", "We're so glad you're here", 260, 640, 1400, 56, 34, ExtraBold, "#FFFFFFD9", TextHorizontalAlignment.Center, caps: true,
                    tracking: 4, shadow: true),
                [In.Rise(16, 0.5, AnimationTrigger.WithPrevious, 0.1)], [Out.Fade(0.35)]);
        }

        // MARK: Live

        public static void LiveCovenant(Composer c)
        {
            c.Add(c.Box("tag", 120, 72, 160, 48, Composer.Solid("#110D09E6"), 24, new ObjectStroke { ColorHex = "#CDAE72CC", Width = 1.5 }, PlateShadow),
                [In.Fade(0.8)], [Out.Fade(0.5, AnimationTrigger.AfterPrevious, -0.1)]);
            c.Add(c.Icon("dot", 142, 89, 14, Glyphs.Dot, "#E5383BFF"),
                [In.Fade(0.4, AnimationTrigger.AfterPrevious, -0.4), In.Pulse(1.3, 1.0, AnimationTrigger.AfterPrevious, 0.1)], [Out.Fade(0.3)]);
            c.Add(c.Text("live", "Label", "Live", 166, 72, 100, 48, 19, SemiBold, HouseInk.Ivory, caps: true, tracking: 6, shrink: false),
                [Settle(6, 0.8, AnimationTrigger.WithPrevious, -0.5)], [Out.Fade(0.3)]);
        }

        public static void LiveAnthem(Composer c)
        {
            c.Add(c.Box("pill", 120, 72, 150, 48, Bar(), 24, shadow: PlateShadow),
                [In.Step(StepAnimation.Scale, 0.4, AnimationTrigger.WithPrevious, null, fade: true, fromScale: 0.6)], [Out.Shrink(0.8, 0.3, AnimationTrigger.AfterPrevious, -0.1)]);
            c.Add(c.Icon("dot", 140, 88, 16, Glyphs.Dot, "#FFFFFFFF"),
                [In.Fade(0.25, AnimationTrigger.AfterPrevious, -0.1), In.Pulse(1.5, 0.6, AnimationTrigger.AfterPrevious, 0.1)], [Out.Fade(0.2)]);
            c.Add(c.Text("live", "Label", "Live", 166, 72, 92, 48, 22, Black, caps: true, tracking: 4, shrink: false),
                [In.Slide(-12, 0.35, AnimationTrigger.WithPrevious, -0.5)], [Out.Fade(0.2)]);
        }

        // MARK: Starting soon

        public static void SoonCovenant(Composer c)
        {
            c.Add(WarmFloor(c, "floor", 660), [In.Fade(0.9)], [Out.Fade(0.6, AnimationTrigger.AfterPrevious, -0.2)]);
            c.Add(c.Text("head", "Heading", "We're starting soon", 192, 852, 1100, 66, 48, SemiBold, HouseInk.Ivory, shadow: true),
                [Settle(12, 1.1, AnimationTrigger.AfterPrevious, -0.5)], [Out.Fade(0.4)]);
            c.Add(c.Text("detail", "Details", "Find a seat — worship begins in a few minutes", 192, 918, 1100, 40, 24, Regular, HouseInk.IvorySoft, shadow: true),
                [Settle(8, 0.9, AnimationTrigger.WithPrevious, 0.15)], [Out.Fade(0.4)]);
            c.Add(c.Box("divider", 1420, 862, 1.5, 96, Composer.Solid(HouseInk.Gold)), [In.Wipe(AnimationEdge.Top, 0, 0.8, AnimationTrigger.WithPrevious, 0.1)],
                [Out.Fade(0.3)]);
            c.Add(c.Text("timer", "Countdown", "04:59", 1450, 846, 300, 120, 92, Fonts.Digits, HouseInk.Ivory, TextHorizontalAlignment.Center, tracking: 4, link: Timer,
                    shrink: false, shadow: true),
                [In.Focus(16, 1.0, AnimationTrigger.WithPrevious, 0.1)], [Out.Fade(0.4)]);
        }

        public static void SoonAnthem(Composer c)
        {
            c.Add(Band(c, "shade", 220, 640, "#05060A", 0.6), [In.Fade(0.8)], [Out.Fade(0.6, AnimationTrigger.AfterPrevious, -0.3)]);
            c.AddKinetic(c.Text("head", "Heading", "Starting soon", 160, 330, 1600, 200, 144, Black, align: TextHorizontalAlignment.Center, caps: true, tracking: 4,
                    lineHeight: 0.95, shadow: true), KineticSplit.Words, 0.16, [In.Rise(56, 0.7, AnimationTrigger.WithPrevious, 0.15)], [Out.Fade(0.4)]);
            c.Add(c.Box("bar", 860, 554, 200, 10, Bar()), [In.Wipe(AnimationEdge.Left, 0, 0.5, AnimationTrigger.AfterPrevious, -0.3)], [Out.Wipe(AnimationEdge.Right, 0, 0.35)]);
            c.Add(c.Text("timer", "Countdown", "04:59", 660, 580, 600, 150, 130, Fonts.Digits, align: TextHorizontalAlignment.Center, tracking: 6, link: Timer,
                    shrink: false, shadow: true),
                [In.Rise(24, 0.6, AnimationTrigger.WithPrevious, 0.1)], [Out.Fade(0.35)]);
            c.Add(c.Text("detail", "Details", "Grab a seat — we'll begin in a few minutes", 260, 744, 1400, 44, 26, ExtraBold, "#FFFFFFD9", TextHorizontalAlignment.Center,
                    caps: true, tracking: 3, shadow: true),
                [In.Rise(14, 0.5, AnimationTrigger.WithPrevious, 0.15)], [Out.Fade(0.35)]);
        }

        // MARK: Countdown

        public static void CountdownCovenant(Composer c)
        {
            c.Add(Band(c, "shade", 200, 700), [In.Fade(1.0)], [Out.Fade(0.8, AnimationTrigger.AfterPrevious, -0.3)]);
            c.Add(c.Text("kicker", "Kicker", "Service starts in", 260, 270, 1400, 50, 28, SemiBold, HouseInk.Gold, TextHorizontalAlignment.Center, caps: true, tracking: 14,
                    shadow: true, shrink: false),
                [Settle(12, 1.1, AnimationTrigger.WithPrevious, 0.15)], [Out.Fade(0.5)]);
            c.Add(c.Text("timer", "Countdown", "04:59", 160, 330, 1600, 430, 380, Fonts.Digits, HouseInk.Ivory, TextHorizontalAlignment.Center, tracking: 6, lineHeight: 0.9,
                    link: Timer, shrink: false, shadow: true),
                [In.Focus(30, 1.3, AnimationTrigger.AfterPrevious, -0.6)], [Out.Unfocus(20, 0.6)]);
            c.Add(c.Box("rule", 900, 776, 120, 1.5, Composer.Solid(HouseInk.Gold)), [In.Wipe(AnimationEdge.Right, 0, 0.9, AnimationTrigger.AfterPrevious, -0.6)],
                [Out.Wipe(AnimationEdge.Left, 0, 0.3)]);
            c.Add(c.Text("detail", "Message", "Take a moment. Breathe. You are welcome here.", 260, 800, 1400, 50, 30, Regular, HouseInk.IvorySoft, TextHorizontalAlignment.Center,
                    tracking: 1, shadow: true),
                [Settle(10, 1.0, AnimationTrigger.WithPrevious, 0.15)], [Out.Fade(0.5)]);
        }

        public static void CountdownAnthem(Composer c)
        {
            c.Add(c.Box("card", 1440, 830, 330, 140, DarkPlate, shadow: PlateShadow), [In.Grow(0.94, 0.45)], [Out.Shrink(0.95, 0.35, AnimationTrigger.AfterPrevious, -0.15)]);
            c.Add(c.Box("bar", 1440, 830, 330, 6, Bar()), [In.Wipe(AnimationEdge.Left, 0, 0.45, AnimationTrigger.WithPrevious, 0.1)], [Out.Fade(0.2)]);
            c.Add(c.Text("kicker", "Kicker", "Service starts in", 1440, 846, 330, 28, 15, ExtraBold, HouseInk.Sky, TextHorizontalAlignment.Center,
                    caps: true, tracking: 4, shrink: false),
                [In.Fade(0.4, AnimationTrigger.AfterPrevious, -0.3)], [Out.Fade(0.2)]);
            c.Add(c.Text("timer", "Countdown", "04:59", 1440, 872, 330, 90, 82, Fonts.Digits, align: TextHorizontalAlignment.Center, tracking: 3, link: Timer, shrink: false),
                [In.Rise(18, 0.5, AnimationTrigger.WithPrevious, 0.05)], [Out.Fade(0.25)]);
        }
    }
}
