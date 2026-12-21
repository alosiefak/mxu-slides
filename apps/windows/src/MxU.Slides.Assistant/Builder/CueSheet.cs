using System.Globalization;
using System.Net;
using System.Text;

namespace MxU.Slides.Assistant.Builder;

/// <summary>
/// The run sheet for the operator, as a page that prints well: the four rules at the top, then a
/// row for each moment (When · What the room sees · You do · Filler · Notes), with the parts of
/// the service as coloured bands, and a one-page rehearsal checklist at the end. It's plain HTML
/// with its styles inside, so it opens in any browser on any PC, with no internet.
/// </summary>
public static class CueSheet
{
    /// <param name="making">Videos still being made when the sheet was written.</param>
    public static string Html(ServiceDesign design, IReadOnlyList<string>? making = null)
    {
        var html = new StringBuilder();
        html.Append("<!DOCTYPE html>\n<html lang=\"en\"><head><meta charset=\"utf-8\">");
        html.Append(CultureInfo.InvariantCulture, $"<title>{E(design.ServiceName)} · cue sheet</title>");
        html.Append("""
            <style>
            :root { --ink:#1b1f2a; --muted:#5b6170; --gold:#c9962b; --band:#14213d; --warn:#b3261e; --soft:#f6f3ec; }
            * { box-sizing:border-box; }
            body { font-family:"Segoe UI",Montserrat,Arial,sans-serif; color:var(--ink); margin:28px; font-size:13px; }
            header { border-bottom:4px solid var(--gold); padding-bottom:10px; margin-bottom:14px; }
            h1 { margin:0; font-size:26px; letter-spacing:.5px; }
            .meta { color:var(--muted); margin-top:4px; }
            .rules { display:grid; grid-template-columns:repeat(4,1fr); gap:8px; margin:12px 0 16px; }
            .rule { background:var(--soft); border-left:4px solid var(--gold); padding:8px 10px; }
            .rule b { display:block; margin-bottom:2px; }
            .warn { color:var(--warn); margin:2px 0; }
            table { width:100%; border-collapse:collapse; }
            th { text-align:left; font-size:11px; text-transform:uppercase; letter-spacing:1px; color:var(--muted); border-bottom:2px solid var(--ink); padding:6px; }
            td { vertical-align:top; padding:7px 6px; border-bottom:1px solid #ddd; }
            tr.section td { background:var(--band); color:#fff; font-weight:600; letter-spacing:1.5px; text-transform:uppercase; font-size:11px; padding:5px 8px; }
            td.when { white-space:nowrap; font-weight:600; width:64px; }
            td.when small { display:block; font-weight:400; color:var(--muted); }
            .moment { font-weight:600; }
            .missing { color:var(--warn); font-weight:600; }
            .stage { display:inline-block; margin-top:4px; background:#fff4d6; border:1px solid var(--gold); padding:1px 6px; border-radius:3px; font-size:11px; }
            .checklist { page-break-before:always; }
            .checklist h2 { border-bottom:4px solid var(--gold); padding-bottom:6px; }
            .checklist li { margin:7px 0; list-style:none; }
            .checklist li::before { content:"☐  "; font-size:15px; }
            @page { size:A4; margin:12mm; }
            @media print {
              body { margin:0; } .noprint { display:none; } tr { page-break-inside:avoid; }
              tr.section td { background:none; color:#000; border-top:2px solid #000; border-bottom:1px solid #000; }
              tr.section { page-break-after:avoid; }
            }
            </style></head><body>
            """);
        html.Append(CultureInfo.InvariantCulture, $"<header><h1>{E(design.Name)}</h1><div class=\"meta\">{E(design.Date.ToString("dddd d MMMM yyyy", CultureInfo.InvariantCulture))} · starts {design.Start.ToString("H:mm", CultureInfo.InvariantCulture)} · {design.Rows.Count} moments · made by the Service builder</div></header>");
        html.Append("<div class=\"rules\">");
        foreach (var rule in FourRules.All) html.Append(CultureInfo.InvariantCulture, $"<div class=\"rule\"><b>{E(rule)}</b>{E(FourRules.Explain(rule))}</div>");
        html.Append("</div>");
        foreach (var warning in design.Warnings) html.Append(CultureInfo.InvariantCulture, $"<div class=\"warn\">⚠ {E(warning.Rule)}: {E(warning.Text)}</div>");
        foreach (var note in design.Notes) html.Append(CultureInfo.InvariantCulture, $"<div class=\"meta\">{E(note)}</div>");

        html.Append("<table><thead><tr><th>When</th><th>What the room sees</th><th>You do</th><th>Filler</th><th>Notes</th></tr></thead><tbody>");
        string? last = null;
        foreach (var row in design.Rows)
        {
            if (row.Section is { } section && section != last) html.Append(CultureInfo.InvariantCulture, $"<tr class=\"section\"><td colspan=\"5\">{E(section)}</td></tr>");
            last = row.Section ?? last;
            var notes = NotesOf(row, withStage: false).Select(E).ToList();
            var stage = row.StageMessage is { } message ? $"<div class=\"stage\">Stage: {E(message)}</div>" : "";
            var sees = row.NeedsLyrics ? $"<span class=\"missing\">Needs lyrics</span> · {E(row.RoomSees)}" : E(row.RoomSees);
            html.Append(CultureInfo.InvariantCulture,
                $"<tr><td class=\"when\">{E(row.Clock)}<small>{row.Minutes} min</small></td><td><div class=\"moment\">{E(row.Title)}</div>{sees}</td><td>{E(row.YouDo)}{stage}</td><td>{E(row.Filler)}</td><td>{string.Join("<br>", notes)}</td></tr>");
        }
        html.Append("</tbody></table>");

        html.Append("<section class=\"checklist\"><h2>Rehearsal checklist</h2><ul>");
        foreach (var item in Checklist(design, making ?? [])) html.Append(CultureInfo.InvariantCulture, $"<li>{E(item)}</li>");
        html.Append("</ul></section></body></html>\n");
        return html.ToString();
    }

    /// <summary>
    /// The Notes column for a row: the cue note typed in the review table (or the assistant's),
    /// name strap, stage message, transition, background, light overlay, the programme's own words.
    /// </summary>
    public static IReadOnlyList<string> NotesOf(DesignRow row, bool withStage = true)
    {
        var notes = new List<string>();
        if (row.CueEdited && row.Cue.Trim().Length > 0) notes.Add($"Note: {row.Cue.Trim()}");
        if (withStage && row.StageMessage is { } stage) notes.Add($"Stage: {stage}");
        if (row.Strap is { } strap) notes.Add($"Name strap: {strap.Name} · {strap.Role}");
        notes.Add($"Transition: {row.Transition}");
        if (row.Background.Key is not ("keep" or "none")) notes.Add($"Background: {row.Background.Label}");
        if (row.Overlay is { } overlay) notes.Add($"Light overlay: {overlay.Label} (Screen)");
        if (row.Line?.Raw is { } raw && raw != row.Title) notes.Add($"Programme: “{raw}”");
        return notes;
    }

    /// <summary>The checklist's lines: what to try once before the service.</summary>
    public static IReadOnlyList<string> Checklist(ServiceDesign design, IReadOnlyList<string> making)
    {
        var first = design.Rows.FirstOrDefault();
        var list = new List<string>
        {
            $"Laptop on, TV and ATEM connected; the slides reach the TV. Doors open at {first?.Clock ?? design.Start.ToString("H:mm", CultureInfo.InvariantCulture)}: the walk-in loop is up.",
            "Play the countdown and the opener for a few seconds with the sound desk: the level is right.",
        };
        foreach (var row in design.Missing) list.Add($"Lyrics for “{row.Title}” added and checked.");
        foreach (var row in design.Rows.Where(r => r.Content.Kind is "song" or "new")) list.Add($"“{row.Title}”: every slide checked for spelling and order.");
        foreach (var row in design.Rows.Where(r => r.Content.Kind == "reading")) list.Add($"{row.Content.Label}: read through once; the reader knows when the slides change.");
        var people = design.Rows.Where(r => r.Strap is not null).Select(r => r.Strap!).DistinctBy(s => s.Name).ToList();
        if (people.Count > 0) list.Add($"Name straps spelled right: {string.Join(", ", people.Select(p => p.Name))}.");
        if (design.Rows.Any(r => r.Content.Key == "notes")) list.Add("The sermon slides match the preacher's final notes.");
        foreach (var video in making) list.Add($"“{video}” has finished being made (the Media bin shows it).");
        var stage = design.Rows.Where(r => r.StageMessage is not null).Select(r => r.StageMessage!).Distinct().ToList();
        if (stage.Count > 0) list.Add($"Stage messages ready in the Alerts bin: {string.Join("; ", stage)}.");
        list.Add("Run the service once from the top, pressing exactly what the You do column says (a double-click on a service row goes straight to the screens).");
        return list;
    }

    private static string E(string text) => WebUtility.HtmlEncode(text);
}
