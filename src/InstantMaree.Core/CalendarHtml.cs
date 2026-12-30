using System.Globalization;
using System.Net;
using System.Text;

namespace InstantMaree.Core;

/// <summary>Textes du calendrier imprimé, déjà traduits.</summary>
public sealed record CalendarLabels(
    string Title, string Date, string High, string Low, string Coefficient, string Moon,
    Func<MoonPhaseName, string> PhaseName, string Source, string Disclaimer, CultureInfo Culture);

/// <summary>Le calendrier à 30 jours en page A4, sobre en encre.</summary>
public static class CalendarHtml
{
    public static string Build(TidePort port, IReadOnlyList<TideDay> days, CalendarLabels labels)
    {
        var html = new StringBuilder();
        var culture = labels.Culture;
        var coefficients = days.Any(day => day.Events.Any(tide => tide.Coefficient is not null));
        var period = days.Count == 0 ? "" : $"{days[0].Date.ToString("d MMMM yyyy", culture)} – {days[^1].Date.ToString("d MMMM yyyy", culture)}";

        html.Append($$"""
            <!DOCTYPE html><html lang="{{culture.TwoLetterISOLanguageName}}"><head><meta charset="utf-8"><title>{{E(labels.Title)}} – {{E(port.Name)}}</title><style>
            @page { size: A4 portrait; margin: 10mm; }
            * { box-sizing: border-box; }
            body { font-family: sans-serif; font-size: 9.5pt; color: #13233C; margin: 0; }
            h1 { font-size: 17pt; margin: 0; } .period { margin: 1mm 0 3mm; color: #445; }
            table { width: 100%; border-collapse: collapse; }
            th { text-align: left; font-size: 8.5pt; border-bottom: 1.5pt solid #13233C; padding: 1mm; }
            td { padding: 1.2mm 1mm; border-bottom: .4pt solid #BBC6CE; white-space: nowrap; }
            tr { break-inside: avoid; } .sunday td { border-bottom: 1.2pt solid #7A8A97; }
            .high { font-weight: bold; } .detail { font-size: 8pt; font-weight: normal; color: #445; }
            .strong { font-weight: bold; color: #8B0000; }
            .foot { margin-top: 3mm; font-size: 7.5pt; color: #445; }
            </style></head><body>
            <h1>{{E(labels.Title)}} – {{E(port.Name)}}</h1><p class="period">{{E(period)}} · ▲ {{E(labels.High)}} · ▼ {{E(labels.Low)}}</p>
            <table><thead><tr><th>{{E(labels.Date)}}</th><th colspan="4">▲ ▼</th>
            """);

        html.Append(coefficients ? $"<th>{E(labels.Coefficient)}</th>" : "").Append($"<th>{E(labels.Moon)}</th></tr></thead><tbody>\n");

        foreach (var day in days)
        {
            html.Append(day.Date.DayOfWeek == DayOfWeek.Sunday ? "<tr class=\"sunday\">" : "<tr>");
            html.Append($"<td>{E(day.Date.ToString("ddd d MMM", culture))}</td>");

            for (var i = 0; i < 4; i++)
            {
                if (i >= day.Events.Count)
                {
                    html.Append("<td></td>");
                    continue;
                }

                var tide = day.Events[i];
                var height = tide.Height.ToString("F" + port.HeightDecimals, culture);
                html.Append($"<td class=\"{(tide.IsHigh ? "high" : "low")}\">{(tide.IsHigh ? "▲" : "▼")} {DialScene.LocalHour(tide.Time, port.TimeZone)} <span class=\"detail\">{height} m</span></td>");
            }

            if (coefficients)
            {
                html.Append($"<td>{string.Join(" / ", day.Events.Where(t => t.Coefficient is not null).Select(t => Coefficient(t.Coefficient!.Value)))}</td>");
            }

            html.Append($"<td>{(day.Quarter is { } quarter ? E(labels.PhaseName(quarter)) : "")}</td></tr>\n");
        }

        return html.Append($"</tbody></table><p class=\"foot\">{E(labels.Source)}<br>{E(labels.Disclaimer)}<br>Instant Marée · © Benoît Barbaix (BNoITDev)</p></body></html>").ToString();
    }

    private static string Coefficient(int value) =>
        value >= TideDays.StrongCoefficient ? $"<span class=\"strong\">{value}</span>" : value.ToString(CultureInfo.InvariantCulture);

    private static string E(string text) => WebUtility.HtmlEncode(text);
}
