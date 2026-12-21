using System.Globalization;
using MxU.Slides.Core.Library;
using MxU.Slides.Core.Model;

namespace MxU.Slides.Assistant.Builder;

/// <summary>
/// What the app made or found for one designed row: the library documents the service row plays.
/// A video still being made has no id yet; its row is a plain "making…" row until it's ready.
/// </summary>
/// <param name="PresentationId">The slides (a song, a reading, the sermon, a title card).</param>
/// <param name="MediaId">The video that is the moment itself: a countdown, an opener, the announcement loop.</param>
/// <param name="BackgroundId">The background, when it needs a row of its own (before a library song) or is the moment (the walk-in).</param>
/// <param name="Making">The name of a video still being made for this row, shown as "making…".</param>
/// <param name="BackgroundMaking">The name of a background still being made for a library song's background row.</param>
public sealed record RowParts(string? PresentationId = null, string? MediaId = null, string? BackgroundId = null, string? Making = null, string? BackgroundMaking = null);

/// <summary>
/// Turns a design into an ordinary shared service: headers for the parts of the service, then
/// each moment's row in order, with its cue note in fields a Mac already has. The note is in
/// <c>MxuDescription</c>, and the four parts of the cue sheet are kept as labelled plan notes
/// (<c>MxuNotes</c>: "Room sees", "You do", "Filler", "Stage"), the same fields a Planning Center
/// import fills, so a Mac shows them as an item's notes. No new field and no new kind.
/// </summary>
public static class ServiceBuild
{
    /// <summary>The service, and which service row each designed row became (its own, and its background row), for finishing "making…" rows later.</summary>
    public sealed record Built(Service Service, Dictionary<int, string> ItemOf, Dictionary<int, string> BackgroundOf);

    public static Service Make(ServiceDesign design, Func<DesignRow, RowParts> parts, string? id = null) => Build(design, parts, id).Service;

    public static Built Build(ServiceDesign design, Func<DesignRow, RowParts> parts, string? id = null)
    {
        var items = new List<ServiceItem>();
        var itemOf = new Dictionary<int, string>();
        var backgroundOf = new Dictionary<int, string>();
        foreach (var row in design.Rows)
        {
            if (row.Section is { } section)
                items.Add(new ServiceItem { Id = LibraryStore.NewId(), ItemKind = ServiceItemKind.Header, Name = section, RefId = "" });
            var made = parts(row);
            // A library song can't carry its background, so the background gets a row of its own just before it.
            if (row.Content.Kind == "song" && (made.BackgroundId is not null || made.BackgroundMaking is not null))
            {
                var background = Noted(new ServiceItem
                {
                    Id = LibraryStore.NewId(), Name = $"Background · {row.Background.Label}",
                    ItemKind = made.BackgroundId is null ? ServiceItemKind.Info : ServiceItemKind.Media, RefId = made.BackgroundId ?? "",
                }, row, "Press as the music starts, then the song.");
                if (made.BackgroundId is null) background.Name += $" (making {made.BackgroundMaking}…)";
                items.Add(background);
                backgroundOf[row.Number] = background.Id;
            }
            var item = Noted(Item(row, made), row);
            items.Add(item);
            itemOf[row.Number] = item.Id;
        }
        return new Built(new Service
        {
            Id = id ?? LibraryStore.NewId(),
            Name = design.ServiceName,
            ServiceDate = design.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            Items = items,
        }, itemOf, backgroundOf);
    }

    private static ServiceItem Item(DesignRow row, RowParts made)
    {
        var item = new ServiceItem { Id = LibraryStore.NewId(), Name = row.Title, RefId = "", Duration = row.Minutes > 0 ? row.Minutes * 60 : null };
        if (made.PresentationId is { } deck)
        {
            item.ItemKind = ServiceItemKind.Presentation;
            item.RefId = deck;
        }
        else if ((made.MediaId ?? (row.Moment == Moment.WalkIn ? made.BackgroundId : null)) is { } media)
        {
            item.ItemKind = ServiceItemKind.Media;
            item.RefId = media;
        }
        else
        {
            item.ItemKind = ServiceItemKind.Info;
            if (made.Making is { } making) item.Name = $"{row.Title} (making {making}…)";
            if (row.NeedsLyrics || (row.Content.Key == Pick.Plain.Key && row.Line?.SongTitle is not null))
            {
                // The fields a Planning Center song leaves for linking later (section 45).
                item.MxuKind = "song";
                item.MxuSongTitle = row.Line?.SongTitle ?? row.Title;
            }
        }
        return item;
    }

    private static ServiceItem Noted(ServiceItem item, DesignRow row, string? youDo = null)
    {
        item.MxuDescription = youDo ?? row.Cue;
        var notes = new List<MxUPlanItemNote>
        {
            new() { Label = "Room sees", Text = row.RoomSees },
            new() { Label = "You do", Text = youDo ?? row.YouDo },
            new() { Label = "Filler", Text = row.Filler },
        };
        if (row.StageMessage is { } stage) notes.Add(new MxUPlanItemNote { Label = "Stage", Text = stage });
        item.MxuNotes = [.. notes.Where(n => n.Text.Length > 0)];
        return item;
    }

    /// <summary>A service row that was "making…" now plays the finished video (same row id, so the run of show keeps its place).</summary>
    public static bool Finish(Service service, string itemId, string mediaId, string title)
    {
        if (service.Items.FirstOrDefault(i => i.Id == itemId) is not { } item) return false;
        item.ItemKind = ServiceItemKind.Media;
        item.RefId = mediaId;
        item.Name = title;
        return true;
    }
}
