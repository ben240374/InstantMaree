using System.Globalization;
using System.Net;
using System.Security;
using System.Text;
using InstantMaree.Core;

var failures = 0;
var french = CultureInfo.GetCultureInfo("fr-BE");
var labels = new DialLabels("MARÉE HAUTE", "MARÉE BASSE", "coef.", french,
    "Haute dans {0}", "Haute il y a {0}", "Basse dans {0}", "Basse il y a {0}");

// Réponse réelle d'api-maree.fr pour Port-en-Bessin (26 au 28 décembre 2026, en UTC).
const string Sample = """
    {"site_id":"port-en-bessin","timezone":"UTC","unit":"m","source":{"title":"x"},"data":[
    {"date":"2026-12-26","extrema":[{"type":"BM","time":"05:11","height":0.975},{"type":"PM","time":"10:39","height":7.29,"coef":98},{"type":"BM","time":"17:35","height":0.564},{"type":"PM","time":"23:15","height":7.161,"coef":97}]},
    {"date":"2026-12-27","extrema":[{"type":"BM","time":"05:58","height":1.046},{"type":"PM","time":"11:24","height":7.22,"coef":95},{"type":"BM","time":"18:23","height":0.69}]},
    {"date":"2026-12-28","extrema":[{"type":"PM","time":"00:01","height":7.013,"coef":92},{"type":"BM","time":"06:46","height":1.245}]}]}
    """;

var bessin = PortCatalog.Find("fr:port-en-bessin")!;
var events = FrenchTideClient.Parse(Sample);

if (args is ["svg", var folder])
{
    RenderSamples(folder);
    return 0;
}

await Test("Catalogue : 4 ports belges, 139 français, identifiants uniques", () =>
{
    Equal(4, PortCatalog.All.Count(p => p.Country == TideCountry.Belgium));
    Equal(139, PortCatalog.All.Count(p => p.Country == TideCountry.France));
    Equal("Oostende", PortCatalog.Default.Name);
});

await Test("Règle des douzièmes : 1, 3, 6, 9, 11, 12 douzièmes cumulés", () =>
{
    double[] expected = [0, 1, 3, 6, 9, 11, 12];

    for (var i = 0; i <= 6; i++)
    {
        Near(expected[i] / 12, TwelfthsRule.RangeFraction(i / 6.0));
    }

    Near(0, TwelfthsRule.RangeFraction(-1));
    Near(1, TwelfthsRule.RangeFraction(2));
});

await Test("Lecture de l'API : ordre, types et coefficients", () =>
{
    Equal(9, events.Count);
    Equal(new TideEvent(Utc("2026-12-27T11:24"), 7.22, true, 95), events[5]);
    Equal(null, events[6].Coefficient);
    True(events.Zip(events.Skip(1)).All(p => p.First.Time < p.Second.Time));
});

await Test("Marée descendante : mêmes valeurs que la maquette", () =>
{
    var clock = TideClock.At(events, Utc("2026-12-27T14:05"))!;
    True(!clock.IsRising);
    Equal("01:01", DialScene.LocalHour(clock.NextHigh.Time, bessin.TimeZone));
    Equal(92, clock.NextHigh.Coefficient);
    Equal("19:23", DialScene.LocalHour(clock.NextLow.Time, bessin.TimeZone));
    Equal("13:34 14:44 15:54 17:03 18:13", Hours(clock.FallingMarks, bessin));
    Equal("20:19 21:16 22:12 23:08 00:05", Hours(clock.RisingMarks, bessin));
    Equal("5 4 3 2 1", string.Join(' ', clock.FallingMarks.Select(m => m.Number)));
    Equal(2, clock.FallingMarks.Count(m => m.IsPast));
    Near(5.0888, clock.Height, 0.001);
    Near(69.16, clock.NeedleAngle, 0.01);
    Equal(new TimeSpan(4, 18, 0), clock.TimeToNext);
});

await Test("Marée montante : aiguille à gauche, marées suivantes correctes", () =>
{
    var clock = TideClock.At(events, Utc("2026-12-27T08:41"))!;
    True(clock.IsRising);
    Near(270, clock.NeedleAngle, 0.01);
    Equal(Utc("2026-12-27T11:24"), clock.NextHigh.Time);
    Equal(Utc("2026-12-27T18:23"), clock.NextLow.Time);
    Near(0.5, clock.Level, 0.001);
    Equal(0, clock.FallingMarks.Count(m => m.IsPast));
});

await Test("À l'heure exacte d'une marée, le cadran passe à la suivante", () =>
{
    var clock = TideClock.At(events, Utc("2026-12-27T11:24"))!;
    True(!clock.IsRising);
    Near(0, clock.NeedleAngle);
    Near(1, clock.Level);
    Equal(Utc("2026-12-28T00:01"), clock.NextHigh.Time);
});

await Test("Données insuffisantes ou trouées : aucun cadran plutôt qu'un cadran faux", () =>
{
    Equal(null, TideClock.At([], Utc("2026-12-27T12:00")));
    Equal(null, TideClock.At(events, Utc("2026-12-25T12:00")));
    Equal(null, TideClock.At(events, Utc("2026-12-28T05:00")));
    Equal(null, TideClock.At(events.Where((_, i) => i != 5).ToList(), Utc("2026-12-27T08:41")));
});

await Test("Belgique : cadran cohérent toutes les 10 minutes jusqu'au 31/12/2027 midi, pour les 4 ports", () =>
{
    foreach (var port in PortCatalog.All.Where(p => p.Country == TideCountry.Belgium))
    {
        var table = BelgianTides.For(port);
        double? before = null;

        for (var now = Utc("2026-12-27T00:00"); now < Utc("2027-12-31T08:00"); now += TimeSpan.FromMinutes(10))
        {
            var clock = TideClock.At(table, now) ?? throw new Exception($"{port.Name} {now} : pas de cadran");
            True(clock.NextHigh.Time > now && clock.NextLow.Time > now);
            True(clock.NextHigh.Height > clock.NextLow.Height);
            True(clock.Level is >= 0 and <= 1);

            // L'aiguille avance toujours, sans saut : jamais plus de 6° en 10 minutes.
            var advance = before is { } b ? (clock.NeedleAngle - b + 360) % 360 : 1;
            True(advance is > 0 and < 6, $"{port.Name} {now} : saut de {advance:F1}°");
            before = clock.NeedleAngle;
        }
    }
});

await Test("Belgique : heures du PDF officiel retrouvées, été et hiver compris", () =>
{
    var port = PortCatalog.Default;
    var table = BelgianTides.For(port);
    var zone = port.TimeZone;
    string Day(int month, int day) => string.Join(' ', table
        .Select(e => (Local: TimeZoneInfo.ConvertTime(e.Time, zone), e.Height, e.IsHigh))
        .Where(e => (e.Local.Year, e.Local.Month, e.Local.Day) == (2027, month, day))
        .Select(e => string.Create(CultureInfo.InvariantCulture, $"{(e.IsHigh ? "PM" : "BM")}{e.Local:HH:mm}/{e.Height:F1}")));

    Equal("BM01:33/1.4 PM07:36/4.7 BM14:11/1.0 PM20:16/4.6", Day(1, 1));
    Equal("PM02:40/5.4 BM08:16/0.6 PM13:56/5.5 BM20:39/0.5", Day(10, 31));
});

await Test("Fin des tables belges : signalée, pas masquée", async () =>
{
    var data = await Repository(new FakeApi(), "k", Utc("2028-01-02T12:00")).Repo.GetAsync(PortCatalog.Default);
    Equal(TideError.OutOfRange, data.Error);
});

await Test("France sans clé : aucune requête, message adapté", async () =>
{
    var api = new FakeApi();
    var data = await Repository(api, null, Utc("2026-12-27T14:05")).Repo.GetAsync(bessin);
    Equal(TideError.MissingKey, data.Error);
    Equal(0, api.Calls);
});

await Test("France : clé dans l'en-tête, jamais dans l'adresse ; période dans la fenêtre J±30", async () =>
{
    var api = new FakeApi();
    var data = await Repository(api, " ma-cle ", Utc("2026-12-27T14:05")).Repo.GetAsync(bessin);
    Equal(TideError.None, data.Error);
    Equal("Bearer ma-cle", api.Authorization);
    Equal("https://api-maree.fr/tide-extrema?site=port-en-bessin&from=2026-12-25&to=2027-01-25&tz=UTC", api.Address);
});

await Test("Copie locale : pas de seconde requête le même jour, relais hors ligne ensuite", async () =>
{
    var api = new FakeApi();
    var (repo, clock) = Repository(api, "k", Utc("2026-12-26T12:00"));
    await repo.GetAsync(bessin);
    clock.Now = Utc("2026-12-26T20:00");
    await repo.GetAsync(bessin);
    Equal(1, api.Calls);

    clock.Now = Utc("2026-12-27T14:05");
    api.Failure = new HttpRequestException("hors ligne");
    var data = await repo.GetAsync(bessin);
    Equal(2, api.Calls);
    Equal(TideError.Network, data.Error);
    True(TideClock.At(data.Events, clock.Now) is not null, "la copie doit rester utilisable");
});

await Test("Copie locale abîmée : ignorée puis remplacée", async () =>
{
    var api = new FakeApi();
    var (repo, clock) = RepositoryIn(api, "k", Utc("2026-12-27T14:05"), out var folder);
    Directory.CreateDirectory(folder);
    File.WriteAllText(Path.Combine(folder, "port-en-bessin.json"), "{ pas du json");
    Equal(TideError.None, (await repo.GetAsync(bessin)).Error);
    Equal(1, api.Calls);
});

foreach (var (status, body, expected) in new[]
{
    (HttpStatusCode.Unauthorized, """{"error":"invalid_api_key"}""", TideError.InvalidKey),
    (HttpStatusCode.TooManyRequests, "", TideError.Quota),
    (HttpStatusCode.InternalServerError, "", TideError.Service),
    (HttpStatusCode.OK, "<html>panne</html>", TideError.Service),
    (HttpStatusCode.OK, """{"timezone":"UTC","data":[{"date":"2026-12-27","extrema":[{"type":"??","time":"01:00","height":1}]}]}""", TideError.Service),
})
{
    await Test($"Erreur de l'API {(int)status} → {expected}", async () =>
    {
        var api = new FakeApi { Status = status, Body = body };
        Equal(expected, (await Repository(api, "k", Utc("2026-12-27T14:05")).Repo.GetAsync(bessin)).Error);
    });
}

await Test("Clé contenant un retour à la ligne : refusée sans plantage", async () =>
    Equal(TideError.InvalidKey, (await Repository(new FakeApi(), "a\nb", Utc("2026-12-27T14:05")).Repo.GetAsync(bessin)).Error));

await Test("Cadran : tout reste dans la surface, à toutes les tailles", () =>
{
    var clock = TideClock.At(events, Utc("2026-12-27T14:05"));

    foreach (var (w, h) in new[] { (320.0, 320.0), (1200.0, 700.0), (90.0, 400.0) })
    {
        var shapes = DialScene.Build(clock, w, h, bessin.TimeZone, 2, labels);
        True(shapes.OfType<DialText>().All(t => t.X >= 0 && t.X <= w && t.Y >= 0 && t.Y <= h));
        Equal(38, shapes.OfType<DialText>().Count());
        True(shapes.OfType<DialText>().Any(t => t.Value == "7,01 m · coef. 92"));
    }

    Equal(0, DialScene.Build(clock, 0, 0, bessin.TimeZone, 2, labels).Count);
    Equal(0, DialScene.Build(null, 300, 300, bessin.TimeZone, 2, labels).OfType<DialText>().Count());
});

await Test("Lune et Soleil : valeurs de référence de Rimouski, 20 septembre 2026", () =>
{
    var zone = TimeZoneInfo.FindSystemTimeZoneById("America/Toronto");
    var sky = Sky.At(Utc("2026-09-20T16:00"), 48.45, -68.52, zone);
    Equal(MoonPhaseName.WaxingGibbous, sky.Phase);
    True(sky.Illumination is > 0.62 and < 0.72, $"éclairage {sky.Illumination:P1}");
    Close("16:11", sky.Moonrise, zone);
    Equal(null, sky.Moonset);
    Close("06:17", sky.Sunrise, zone);
    Close("18:35", sky.Sunset, zone);
    Equal("FullMoon 09-26, LastQuarter 10-03, NewMoon 10-10, FirstQuarter 10-18", string.Join(", ",
        sky.NextQuarters.Select(q => $"{q.Phase} {TimeZoneInfo.ConvertTime(q.Time, zone):MM-dd}")));
});

await Test("Lune : le jour d'une phase principale porte son nom", () =>
{
    foreach (var quarter in Sky.Quarters(Utc("2026-12-01T00:00"), Utc("2027-12-31T00:00")))
    {
        var day = Sky.At(quarter.Time, 51.23, 2.93, PortCatalog.Default.TimeZone);
        Equal(quarter.Phase, day.Phase);
        var expected = quarter.Phase switch { MoonPhaseName.NewMoon => 0, MoonPhaseName.FullMoon => 1, _ => 0.5 };
        Near(expected, day.Illumination, 0.01);
    }
});

await Test("Calendrier belge : 30 jours, 3 ou 4 marées par jour, aucune perdue ni doublée", () =>
{
    var port = PortCatalog.Default;
    var table = BelgianTides.For(port);

    for (var first = new DateOnly(2026, 12, 27); first < new DateOnly(2027, 11, 30); first = first.AddDays(11))
    {
        var days = TideDays.Calendar(table, first, port);
        Equal(30, days.Count);
        True(days.All(d => d.Events.Count is 3 or 4), $"{first}");
        var all = days.SelectMany(d => d.Events).ToList();
        var zone = port.TimeZone;
        Equal(table.Count(e => e.Time >= TideDays.Midnight(first, zone) && e.Time < TideDays.Midnight(first.AddDays(30), zone)), all.Count);
        True(days.Count(d => d.Quarter is not null) is >= 3 and <= 5);
    }

    Equal(12, TideDays.Calendar(table, new DateOnly(2027, 12, 20), port).Count);
    Equal(0, TideDays.Calendar(table, new DateOnly(2028, 1, 5), port).Count);
});

await Test("Marées du jour : mêmes valeurs que l'API à l'heure de Paris", () =>
{
    var day = TideDays.On(events, new DateOnly(2026, 12, 27), bessin.TimeZone);
    Equal("00:15 06:58 12:24 19:23", string.Join(' ', day.Select(e => DialScene.LocalHour(e.Time, bessin.TimeZone))));
    Near(7.22, TideDays.HeightAt(events, Utc("2026-12-27T11:24"))!.Value);
    Equal(null, TideDays.HeightAt(events, Utc("2027-02-01T00:00")));
});

await Test("Courbe du jour : dans la surface, y compris les jours de changement d'heure", () =>
{
    var port = PortCatalog.Default;

    foreach (var date in new[] { new DateOnly(2026, 12, 27), new DateOnly(2027, 3, 28), new DateOnly(2027, 10, 31), new DateOnly(2027, 12, 31) })
    {
        var shapes = DayScene.Build(BelgianTides.For(port), date, TideDays.Midnight(date, port.TimeZone).AddHours(9), 340, 230, port, french);
        True(shapes.OfType<DialText>().Count() >= 5 + 6, $"{date}");
        True(shapes.OfType<DialText>().All(t => t.X is >= 0 and <= 340 && t.Y is >= 10 and <= 230), $"{date}");
    }

    Equal(0, DayScene.Build([], new DateOnly(2027, 1, 1), Utc("2027-01-01T10:00"), 340, 230, port, french).Count);
});

await Test("Calendrier imprimé : 30 lignes et textes protégés", () =>
{
    var port = PortCatalog.Default with { Name = "A<b>&" };
    var html = Printed(port, TideDays.Calendar(BelgianTides.For(PortCatalog.Default), new DateOnly(2026, 12, 27), port));
    Equal(31, html.Split("<tr").Length - 1);
    True(html.Contains("A&lt;b&gt;&amp;") && !html.Contains("A<b>"));
});

await Test("Ports : coordonnées toutes situées sur les côtes belges et françaises, Saint-Malo à terre", () =>
{
    True(PortCatalog.All.All(p => p.Latitude is > 43 and < 52 && p.Longitude is > -5.2 and < 3.5));
    var malo = PortCatalog.Find("fr:saint-malo")!;
    Near(48.647, malo.Latitude, 0.01);
    Near(-2.009, malo.Longitude, 0.01);
});

await Test("Flèche : durées du bon côté, texte toujours à l'endroit", () =>
{
    (string Above, string Below) Read(string time)
    {
        var turned = DialScene.Build(TideClock.At(events, Utc(time)), 1000, 1000, bessin.TimeZone, 2, labels)
            .OfType<DialText>().Where(t => t.Halo is not null).ToList();
        Equal(2, turned.Count);
        True(turned.All(t => t.Angle is >= -90 and <= 90), "texte à l'envers");

        // Celui du haut est bien au-dessus de l'autre (ou à côté, quand la flèche est verticale).
        True(turned[0].Y <= turned[1].Y + 1);
        return (turned[0].Value, turned[1].Value);
    }

    Equal(("Haute il y a 2 h 41", "Basse dans 4 h 18"), Read("2026-12-27T14:05"));
    Equal(("Haute dans 2 h 29", "Basse il y a 2 h 57"), Read("2026-12-27T08:55"));
    Equal(("Haute il y a 26 min", "Basse dans 6 h 33"), Read("2026-12-27T11:50"));

    for (var now = Utc("2026-12-27T06:00"); now < Utc("2026-12-27T23:50"); now += TimeSpan.FromMinutes(7))
    {
        Read(now.ToString("O", CultureInfo.InvariantCulture));
    }
});

await Test("Gain de durée du jour : valeurs de référence à Quiberon", () =>
{
    var port = PortCatalog.Find("fr:quiberon-port-maria")!;
    var sky = Sky.At(Utc("2026-12-28T16:39"), port.Latitude, port.Longitude, port.TimeZone);
    Close("08:59", sky.Sunrise, port.TimeZone);
    Close("17:28", sky.Sunset, port.TimeZone);
    Equal("8 h 28", Durations.Since(sky.DayLength!.Value));
    Equal("+ 33 s", Durations.Signed(sky.DayGain!.Value));
    Equal("− 1 min 05 s", Durations.Signed(TimeSpan.FromSeconds(-65)));
    True(Sky.At(Utc("2027-09-20T10:00"), port.Latitude, port.Longitude, port.TimeZone).DayGain < TimeSpan.FromMinutes(-3));

    // Au changement d'heure, seul le Soleil compte : le gain reste régulier.
    foreach (var day in new[] { "2027-03-28T10:00", "2027-03-29T10:00", "2027-10-31T10:00", "2027-11-01T10:00" })
    {
        True(Sky.At(Utc(day), port.Latitude, port.Longitude, port.TimeZone).DayGain!.Value.Duration() < TimeSpan.FromMinutes(4), day);
    }
});

await Test("Saints : un par jour, année bissextile comprise", () =>
{
    for (var day = new DateOnly(2028, 1, 1); day.Year == 2028; day = day.AddDays(1))
    {
        True(Saints.On(day).Trim().Length > 1, $"{day}");
    }

    Equal("Innocents", Saints.On(new DateOnly(2026, 12, 28)));
    Equal("Auguste", Saints.On(new DateOnly(2028, 2, 29)));
    Equal("Fête nationale", Saints.On(new DateOnly(2027, 7, 14)));
    Equal("Sylvestre", Saints.On(new DateOnly(2027, 12, 31)));
});

// Extrait réel d'Open-Meteo pour Saint-Malo, 28 décembre 2026 à partir de 15 h UTC.
const string SkySample = """
    {"utc_offset_seconds":0,"hourly":{"time":[1798473600,1798477200,1798480800],"temperature_2m":[11.5,11.2,null],"precipitation_probability":[3,null,5],
    "precipitation":[0.30,0.40,0.0],"weather_code":[53,61,3],"is_day":[1,0,0],"wind_speed_10m":[9.9,11.6,12.0],"wind_gusts_10m":[21.4,18.9,20.0],"wind_direction_10m":[298,305,300]}}
    """;
const string SeaSample = """
    {"hourly":{"time":[1798473600,1798477200],"wave_height":[1.40,null],"swell_wave_height":[0.90,1.00],"swell_wave_period":[8.35,7.65],"swell_wave_direction":[311,310]}}
    """;

await Test("Météo : lecture, heures incomplètes écartées, houle facultative", () =>
{
    var hours = WeatherClient.Parse(SkySample, SeaSample);
    Equal(2, hours.Count);
    Equal(new WeatherHour(DateTimeOffset.FromUnixTimeSeconds(1798473600), 11.5, 53, true, 3, 9.9, 21.4, 298, 1.4, 0.9, 8.35, 311), hours[0]);
    Equal(SkyState.Drizzle, hours[0].State);
    Equal(SkyState.Rain, hours[1].State);
    Equal(null, hours[1].Sea);
    True(!hours[1].IsDay);
    Equal(null, WeatherClient.Parse(SkySample, null)[0].Swell);
});

await Test("Vent : unités et rose des vents", () =>
{
    Equal(14, Winds.Convert(13.8, WindUnit.Knots));
    Equal(26, Winds.Convert(13.8, WindUnit.KilometersPerHour));
    Equal("0 1 4 5 7 8 12", string.Join(' ', new[] { 0.3, 1, 13.8, 17, 33.4, 34, 70 }.Select(k => Winds.Convert(k, WindUnit.Beaufort))));
    Equal("0 0 2 7 6", string.Join(' ', new[] { 0.0, 350, 90, 298, 270 }.Select(Winds.CompassIndex)));
});

await Test("Météo : une demande par heure, copie hors ligne, houle en panne sans effet sur le vent", async () =>
{
    var folder = Path.Combine(Path.GetTempPath(), "instantmaree-" + Guid.NewGuid().ToString("N"));
    var clock = new FakeClock { Now = Utc("2026-12-28T16:10") };
    var api = new FakeApi { Route = a => a.Contains("marine") ? null : SkySample };
    var weather = new WeatherRepository(new WeatherClient(new HttpClient(api)), folder, clock);
    var data = await weather.GetAsync(bessin);
    Equal(TideError.None, data.Error);
    Equal(9.9, data.At(clock.Now)!.Wind);
    Equal(null, data.At(clock.Now)!.Swell);
    Equal(2, api.Calls);

    clock.Now = Utc("2026-12-28T16:50");
    await weather.GetAsync(bessin);
    Equal(2, api.Calls);

    clock.Now = Utc("2026-12-28T17:20");
    api.Failure = new HttpRequestException("hors ligne");
    data = await weather.GetAsync(bessin);
    Equal(TideError.Network, data.Error);
    Equal(11.6, data.At(clock.Now)!.Wind);

    clock.Now = Utc("2026-12-29T08:00");
    data = await weather.GetAsync(bessin);
    Equal(0, data.Hours.Count);
    Equal(TideError.Network, data.Error);
});

await Test("Nuit : bascule au lever et au coucher du Soleil", () =>
{
    foreach (var day in new[] { "2026-12-28T12:00", "2027-06-21T12:00" })
    {
        var sky = Sky.At(Utc(day), 48.65, -2.01, bessin.TimeZone);

        foreach (var (time, nightBefore) in new[] { (sky.Sunrise!.Value, true), (sky.Sunset!.Value, false) })
        {
            Equal(nightBefore, Sky.IsNight(time.AddMinutes(-2), 48.65, -2.01));
            Equal(!nightBefore, Sky.IsNight(time.AddMinutes(2), 48.65, -2.01));
        }
    }
});

await Test("Tour d'horloge : la flèche tourne, sans ses durées", () =>
{
    var clock = TideClock.At(events, Utc("2026-12-27T14:05"));
    var shapes = DialScene.Build(clock, 1000, 1000, bessin.TimeZone, 2, labels, 180);
    Equal(36, shapes.OfType<DialText>().Count());
    var still = DialScene.Build(clock, 1000, 1000, bessin.TimeZone, 2, labels).OfType<DialPolygon>().Last();
    var turned = shapes.OfType<DialPolygon>().Last();
    Near(1000, still.Points[0].X + turned.Points[0].X, 0.001);
    Near(1000, still.Points[0].Y + turned.Points[0].Y, 0.001);
});

var start = Utc("2026-12-29T16:00");
GpsFix Fix(double seconds, double north, double east, double? speed = null, double? accuracy = 4, double? course = null) =>
    new(start.AddSeconds(seconds), 48.65 + north / 111_195.0, -2.05 + east / (111_195.0 * Math.Cos(48.65 * Math.PI / 180)), accuracy, speed, course);

await Test("Compteur : un mille marin à 14,2 nœuds donne un mille au trajet et au total", () =>
{
    var tracker = new SpeedTracker(odometer: 1852 * 10);
    var speed = 14.2 * SpeedUnits.Knot;
    var seconds = 1852 / speed;
    Equal(TrackChange.Segment, tracker.Add(Fix(0, 0, 0, speed)));

    for (var t = 1.0; t < seconds; t++)
    {
        tracker.Add(Fix(t, speed * t, 0, speed));
    }

    tracker.Add(Fix(seconds + 1, speed * (seconds + 1), 0, speed));
    Near(14.2, SpeedUnits.Speed(tracker.Speed!.Value, SpeedUnit.Knots), 0.001);
    Near(26.3, SpeedUnits.Speed(tracker.Speed!.Value, SpeedUnit.KilometersPerHour), 0.01);
    Near(16.34, SpeedUnits.Speed(tracker.Speed!.Value, SpeedUnit.MilesPerHour), 0.01);
    Near(1, SpeedUnits.Distance(tracker.Trip, SpeedUnit.Knots), 0.01);
    Near(11, SpeedUnits.Distance(tracker.Odometer, SpeedUnit.Knots), 0.01);
    Near(0, tracker.Course!.Value, 0.5);
    Equal(1, tracker.Track.Count);
});

await Test("Compteur : à l'arrêt, une heure de GPS qui flotte ne compte rien", () =>
{
    var tracker = new SpeedTracker();
    var random = new Random(3);

    for (var t = 0; t < 3600; t++)
    {
        tracker.Add(Fix(t, random.NextDouble() * 6 - 3, random.NextDouble() * 6 - 3, random.NextDouble() * 0.25));
    }

    Equal(0.0, tracker.Trip);
    Equal(0.0, tracker.Speed);
    Equal(null, tracker.Course);
});

await Test("Compteur : écran éteint, saut, position vague ou en désordre ne comptent pas", () =>
{
    var tracker = new SpeedTracker();
    tracker.Add(Fix(0, 0, 0, 5));
    tracker.Add(Fix(2, 10, 0, 5));
    Near(10, tracker.Trip, 0.01);

    tracker.Interrupt();
    Equal(null, tracker.Speed);
    Equal(TrackChange.Segment, tracker.Add(Fix(5, 3000, 0, 5)));
    Near(10, tracker.Trip, 0.01);

    Equal(TrackChange.Segment, tracker.Add(Fix(60, 5000, 0, 5)));
    Equal(TrackChange.Segment, tracker.Add(Fix(61, 9000, 0, 5)));
    Near(10, tracker.Trip, 0.01);

    Equal(TrackChange.None, tracker.Add(Fix(62, 9900, 0, null, 800)));
    Near(5, tracker.Speed!.Value, 0.001);
    Equal(TrackChange.None, tracker.Add(Fix(61, 9100, 0, 5)));
    Equal(TrackChange.Point, tracker.Add(Fix(63, 9010, 0, 5)));
    Near(20, tracker.Trip, 0.01);

    tracker.Add(Fix(90, 9900, 0, null, 800));
    Equal(null, tracker.Speed);
});

await Test("Compteur : cap déduit du trajet quand le GPS donne zéro, vitesse tue à l'arrêt", () =>
{
    var tracker = new SpeedTracker();

    for (var t = 0; t < 30; t++)
    {
        tracker.Add(Fix(t, 5.0 * t, -5.0 * t, 7.3, 4, 0));
    }

    Near(315, tracker.Course!.Value, 1);
    Near(7.3, tracker.Maximum, 0.001);
    var trip = tracker.Trip;

    for (var t = 30; t < 60; t++)
    {
        tracker.Add(Fix(t, 145 + t % 2, -145));
    }

    Equal(0.0, tracker.Speed);
    Equal(null, tracker.Course);
    Equal(trip, tracker.Trip);
});

await Test("Compteur : un pic de vitesse sans déplacement ne fait pas un maximum", () =>
{
    var tracker = new SpeedTracker();

    // Vu sur un vrai téléphone : plusieurs nœuds annoncés au démarrage, sur place.
    foreach (var (t, speed) in new[] { (0, 4.5), (1, 4.4), (2, 4.5), (3, 4.6), (4, 4.5), (5, 0.0) })
    {
        tracker.Add(Fix(t, t % 2, 0, speed));
    }

    Equal(0.0, tracker.Maximum);

    // En route : un pic isolé non plus.
    for (var t = 6; t < 30; t++)
    {
        tracker.Add(Fix(t, 5.0 * (t - 5), 0, t == 20 ? 12 : 5));
    }

    Near(5, tracker.Maximum, 0.001);
});

await Test("Coordonnées : degrés et minutes décimales", () =>
{
    Equal("47°28,924' N   3°07,051' W", Coordinates.Format(47 + 28.924 / 60, -(3 + 7.051 / 60), french));
    Equal("48°00,000' S   0°00,000' E", Coordinates.Format(-47.99999999, 0, french));
    Equal("16°13.500' N   61°32.700' W", Coordinates.Format(16.225, -61.545, CultureInfo.GetCultureInfo("en-GB")));
});

string Release(string tag, bool trial = true, bool draft = false, string file = "InstantMaree.apk", string root = "https://github.com/ben240374/InstantMaree/releases/download/") =>
    $$"""{"tag_name":"{{tag}}","draft":{{(draft ? "true" : "false")}},"prerelease":{{(trial ? "true" : "false")}},"assets":[{"name":"01.png","browser_download_url":"{{root}}x/01.png"},{"name":"{{file}}","browser_download_url":"{{root}}{{tag}}/{{file}}"}]}""";

await Test("Mises à jour : la plus récente, essais seulement à défaut de version définitive", async () =>
{
    var current = new Version(1, 4, 0);
    Equal(null, AppReleaseClient.Newer("[]", current));
    Equal(null, AppReleaseClient.Newer($"[{Release("v1.4.0-essai.20")},{Release("v1.3.0-essai.19")}]", current));

    var found = AppReleaseClient.Newer($"[{Release("v1.10.0-essai.30")},{Release("v1.9.0-essai.29")}]", current)!;
    Equal(new Version(1, 10, 0), found.Version);
    True(found.IsTrial);
    Equal("https://github.com/ben240374/InstantMaree/releases/download/v1.10.0-essai.30/InstantMaree.apk", found.Download.AbsoluteUri);

    // Préversion nommée par son seul numéro : proposée, avec l'avertissement de désinstallation.
    found = AppReleaseClient.Newer($"[{Release("v1.6.0")},{Release("v1.5.0-essai.27")}]", current)!;
    Equal(new Version(1, 6, 0), found.Version);
    True(found.IsTrial);

    found = AppReleaseClient.Newer($"[{Release("v2.0.0-essai.40")},{Release("v1.5.0", trial: false)}]", new Version(1, 4))!;
    Equal(new Version(1, 5, 0), found.Version);
    True(!found.IsTrial);
    Equal(null, AppReleaseClient.Newer($"[{Release("v2.0.0-essai.40")},{Release("v1.4", trial: false)}]", current));

    // Brouillon, essai raté, version sans APK ou fichier venu d'ailleurs : rien.
    Equal(null, AppReleaseClient.Newer($"[{Release("v3.0.0", draft: true)},{Release("echec-41")},{Release("v3.0.0", file: "notes.txt")},{Release("v3.0.0", root: "https://exemple.org/")}]", current));

    var api = new FakeApi { Body = $"[{Release("v1.5.0", trial: false)}]" };
    Equal(new Version(1, 5, 0), (await new AppReleaseClient(new HttpClient(api)).FindNewerAsync(current))!.Version);
    Equal("https://api.github.com/repos/ben240374/InstantMaree/releases?per_page=20", api.Address);
    Equal(null, api.Authorization);
});

await Test("Compteur : vitesse déduite des positions si le GPS ne la donne pas", () =>
{
    var tracker = new SpeedTracker();
    tracker.Add(Fix(0, 0, 0));
    Equal(null, tracker.Speed);
    tracker.Add(Fix(2, 0, -12));
    Near(6, tracker.Speed!.Value, 0.01);
    Near(270, tracker.Course!.Value, 0.5);
    tracker.ResetTrip();
    Equal(0.0, tracker.Trip);
    Equal(0.0, tracker.Maximum);
    Equal(0, tracker.Track.Count);
    Near(12, tracker.Odometer, 0.01);
    Equal(TrackChange.Segment, tracker.Add(Fix(3, 0, -18)));
});

await Test("Compteur : long trajet, tracé allégé et distance intacte", () =>
{
    var tracker = new SpeedTracker();
    var all = 0;

    for (var t = 0; t <= 10_000; t++)
    {
        all += tracker.Add(Fix(t, 0, 7.0 * t, 7)) == TrackChange.All ? 1 : 0;
    }

    True(all > 0);
    True(tracker.Track.Sum(s => s.Count) <= 3000);
    Near(70_000, tracker.Trip, 20);
});

await Test("Direction en haut : lissée, figée à l'arrêt, juste autour du nord", () =>
{
    var filter = new HeadingFilter();
    True(!filter.Add(90, 0.2));
    Equal(null, filter.Heading);
    True(filter.Add(350, 3));
    Near(350, filter.Heading!.Value, 0.001);

    // De 350° à 10° par le nord, jamais par le sud.
    for (var i = 0; i < 20; i++)
    {
        filter.Add(10, 3);
        True(filter.Heading >= 350 || filter.Heading <= 10.001, $"{filter.Heading}");
    }

    Near(10, filter.Heading!.Value, 2);

    // Un cap qui oscille de quelques degrés laisse la carte tranquille.
    var turns = Enumerable.Range(0, 60).Count(i => filter.Add(10 + (i % 2 == 0 ? 3 : -3), 3));
    True(turns <= 2, $"{turns}");

    var held = filter.Heading;
    True(!filter.Add(200, 0.1));
    True(!filter.Add(null, 5));
    Equal(held, filter.Heading);
});

await Test("Direction à l'arrêt : la boussole prend le relais, le GPS la reprend en marche", () =>
{
    var filter = new HeadingFilter();
    True(filter.AddCompass(90));
    Near(90, filter.Heading!.Value, 0.001);

    // Un tour complet sur soi-même est suivi, à quelques degrés de retard près.
    for (var angle = 90; angle <= 450; angle += 5)
    {
        filter.AddCompass(angle % 360);
        True(Math.Abs(Math.IEEERemainder(filter.Heading!.Value - angle, 360)) < 15, $"{angle} : {filter.Heading}");
    }

    // En marche, la boussole ne compte plus, même à une allure hésitante.
    True(filter.Add(200, 1.0));
    True(filter.IsMoving);
    Near(200, filter.Heading!.Value, 0.001);
    True(!filter.AddCompass(20));
    filter.Add(200, 0.5);
    True(filter.IsMoving);

    // Arrêt, puis GPS perdu : elle reprend la main aussitôt.
    filter.Add(200, 0.1);
    True(!filter.IsMoving && filter.AddCompass(20));
    Near(20, filter.Heading!.Value, 0.001);
    filter.Add(200, 3);
    filter.Rest();
    True(filter.AddCompass(20));
});

await Test("Boussole : à plat, incliné, debout et couché, la même direction", () =>
{
    foreach (var heading in new[] { 0.0, 45, 135, 200, 300 })
    {
        foreach (var tilt in new[] { 0.0, 30, 60, 90 })
        {
            // Haut de l'écran, puis dos de l'appareil, dans le repère est, nord, haut.
            var (sh, ch) = Math.SinCos(heading * Math.PI / 180);
            var (st, ct) = Math.SinCos(tilt * Math.PI / 180);
            double[] up = [sh * ct, ch * ct, st], face = [-sh * st, -ch * st, ct];
            double[] right = [up[1] * face[2] - up[2] * face[1], up[2] * face[0] - up[0] * face[2], up[0] * face[1] - up[1] * face[0]];
            double[] Minus(double[] v) => [-v[0], -v[1], -v[2]];

            // Axes X et Y de l'appareil selon la façon dont l'écran est tourné.
            foreach (var (turns, x, y) in new[] { (0, right, up), (1, up, Minus(right)), (2, Minus(right), Minus(up)), (3, Minus(up), right) })
            {
                float[] matrix = [(float)x[0], (float)y[0], (float)face[0], (float)x[1], (float)y[1], (float)face[1], (float)x[2], (float)y[2], (float)face[2]];
                var found = DeviceCompass.Heading(matrix, turns)!.Value;
                True(Math.Abs(Math.IEEERemainder(found - heading, 360)) < 0.01, $"{heading}° incliné de {tilt}°, écran {turns} : {found}");
            }
        }
    }
});

await Test("Cadran : agrandi sous la vitesse choisie, sans va-et-vient", () =>
{
    var dial = new SpeedDial();
    string Follow(SpeedUnit unit, int level, params double?[] speeds) => string.Join(' ', speeds.Select(speed => dial.Scale(speed, unit, level)));

    Equal("10 10 10 80 80 80 10 10", Follow(SpeedUnit.KilometersPerHour, 1, null, 0, 9.9, 10, 9.5, 9, 8.9, 9.9));
    True(dial.IsEnlarged);
    Equal("80 80 80", Follow(SpeedUnit.KilometersPerHour, 0, 0, 6, 79));
    True(!dial.IsEnlarged);
    Equal("30 80 160 120 80 30", Follow(SpeedUnit.KilometersPerHour, 4, 20, 50, 130, 75, 60, 20));

    // En voiture : l'échelle monte puis redescend, avec une marge avant de revenir.
    Equal("40 40 80 80 120 120 160 160 160 120 120 80 80 40", Follow(SpeedUnit.KilometersPerHour, 5, 0, 39, 50, 80, 81, 120, 121, 130, 110, 107, 73, 71, 37, 35));
    Equal("480", Follow(SpeedUnit.KilometersPerHour, 5, 900));
    Equal("20 40 60 80", Follow(SpeedUnit.Knots, 5, 19, 21, 50, 70));
    Equal("25 50 75 100", Follow(SpeedUnit.MilesPerHour, 5, 24, 30, 60, 81));
    Equal("5 5 40", Follow(SpeedUnit.Knots, 1, 3, 4.9, 5));

    // GPS perdu : le cadran reste comme il est.
    Equal("40 40 5 5", Follow(SpeedUnit.Knots, 1, 6, null, 2, null));
    Equal("40", Follow(SpeedUnit.Knots, 2, 12));
    Equal("8", Follow(SpeedUnit.Knots, 2, 4));
    Equal("50 5", Follow(SpeedUnit.MilesPerHour, 1, 12, 3));
});

await Test("Vitesse limite : bornée par le cadran agrandi, sans dérive d'une unité à l'autre", () =>
{
    var (kmh, knots, mph) = (SpeedUnit.KilometersPerHour, SpeedUnit.Knots, SpeedUnit.MilesPerHour);
    Equal(6, SpeedDial.SpeedLimit(SpeedDial.UsualLimit, kmh, 1));
    Equal(3, SpeedDial.SpeedLimit(SpeedDial.UsualLimit, knots, 1));
    Equal(4, SpeedDial.SpeedLimit(SpeedDial.UsualLimit, mph, 1));

    Equal(20, SpeedDial.SpeedLimit(25, kmh, 3));
    Equal(25, SpeedDial.SpeedLimit(25, kmh, 5));
    Equal(40, SpeedDial.SpeedLimit(90, kmh, 5));
    Equal(0, SpeedDial.SpeedLimit(0, kmh, 5));
    Equal(25, SpeedDial.SpeedLimit(25, kmh, 0));

    foreach (var unit in new[] { kmh, knots, mph })
    {
        for (var level = 1; level < SpeedDial.Levels; level++)
        {
            for (var limit = 0; limit <= SpeedDial.Limit(unit, level); limit++)
            {
                Equal(limit, SpeedDial.SpeedLimit(SpeedDial.ToKilometersPerHour(limit, unit), unit, level));
            }
        }
    }
});

await Test("Demi-cadran : dans la surface, graduations rondes, rouge au-delà de la vitesse limite", () =>
{
    foreach (var scale in new[] { 5, 8, 10, 15, 20, 25, 30, 40, 50, 60, 75, 80, 100, 120, 150, 160, 200, 240, 300, 320, 480 })
    {
        var reading = new SpeedReading(scale * 0.7, scale, "NŒUDS", "cap 312° NO", "6,8 NM", "12 345 NM", "max 18,6", french, scale <= 30 ? scale * 0.6 : scale == 40 ? 40 : null);

        foreach (var (w, h) in new[] { (412.0, 412 * SpeedScene.Ratio), (440.0, 440 * SpeedScene.Ratio), (300.0, 200.0) })
        {
            var shapes = SpeedScene.Build(reading, w, h);
            True(shapes.OfType<DialLine>().All(l => Math.Min(l.X1, l.X2) >= 0 && Math.Max(l.X1, l.X2) <= w && Math.Max(l.Y1, l.Y2) <= h && Math.Min(l.Y1, l.Y2) >= 0), "trait hors surface");
            True(shapes.OfType<DialText>().All(t => t.X > 0 && t.X < w && t.Y > 0 && t.Y < h), "texte hors surface");
            var numbers = shapes.OfType<DialText>().Where(t => t.Color == "#CFE0E8").Select(t => int.TryParse(t.Value, out var n) ? n : -1).Where(n => n >= 0).ToList();
            Equal(0, numbers[0]);
            Equal(scale, numbers[^1]);
            True(numbers.Zip(numbers.Skip(1)).All(pair => pair.Second - pair.First == numbers[1]), $"chiffres irréguliers : {scale}");
        }
    }

    int Reds(double speed) => SpeedScene.Build(new SpeedReading(speed, 10, "KM/H", "", "", "", "", french, 6), 412, 243)
        .OfType<DialLine>().Count(l => l.Color == "#FF5A4F");

    // Le repère seul jusqu'à 6,0 affiché ; l'arc entier au-delà.
    Equal(1, Reds(0));
    Equal(1, Reds(6.04));
    True(Reds(6.1) > 30);
    True(SpeedScene.Build(new SpeedReading(null, 40, "", "", "", "", "", french), 412, 243).OfType<DialText>().Any(t => t.Value == "–"));
});

await Test("Impression : coefficients de 100 et plus en rouge foncé", () =>
{
    TideEvent[] big = [new(Utc("2027-01-23T06:00"), 12.8, true, 100), new(Utc("2027-01-23T18:20"), 12.5, true, 99)];
    var html = Printed(bessin, [new TideDay(new DateOnly(2027, 1, 23), big, null)]);
    True(html.Contains("<span class=\"strong\">100</span> / 99</td>"), "coefficient non signalé");
});

Console.WriteLine(failures == 0 ? "\nTous les tests passent." : $"\n{failures} test(s) en échec.");
return failures == 0 ? 0 : 1;

// ---------------------------------------------------------------- Outils

async Task Test(string name, Delegate body)
{
    try
    {
        if (body.DynamicInvoke() is Task task)
        {
            await task;
        }

        Console.WriteLine($"  ok     {name}");
    }
    catch (Exception exception)
    {
        failures++;
        Console.WriteLine($"  ÉCHEC  {name}\n         {(exception.InnerException ?? exception).Message}");
    }
}

static void Close(string expected, DateTimeOffset? actual, TimeZoneInfo zone)
{
    var found = TimeZoneInfo.ConvertTime(actual ?? throw new Exception($"attendu {expected}, obtenu rien"), zone).TimeOfDay;
    True((found - TimeSpan.Parse(expected, CultureInfo.InvariantCulture)).Duration() <= TimeSpan.FromMinutes(2), $"attendu {expected}, obtenu {found}");
}

string Printed(TidePort port, IReadOnlyList<TideDay> days) => CalendarHtml.Build(port, days, new CalendarLabels(
    "Calendrier des marées", "Date", "marée haute", "marée basse", "Coef.", "Lune", phase => phase.ToString(), "Source", "Avertissement", french));

static void Equal<T>(T expected, T actual)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
    {
        throw new Exception($"attendu « {expected} », obtenu « {actual} »");
    }
}

static void Near(double expected, double actual, double tolerance = 1e-9) =>
    True(Math.Abs(expected - actual) <= tolerance, $"attendu {expected}, obtenu {actual}");

static void True(bool condition, string message = "condition fausse")
{
    if (!condition)
    {
        throw new Exception(message);
    }
}

static DateTimeOffset Utc(string text) =>
    DateTimeOffset.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);

static string Hours(IEnumerable<TideMark> marks, TidePort port) =>
    string.Join(' ', marks.Select(m => DialScene.LocalHour(m.Time, port.TimeZone)));

RepositoryUnderTest RepositoryIn(FakeApi api, string? key, DateTimeOffset now, out string folder)
{
    folder = Path.Combine(Path.GetTempPath(), "instantmaree-" + Guid.NewGuid().ToString("N"));
    var clock = new FakeClock { Now = now };
    api.DefaultBody = Sample;
    return new(new TideRepository(new FrenchTideClient(new HttpClient(api)), () => Task.FromResult(key), folder, clock), clock);
}

RepositoryUnderTest Repository(FakeApi api, string? key, DateTimeOffset now) => RepositoryIn(api, key, now, out _);

void RenderSamples(string folder)
{
    Directory.CreateDirectory(folder);
    var ostend = PortCatalog.Default;
    var now = Utc("2026-12-27T14:05");
    var de = new DialLabels("HOCHWASSER", "NIEDRIGWASSER", "Koeff.", CultureInfo.GetCultureInfo("de-DE"),
        "Hoch in {0}", "Hoch vor {0}", "Tief in {0}", "Tief vor {0}");
    Save("bessin-fr", DialScene.Build(TideClock.At(events, now), 1000, 1000, bessin.TimeZone, 2, labels));
    Save("oostende-de", DialScene.Build(TideClock.At(BelgianTides.For(ostend), Utc("2027-03-20T09:00")), 1000, 1000, ostend.TimeZone, 1, de));
    foreach (var (n, t) in new[] { ("a", "2026-12-27T08:55"), ("b", "2026-12-27T11:35"), ("c", "2026-12-27T12:10"), ("d", "2026-12-27T17:40") })
    {
        Save("fleche-" + n, DialScene.Build(TideClock.At(events, Utc(t)), 1000, 1000, bessin.TimeZone, 2, labels));
    }

    foreach (var (n, speed, scale, port) in new[] { ("port-lent", 5.2, 10, 6.0), ("port-vite", 7.4, 10, 6.0), ("port-noeuds", 2.8, 5, 3.0), ("limite-25", 26.3, 40, 25), ("limite-40", 32, 40, 40), ("route-90", 90, 120, 0), ("route-130", 130, 160, 0), ("tres-vite", 210, 240, 0) })
    {
        Save(n, SpeedScene.Build(new SpeedReading(speed, scale, scale == 5 ? "NŒUDS ▾" : "KM/H ▾", "cap 312° NO", "1,2 km", "128 km", "max 18,6", french, port > 0 ? port : null), 1000, 1000 * SpeedScene.Ratio));
    }

    Save("vitesse", SpeedScene.Build(new SpeedReading(14.2, 40, "NŒUDS ▾", "cap 312° NO", "6,8 NM", "128 NM", "max 18,6", french), 1000, 1000 * SpeedScene.Ratio));
    Save("jour", DayScene.Build(BelgianTides.For(ostend), new DateOnly(2026, 12, 28), Utc("2026-12-28T09:30"), 1000, 600, ostend, french));

    foreach (var angle in new[] { 40.0, 112, 178, 230, 300 })
    {
        Save($"lune-{angle}", [new DialDisc(500, 500, 400, "#D8D0C4", null, "#D8D0C4"), .. MoonScene.Shadow(angle, 500, 500, 400)]);
    }

    Save("phases", [.. MoonScene.Stars(1000, 1000), .. Enumerable.Range(0, 8).SelectMany(i => MoonScene.Icon((MoonPhaseName)i, 100 + 115 * i, 500, 45))]);
    File.WriteAllText(Path.Combine(folder, "calendrier.html"), Printed(ostend, TideDays.Calendar(BelgianTides.For(ostend), new DateOnly(2026, 12, 27), ostend)));
    Save("vide", DialScene.Build(null, 1000, 1000, bessin.TimeZone, 2, labels));

    void Save(string name, IReadOnlyList<DialShape> shapes) => File.WriteAllText(Path.Combine(folder, name + ".svg"), ToSvg(shapes, 1000));
}

static string ToSvg(IReadOnlyList<DialShape> shapes, int size)
{
    var svg = new StringBuilder();
    var id = 0;
    string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
    string Gradient(string top, string? middle, string bottom, bool diagonal)
    {
        id++;
        svg.Append($"<linearGradient id='g{id}' x1='0' y1='0' x2='{(diagonal ? 1 : 0)}' y2='1'><stop offset='0' stop-color='{top}'/>");
        svg.Append(middle is null ? "" : $"<stop offset='.5' stop-color='{middle}'/>").Append($"<stop offset='1' stop-color='{bottom}'/></linearGradient>");
        return $"url(#g{id})";
    }

    foreach (var shape in shapes)
    {
        switch (shape)
        {
            case DialDisc d:
                var fill = Gradient(d.Top, d.Middle, d.Bottom, d.Diagonal);
                svg.Append($"<circle cx='{N(d.X)}' cy='{N(d.Y)}' r='{N(d.Radius)}' fill='{fill}'/>");
                break;
            case DialSea s:
                var sea = Gradient(s.Top, null, s.Bottom, false);
                svg.Append($"<clipPath id='c{id}'><circle cx='{N(s.ClipX)}' cy='{N(s.ClipY)}' r='{N(s.ClipRadius)}'/></clipPath>");
                svg.Append($"<polygon clip-path='url(#c{id})' fill='{sea}' opacity='{N(s.Opacity)}' points='{string.Join(' ', s.Points.Select(p => N(p.X) + "," + N(p.Y)))}'/>");
                break;
            case DialLine l:
                svg.Append($"<line x1='{N(l.X1)}' y1='{N(l.Y1)}' x2='{N(l.X2)}' y2='{N(l.Y2)}' stroke='{l.Color}' stroke-width='{N(l.Width)}' stroke-opacity='{N(l.Opacity)}' stroke-linecap='round'/>");
                break;
            case DialPolygon p:
                svg.Append($"<polygon fill='{p.Color}' opacity='{N(p.Opacity)}' points='{string.Join(' ', p.Points.Select(q => N(q.X) + "," + N(q.Y)))}'/>");
                break;
            case DialText t:
                var weight = t.Weight switch { DialWeight.Bold => 700, DialWeight.SemiBold => 600, _ => 500 };
                svg.Append($"<text x='{N(t.X)}' y='{N(t.Y)}' font-size='{N(t.Size)}' fill='{t.Color}' font-weight='{weight}' opacity='{N(t.Opacity)}' text-anchor='middle' transform='rotate({N(t.Angle)} {N(t.X)} {N(t.Y)})'{(t.Halo is null ? "" : $" stroke='{t.Halo}' stroke-width='{N(t.Size * 0.2)}' paint-order='stroke' stroke-linejoin='round'")}>{SecurityElement.Escape(t.Value)}</text>");
                break;
        }
    }

    return $"<svg xmlns='http://www.w3.org/2000/svg' width='{size}' height='{size}' font-family='Montserrat'><rect width='100%' height='100%' fill='#13233C'/>{svg}</svg>";
}

internal sealed record RepositoryUnderTest(TideRepository Repo, FakeClock Clock);

internal sealed class FakeClock : TimeProvider
{
    public DateTimeOffset Now { get; set; }

    public override DateTimeOffset GetUtcNow() => Now;
}

internal sealed class FakeApi : HttpMessageHandler
{
    public int Calls { get; private set; }

    public string? Address { get; private set; }

    public string? Authorization { get; private set; }

    public HttpStatusCode Status { get; init; } = HttpStatusCode.OK;

    public string? Body { get; init; }

    public string DefaultBody { get; set; } = "";

    public Exception? Failure { get; set; }

    /// <summary>Réponse selon l'adresse ; null donne une erreur 500.</summary>
    public Func<string, string?>? Route { get; init; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Calls++;
        Address = request.RequestUri!.AbsoluteUri;
        Authorization = request.Headers.Authorization?.ToString();

        if (Failure is null && Route is not null)
        {
            var body = Route(Address);
            return Task.FromResult(new HttpResponseMessage(body is null ? HttpStatusCode.InternalServerError : HttpStatusCode.OK) { Content = new StringContent(body ?? "") });
        }

        return Failure is null
            ? Task.FromResult(new HttpResponseMessage(Status) { Content = new StringContent(Body ?? DefaultBody) })
            : Task.FromException<HttpResponseMessage>(Failure);
    }
}
