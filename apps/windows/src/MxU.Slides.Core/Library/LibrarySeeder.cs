using System.Globalization;
using MxU.Slides.Core.Lyrics;
using MxU.Slides.Core.Model;
using MxU.Slides.Core.Stage;

namespace MxU.Slides.Core.Library;

/// <summary>
/// Fills a new library with the starter themes and overlays, welcome deck, a
/// sample song, stage layouts and a service, and refreshes the starter
/// themes and overlays when a newer build ships updated ones.
/// </summary>
public static class LibrarySeeder
{
    private const string RevisionFile = "starter-revision.txt";

    public static void Seed(LibraryStore library, DateOnly? today = null)
    {
        RefreshStarterPacks(library);

        if (library.Get<Presentation>(StarterContent.WelcomePresentationId) is null)
            library.Save(StarterContent.WelcomePresentation());

        var song = library.Get<Presentation>(StarterContent.SampleSongId);
        if (song is null)
        {
            song = LyricTextImporter.MakePresentation(StarterContent.AmazingGraceLyrics, "Amazing Grace",
                id: StarterContent.SampleSongId, themeId: StarterPack.CleanGeometric.ThemeId());
            song.Name = "Amazing Grace";
            song.PresentationKind = PresentationKind.Song;
            song.Ccli = new CCLIInfo { SongTitle = "Amazing Grace", Author = "John Newton", Copyright = "Public Domain" };
            library.Save(song);
        }

        if (library.Count<ConfidenceLayout>() == 0)
            foreach (var template in ConfidenceLayoutTemplates.WorkspaceStarters.Prepend(ConfidenceLayoutTemplate.Classic))
                library.Save(template.Make(template.StarterName()));

        if (library.Get<Service>(StarterContent.WelcomeServiceId) is null)
            library.Save(StarterContent.WelcomeService(today ?? DateOnly.FromDateTime(DateTime.Today), song));
    }

    /// <summary>
    /// Saves the starter themes and overlays when they are missing or older than
    /// <see cref="StarterPacks.Revision"/>. Only documents with the packs' own ids
    /// are touched; copies you made and renamed are left alone.
    /// </summary>
    public static void RefreshStarterPacks(LibraryStore library)
    {
        var marker = Path.Combine(library.Root, RevisionFile);
        var current = File.Exists(marker) && int.TryParse(File.ReadAllText(marker).Trim(), out var r) ? r : 0;
        var outdated = current < StarterPacks.Revision;
        // From revision 2 on, a newer build repairs gently, as the Mac does: it adds the designs it
        // ships (the photo designs, revision 3) and fixes changed ones, and keeps the user's edits.
        // Older libraries still get fresh copies.
        var gentle = outdated && current >= GentleRepairFrom;
        foreach (var pack in StarterPacks.All)
        {
            var theme = library.Get<Theme>(pack.ThemeId());
            if (theme is null || (outdated && !gentle)) library.Save(pack.MakeTheme());
            else if (gentle) RepairGently(library, pack, theme);
            foreach (var overlay in pack.MakeOverlays())
                if ((outdated && !gentle) || library.Get<Overlay>(overlay.Id) is null) library.Save(overlay);
        }
        if (outdated)
            LibraryStore.AtomicWrite(marker, System.Text.Encoding.UTF8.GetBytes(StarterPacks.Revision.ToString(CultureInfo.InvariantCulture)));
        AddWindowsStarters(library);
        RefreshHouseLooks(library);
        OnePressWords(library);
    }

    private const string OnePressFile = "windows-one-press.txt";

    /// <summary>
    /// Once per library: takes the clicked exits off the lyric and verse designs of the starter looks
    /// already saved in it, so each slide takes one press of Next instead of two (the first used to blank
    /// the screen). New builds make the looks that way (StarterPacks.StayingUntilTheNextSlide); this
    /// brings older copies along. Only those exits change: anything else edited in a look is kept. A note
    /// beside the library (windows-one-press.txt) stops it running again, so an exit someone adds back by
    /// hand stays.
    /// </summary>
    internal static void OnePressWords(LibraryStore library)
    {
        var marker = Path.Combine(library.Root, OnePressFile);
        if (File.Exists(marker)) return;
        foreach (var pack in StarterPacks.All)
        {
            if (library.Get<Theme>(pack.ThemeId()) is not { } stored) continue;
            var copy = Json.MxuJson.Clone(stored);
            foreach (var slide in copy.Slides ?? []) StarterPacks.StayingUntilTheNextSlide(slide);
            if (!Json.MxuJson.StructurallyEqual(copy, stored)) library.Save(copy);
        }
        LibraryStore.AtomicWrite(marker, System.Text.Encoding.UTF8.GetBytes("1\n"));
    }

    private const string HouseLooksFile = "windows-house-looks.txt";

    /// <summary>
    /// Brings the two house looks (Covenant and Anthem) in a library up to this build's designs when
    /// <see cref="StarterPacks.HouseLookRevision"/> has gone up, for example bigger verse text. A small
    /// list beside the library (windows-house-looks.txt) remembers a fingerprint of each design as this
    /// app last saved it: one whose fingerprint still matches was never edited and is replaced; one that
    /// was edited by hand is left exactly as it is. A library from before the list existed (the looks
    /// were first added on 2026-12-02) is taken as unedited.
    /// </summary>
    internal static void RefreshHouseLooks(LibraryStore library)
    {
        var file = Path.Combine(library.Root, HouseLooksFile);
        var lines = File.Exists(file) ? File.ReadAllLines(file) : [];
        var revision = lines.Length > 0 && int.TryParse(lines[0].Trim(), out var r) ? r : 0;
        if (revision >= StarterPacks.HouseLookRevision) return;
        var known = lines.Skip(1).Select(l => l.Split(' ', 2)).Where(p => p.Length == 2).ToDictionary(p => p[0], p => p[1].Trim(), StringComparer.Ordinal);
        var hadList = lines.Length > 0;

        void Refresh<T>(string id, T fresh) where T : class, Model.ILibraryDocument
        {
            var stored = library.Get<T>(id);
            var untouched = stored is null || (known.TryGetValue(id, out var print) ? print == Fingerprint(stored) : !hadList);
            if (!untouched) return;
            if (stored is null || !Json.MxuJson.StructurallyEqual(stored, fresh)) library.Save(fresh);
            known[id] = Fingerprint(library.Get<T>(id)!);
        }

        foreach (var pack in StarterPacks.All.Where(p => p.IsHouseLook()))
        {
            Refresh(pack.ThemeId(), pack.MakeTheme());
            foreach (var overlay in pack.MakeOverlays()) Refresh(overlay.Id, overlay);
        }
        var text = StarterPacks.HouseLookRevision.ToString(CultureInfo.InvariantCulture) + "\n"
            + string.Concat(known.OrderBy(k => k.Key, StringComparer.Ordinal).Select(k => $"{k.Key} {k.Value}\n"));
        LibraryStore.AtomicWrite(file, System.Text.Encoding.UTF8.GetBytes(text));
    }

    internal static string Fingerprint<T>(T document) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Json.MxuJson.SerializeToUtf8(document, indented: false)));

    /// <summary>The first revision whose themes are repaired in place rather than replaced.</summary>
    internal const int GentleRepairFrom = 2;

    private static void RepairGently(LibraryStore library, StarterPack pack, Theme theme)
    {
        var slides = theme.Slides ?? [];
        var repaired = pack.AddingPhotoDesigns(slides);
        // The Points floor is the Mac packs' (Windows' own looks size their points themselves).
        if (!pack.IsWorshipLook()) repaired = pack.ShrinkingPoints(repaired);
        repaired = pack.StayingPhotos(repaired);
        if (Json.MxuJson.StructurallyEqual(repaired, slides)) return;
        // The store hands out its own copy, so the repair is saved on a clone of it.
        var copy = Json.MxuJson.Clone(theme);
        copy.Slides = repaired;
        library.Save(copy);
    }

    private const string WindowsStartersFile = "windows-starters.txt";

    /// <summary>
    /// What Windows adds beyond the Mac's starters (Phase 6): the worship looks' kinetic builds,
    /// saved beside their themes as Windows extras, and the pre-service countdown deck. A new pack
    /// needs no revision bump: like any missing starter theme, <see cref="RefreshStarterPacks"/>
    /// saves it the first time a library opens without it, so an existing library gains the new
    /// looks and nothing anyone edited is touched. The deck is added once per library (a list in
    /// windows-starters.txt remembers it), so deleting it isn't undone at the next launch.
    /// </summary>
    private static void AddWindowsStarters(LibraryStore library)
    {
        new KineticExtras(library.Extras).Seed(StarterPacks.All.SelectMany(p => p.KineticBuilds()));

        var list = Path.Combine(library.Root, WindowsStartersFile);
        var added = File.Exists(list) ? File.ReadAllLines(list).Select(l => l.Trim()).Where(l => l.Length > 0).ToHashSet(StringComparer.Ordinal) : [];
        if (added.Contains(StarterContent.CountdownPresentationId)) return;
        if (library.Get<Presentation>(StarterContent.CountdownPresentationId) is null) library.Save(StarterContent.CountdownPresentation());
        added.Add(StarterContent.CountdownPresentationId);
        LibraryStore.AtomicWrite(list, System.Text.Encoding.UTF8.GetBytes(string.Join("\n", added.Order(StringComparer.Ordinal)) + "\n"));
    }
}
