using System.Globalization;
using InstantMaree.Core;

namespace InstantMaree.App.Services;

public sealed record AppLanguage(string Code, string Name, CultureInfo Culture);

/// <summary>
/// Traductions. Une table en C# plutôt que des .resx : une langue de plus tient en
/// une colonne. Les vues lisent {DynamicResource L_...}, mis à jour dès que la langue
/// change ; le code appelle Get().
/// </summary>
public static class Localizer
{
    private const string LanguageKey = "language";

    /// <summary>L'ordre est celui des colonnes de la table.</summary>
    public static IReadOnlyList<AppLanguage> Languages { get; } =
    [
        new("fr", "Français", CultureInfo.GetCultureInfo("fr-BE")),
        new("en", "English", CultureInfo.GetCultureInfo("en-GB")),
        new("de", "Deutsch", CultureInfo.GetCultureInfo("de-DE")),
        new("nl", "Nederlands", CultureInfo.GetCultureInfo("nl-BE")),
        new("es", "Español", CultureInfo.GetCultureInfo("es-ES")),
        new("it", "Italiano", CultureInfo.GetCultureInfo("it-IT")),
    ];

    private static readonly Dictionary<string, string[]> Table = new(StringComparer.Ordinal)
    {
        ["HighTide"] = ["MARÉE HAUTE", "HIGH TIDE", "HOCHWASSER", "HOOGWATER", "PLEAMAR", "ALTA MAREA"],
        ["LowTide"] = ["MARÉE BASSE", "LOW TIDE", "NIEDRIGWASSER", "LAAGWATER", "BAJAMAR", "BASSA MAREA"],
        ["Coef"] = ["coef.", "coef.", "Koeff.", "coëff.", "coef.", "coeff."],

        ["Tide"] = ["Marée", "Tide", "Tide", "Getij", "Marea", "Marea"],
        ["Rising"] = ["Montante", "Rising", "Steigend", "Stijgend", "Subiendo", "Crescente"],
        ["Falling"] = ["Descendante", "Falling", "Fallend", "Dalend", "Bajando", "Calante"],
        ["Height"] = ["Hauteur", "Height", "Höhe", "Hoogte", "Altura", "Altezza"],
        ["HighIn"] = ["Haute dans {0}", "High in {0}", "Hoch in {0}", "Hoog over {0}", "Alta en {0}", "Alta tra {0}"],
        ["HighAgo"] = ["Haute il y a {0}", "High {0} ago", "Hoch vor {0}", "Hoog sinds {0}", "Alta hace {0}", "Alta da {0}"],
        ["LowIn"] = ["Basse dans {0}", "Low in {0}", "Tief in {0}", "Laag over {0}", "Baja en {0}", "Bassa tra {0}"],
        ["LowAgo"] = ["Basse il y a {0}", "Low {0} ago", "Tief vor {0}", "Laag sinds {0}", "Baja hace {0}", "Bassa da {0}"],
        ["MyPorts"] = ["Mes ports", "My ports", "Meine Häfen", "Mijn havens", "Mis puertos", "I miei porti"],
        ["Shown"] = ["affiché", "shown", "angezeigt", "getoond", "en pantalla", "mostrato"],
        ["AllPorts"] = ["Choisir un port", "Choose a port", "Hafen wählen", "Haven kiezen", "Elegir un puerto", "Scegli un porto"],
        ["Belgium"] = ["Belgique", "Belgium", "Belgien", "België", "Bélgica", "Belgio"],
        ["France"] = ["France", "France", "Frankreich", "Frankrijk", "Francia", "Francia"],
        ["Search"] = ["Rechercher un port", "Search for a port", "Hafen suchen", "Haven zoeken", "Buscar un puerto", "Cerca un porto"],
        ["Favorite"] = ["Ajouter ou retirer des favoris", "Add to or remove from favourites", "Favorit hinzufügen oder entfernen", "Toevoegen aan of verwijderen uit favorieten", "Añadir o quitar de favoritos", "Aggiungi o rimuovi dai preferiti"],
        ["Settings"] = ["Réglages", "Settings", "Einstellungen", "Instellingen", "Ajustes", "Impostazioni"],
        ["Disclaimer"] =
        [
            "Prédictions indicatives, sans l'effet du vent ni de la pression. Ne pas utiliser pour la navigation.",
            "Indicative predictions, without the effect of wind or pressure. Not for navigation.",
            "Unverbindliche Vorhersagen ohne Wind- und Luftdruckeinfluss. Nicht für die Navigation.",
            "Indicatieve voorspellingen, zonder invloed van wind of luchtdruk. Niet voor navigatie.",
            "Predicciones orientativas, sin el efecto del viento ni de la presión. No usar para la navegación.",
            "Previsioni indicative, senza l'effetto di vento e pressione. Non usare per la navigazione.",
        ],

        ["TabClock"] = ["Horloge", "Clock", "Uhr", "Klok", "Reloj", "Orologio"],
        ["TabDay"] = ["Jour", "Day", "Tag", "Dag", "Día", "Giorno"],
        ["TabMonth"] = ["30 jours", "30 days", "30 Tage", "30 dagen", "30 días", "30 giorni"],
        ["TabMoon"] = ["Lune", "Moon", "Mond", "Maan", "Luna", "Luna"],
        ["TabMap"] = ["Carte", "Map", "Karte", "Kaart", "Mapa", "Mappa"],
        ["Today"] = ["Aujourd'hui", "Today", "Heute", "Vandaag", "Hoy", "Oggi"],
        ["PreviousDay"] = ["Jour précédent", "Previous day", "Vorheriger Tag", "Vorige dag", "Día anterior", "Giorno precedente"],
        ["NextDay"] = ["Jour suivant", "Next day", "Nächster Tag", "Volgende dag", "Día siguiente", "Giorno successivo"],
        ["HighName"] = ["Marée haute", "High tide", "Hochwasser", "Hoogwater", "Pleamar", "Alta marea"],
        ["LowName"] = ["Marée basse", "Low tide", "Niedrigwasser", "Laagwater", "Bajamar", "Bassa marea"],
        ["NoTides"] = ["Pas de marées disponibles pour cette date.", "No tides available for this date.", "Keine Gezeiten für dieses Datum verfügbar.", "Geen getijden beschikbaar voor deze datum.", "No hay mareas disponibles para esta fecha.", "Nessuna marea disponibile per questa data."],
        ["CalendarTitle"] = ["Calendrier des marées", "Tide calendar", "Gezeitenkalender", "Getijdenkalender", "Calendario de mareas", "Calendario delle maree"],
        ["Print"] = ["Imprimer", "Print", "Drucken", "Afdrukken", "Imprimir", "Stampa"],
        ["PrintFailed"] = ["L'impression n'est pas disponible sur cet appareil.", "Printing is not available on this device.", "Drucken ist auf diesem Gerät nicht verfügbar.", "Afdrukken is niet beschikbaar op dit toestel.", "La impresión no está disponible en este dispositivo.", "La stampa non è disponibile su questo dispositivo."],
        ["Date"] = ["Date", "Date", "Datum", "Datum", "Fecha", "Data"],
        ["Moonrise"] = ["Lever de la Lune", "Moonrise", "Mondaufgang", "Maansopkomst", "Salida de la Luna", "Sorgere della Luna"],
        ["Moonset"] = ["Coucher de la Lune", "Moonset", "Monduntergang", "Maansondergang", "Puesta de la Luna", "Tramonto della Luna"],
        ["Sunrise"] = ["Lever du Soleil", "Sunrise", "Sonnenaufgang", "Zonsopkomst", "Salida del Sol", "Alba"],
        ["Sunset"] = ["Coucher du Soleil", "Sunset", "Sonnenuntergang", "Zonsondergang", "Puesta del Sol", "Tramonto"],
        ["NextPhases"] = ["Prochaines phases", "Next phases", "Nächste Phasen", "Volgende fasen", "Próximas fases", "Prossime fasi"],
        ["NewMoon"] = ["Nouvelle lune", "New moon", "Neumond", "Nieuwe maan", "Luna nueva", "Luna nuova"],
        ["WaxingCrescent"] = ["Premier croissant", "Waxing crescent", "Zunehmende Sichel", "Wassende sikkel", "Luna creciente", "Luna crescente"],
        ["FirstQuarter"] = ["Premier quartier", "First quarter", "Erstes Viertel", "Eerste kwartier", "Cuarto creciente", "Primo quarto"],
        ["WaxingGibbous"] = ["Gibbeuse croissante", "Waxing gibbous", "Zunehmender Mond", "Wassende maan", "Gibosa creciente", "Gibbosa crescente"],
        ["FullMoon"] = ["Pleine lune", "Full moon", "Vollmond", "Volle maan", "Luna llena", "Luna piena"],
        ["WaningGibbous"] = ["Gibbeuse décroissante", "Waning gibbous", "Abnehmender Mond", "Afnemende maan", "Gibosa menguante", "Gibbosa calante"],
        ["LastQuarter"] = ["Dernier quartier", "Last quarter", "Letztes Viertel", "Laatste kwartier", "Cuarto menguante", "Ultimo quarto"],
        ["WaningCrescent"] = ["Dernier croissant", "Waning crescent", "Abnehmende Sichel", "Afnemende sikkel", "Luna menguante", "Luna calante"],
        ["TabWeather"] = ["Météo", "Weather", "Wetter", "Weer", "Tiempo", "Meteo"],
        ["WindGusts"] = ["Vent / rafales", "Wind / gusts", "Wind / Böen", "Wind / stoten", "Viento / rachas", "Vento / raffiche"],
        ["Wind"] = ["Vent", "Wind", "Wind", "Wind", "Viento", "Vento"],
        ["Gusts"] = ["Rafales", "Gusts", "Böen", "Windstoten", "Rachas", "Raffiche"],
        ["Rain"] = ["Pluie", "Rain", "Regen", "Regen", "Lluvia", "Pioggia"],
        ["Waves"] = ["Vagues", "Waves", "Wellen", "Golven", "Olas", "Onde"],
        ["Swell"] = ["Houle", "Swell", "Dünung", "Deining", "Mar de fondo", "Mare lungo"],
        ["WavesSwell"] = ["Vagues (houle)", "Waves (swell)", "Wellen (Dünung)", "Golven (deining)", "Olas (de fondo)", "Onde (lunghe)"],
        ["Updated"] = ["Prévision reçue à {0}", "Forecast received at {0}", "Vorhersage empfangen um {0}", "Voorspelling ontvangen om {0}", "Previsión recibida a las {0}", "Previsione ricevuta alle {0}"],
        ["NoWeather"] = ["Météo indisponible : pas de connexion ou service en panne. Nouvel essai automatique.", "Weather unavailable: no connection or service down. Retrying automatically.", "Wetter nicht verfügbar: keine Verbindung oder Dienst gestört. Neuer Versuch folgt automatisch.", "Weer niet beschikbaar: geen verbinding of storing. Automatisch opnieuw geprobeerd.", "Tiempo no disponible: sin conexión o servicio caído. Se reintentará automáticamente.", "Meteo non disponibile: nessuna connessione o servizio guasto. Nuovo tentativo automatico."],
        ["WeatherNote"] = ["Météo : Open-Meteo.com. Prévisions indicatives, à ne pas utiliser pour la navigation.", "Weather: Open-Meteo.com. Indicative forecasts, not for navigation.", "Wetter: Open-Meteo.com. Unverbindliche Vorhersagen, nicht für die Navigation.", "Weer: Open-Meteo.com. Indicatieve voorspellingen, niet voor navigatie.", "Tiempo: Open-Meteo.com. Previsiones orientativas, no usar para la navegación.", "Meteo: Open-Meteo.com. Previsioni indicative, da non usare per la navigazione."],
        ["Clear"] = ["Dégagé", "Clear", "Klar", "Helder", "Despejado", "Sereno"],
        ["PartlyCloudy"] = ["Éclaircies", "Partly cloudy", "Teilweise bewölkt", "Halfbewolkt", "Parcialmente nublado", "Parzialmente nuvoloso"],
        ["Cloudy"] = ["Couvert", "Cloudy", "Bedeckt", "Bewolkt", "Cubierto", "Coperto"],
        ["Fog"] = ["Brouillard", "Fog", "Nebel", "Mist", "Niebla", "Nebbia"],
        ["Drizzle"] = ["Bruine", "Drizzle", "Nieselregen", "Motregen", "Llovizna", "Pioviggine"],
        ["RainFall"] = ["Pluie", "Rain", "Regen", "Regen", "Lluvia", "Pioggia"],
        ["Showers"] = ["Averses", "Showers", "Schauer", "Buien", "Chubascos", "Rovesci"],
        ["Snow"] = ["Neige", "Snow", "Schnee", "Sneeuw", "Nieve", "Neve"],
        ["Thunderstorm"] = ["Orage", "Thunderstorm", "Gewitter", "Onweer", "Tormenta", "Temporale"],
        ["Compass"] = ["N|NE|E|SE|S|SO|O|NO", "N|NE|E|SE|S|SW|W|NW", "N|NO|O|SO|S|SW|W|NW", "N|NO|O|ZO|Z|ZW|W|NW", "N|NE|E|SE|S|SO|O|NO", "N|NE|E|SE|S|SO|O|NO"],
        ["WindUnit"] = ["Unité du vent", "Wind unit", "Windeinheit", "Windeenheid", "Unidad del viento", "Unità del vento"],
        ["Knots"] = ["Nœuds", "Knots", "Knoten", "Knopen", "Nudos", "Nodi"],
        ["KilometersPerHour"] = ["km/h", "km/h", "km/h", "km/u", "km/h", "km/h"],
        ["Beaufort"] = ["Beaufort", "Beaufort", "Beaufort", "Beaufort", "Beaufort", "Beaufort"],
        ["KnotsSymbol"] = ["nd", "kn", "kn", "kn", "kn", "kn"],
        ["KilometersPerHourSymbol"] = ["km/h", "km/h", "km/h", "km/u", "km/h", "km/h"],
        ["BeaufortSymbol"] = ["Bft", "Bft", "Bft", "Bft", "Bft", "Bft"],
        ["DayLength"] = ["Durée du jour", "Day length", "Tageslänge", "Daglengte", "Duración del día", "Durata del giorno"],
        ["DayGain"] = ["Écart avec hier", "Change since yesterday", "Änderung zu gestern", "Verschil met gisteren", "Diferencia con ayer", "Differenza da ieri"],
        ["Saint"] = ["Saint du jour", "Saint du jour", "Saint du jour", "Saint du jour", "Saint du jour", "Saint du jour"],
        ["SourceWeather"] = ["Météo, vent et vagues : Open-Meteo.com (CC BY 4.0), d'après les modèles des services météorologiques nationaux, dont Météo-France, et EWAM du Deutscher Wetterdienst pour les vagues.", "Weather, wind and waves: Open-Meteo.com (CC BY 4.0), based on models from national weather services, including Météo-France, and EWAM from Deutscher Wetterdienst for waves.", "Wetter, Wind und Wellen: Open-Meteo.com (CC BY 4.0), nach Modellen nationaler Wetterdienste, darunter Météo-France, und EWAM des Deutschen Wetterdienstes für die Wellen.", "Weer, wind en golven: Open-Meteo.com (CC BY 4.0), op basis van modellen van nationale weerdiensten, waaronder Météo-France, en EWAM van de Deutscher Wetterdienst voor de golven.", "Tiempo, viento y olas: Open-Meteo.com (CC BY 4.0), según modelos de servicios meteorológicos nacionales, entre ellos Météo-France, y EWAM del Deutscher Wetterdienst para las olas.", "Meteo, vento e onde: Open-Meteo.com (CC BY 4.0), da modelli dei servizi meteorologici nazionali, tra cui Météo-France, ed EWAM del Deutscher Wetterdienst per le onde."],

        ["TabSpeed"] = ["Vitesse", "Speed", "Tempo", "Snelheid", "Velocidad", "Velocità"],
        ["SpeedUnit"] = ["Unité de vitesse", "Speed unit", "Geschwindigkeitseinheit", "Snelheidseenheid", "Unidad de velocidad", "Unità di velocità"],
        ["SpeedKnots"] = ["NŒUDS", "KNOTS", "KNOTEN", "KNOPEN", "NUDOS", "NODI"],
        ["SpeedKilometersPerHour"] = ["KM/H", "KM/H", "KM/H", "KM/U", "KM/H", "KM/H"],
        ["SpeedMilesPerHour"] = ["MPH", "MPH", "MPH", "MPH", "MPH", "MPH"],
        ["DistanceKnots"] = ["NM", "NM", "NM", "NM", "NM", "NM"],
        ["DistanceKilometersPerHour"] = ["km", "km", "km", "km", "km", "km"],
        ["DistanceMilesPerHour"] = ["mi", "mi", "mi", "mi", "mi", "mi"],
        ["Heading"] = ["cap {0}° {1}", "course {0}° {1}", "Kurs {0}° {1}", "koers {0}° {1}", "rumbo {0}° {1}", "rotta {0}° {1}"],
        ["Maximum"] = ["max {0}", "max {0}", "max. {0}", "max. {0}", "máx. {0}", "max {0}"],
        ["GpsSearching"] = ["Recherche du GPS…", "Searching for GPS…", "GPS wird gesucht…", "GPS zoeken…", "Buscando GPS…", "Ricerca del GPS…"],
        ["NotForNavigation"] = ["Ne pas utiliser pour la navigation", "Not for navigation", "Nicht für die Navigation", "Niet voor navigatie", "No usar para la navegación", "Non usare per la navigazione"],
        ["Recenter"] = ["Recentrer la carte", "Centre the map", "Karte zentrieren", "Kaart centreren", "Centrar el mapa", "Centra la mappa"],
        ["ResetTrip"] = ["Remettre le trajet à zéro", "Reset the trip", "Strecke zurücksetzen", "Traject op nul zetten", "Poner el trayecto a cero", "Azzera il percorso"],
        ["ResetTripText"] = ["Le trajet, le maximum et le tracé seront effacés. La distance totale reste.", "The trip, maximum and track will be cleared. The total distance stays.", "Strecke, Höchstwert und Spur werden gelöscht. Die Gesamtstrecke bleibt.", "Traject, maximum en spoor worden gewist. De totale afstand blijft.", "Se borrarán el trayecto, el máximo y el trazado. La distancia total se conserva.", "Percorso, massimo e traccia saranno cancellati. La distanza totale resta."],
        ["Reset"] = ["Effacer", "Clear", "Löschen", "Wissen", "Borrar", "Cancella"],
        ["Cancel"] = ["Annuler", "Cancel", "Abbrechen", "Annuleren", "Cancelar", "Annulla"],
        ["NeedLocation"] = ["Pour afficher ta vitesse et ta position, l'application a besoin de la localisation précise. Elle n'est lue que sur cet écran et reste sur l'appareil.", "To show your speed and position, the app needs your precise location. It is read only on this screen and stays on the device.", "Um Geschwindigkeit und Position anzuzeigen, benötigt die App den genauen Standort. Er wird nur auf dieser Seite gelesen und bleibt auf dem Gerät.", "Om je snelheid en positie te tonen, heeft de app je precieze locatie nodig. Die wordt alleen op dit scherm gelezen en blijft op het toestel.", "Para mostrar tu velocidad y posición, la aplicación necesita la ubicación precisa. Solo se lee en esta pantalla y no sale del dispositivo.", "Per mostrare velocità e posizione, l'app ha bisogno della posizione esatta. Viene letta solo in questa schermata e resta sul dispositivo."],
        ["Allow"] = ["Autoriser", "Allow", "Erlauben", "Toestaan", "Permitir", "Consenti"],
        ["LocationOff"] = ["La localisation est désactivée sur ce téléphone. Active-la, puis réessaie.", "Location is turned off on this device. Turn it on, then try again.", "Der Standort ist auf diesem Gerät deaktiviert. Aktiviere ihn und versuche es erneut.", "Locatie staat uit op dit toestel. Zet ze aan en probeer opnieuw.", "La ubicación está desactivada en este dispositivo. Actívala y vuelve a intentarlo.", "La posizione è disattivata su questo dispositivo. Attivala e riprova."],
        ["Retry"] = ["Réessayer", "Try again", "Erneut versuchen", "Opnieuw proberen", "Reintentar", "Riprova"],

        ["SpeedMap"] = ["Carte du compteur", "Speed screen map", "Karte der Tempoanzeige", "Kaart van de snelheidsmeter", "Mapa del velocímetro", "Mappa del tachimetro"],
        ["MapSea"] = ["Marine (balises et bouées)", "Marine (buoys and beacons)", "Seekarte (Seezeichen)", "Zeekaart (bakens en boeien)", "Marino (balizas y boyas)", "Marina (boe e segnali)"],
        ["MapLand"] = ["Terrestre", "Land", "Landkarte", "Landkaart", "Terrestre", "Terrestre"],
        ["MilesPerHour"] = ["mph", "mph", "mph", "mph", "mph", "mph"],
        ["UpdateTitle"] = ["Version {0} disponible", "Version {0} available", "Version {0} verfügbar", "Versie {0} beschikbaar", "Versión {0} disponible", "Versione {0} disponibile"],
        ["UpdateText"] = ["Télécharge l'APK, puis ouvre-le pour l'installer.", "Download the APK, then open it to install.", "Lade die APK herunter und öffne sie zum Installieren.", "Download de APK en open die om te installeren.", "Descarga el APK y ábrelo para instalarlo.", "Scarica l'APK e aprilo per installarlo."],
        ["UpdateTrial"] = ["Télécharge l'APK, désinstalle l'application, puis ouvre l'APK. Note d'abord ta clé api-maree.fr et tes favoris.", "Download the APK, uninstall the app, then open the APK. First note your api-maree.fr key and favourites.", "Lade die APK herunter, deinstalliere die App und öffne dann die APK. Notiere vorher deinen api-maree.fr-Schlüssel und deine Favoriten.", "Download de APK, verwijder de app en open dan de APK. Noteer eerst je api-maree.fr-sleutel en je favorieten.", "Descarga el APK, desinstala la aplicación y abre el APK. Anota antes tu clave de api-maree.fr y tus favoritos.", "Scarica l'APK, disinstalla l'app, poi apri l'APK. Annota prima la chiave api-maree.fr e i preferiti."],
        ["UpdateDownload"] = ["Télécharger", "Download", "Herunterladen", "Downloaden", "Descargar", "Scarica"],
        ["UpdateLater"] = ["Plus tard", "Later", "Später", "Later", "Más tarde", "Più tardi"],
        ["UpdateCheck"] = ["Vérifier les mises à jour", "Check for updates", "Nach Updates suchen", "Controleren op updates", "Buscar actualizaciones", "Cerca aggiornamenti"],
        ["UpdateChecking"] = ["Vérification…", "Checking…", "Prüfung…", "Controleren…", "Comprobando…", "Controllo…"],
        ["UpdateNone"] = ["Tu as la dernière version ({0}).", "You have the latest version ({0}).", "Du hast die neueste Version ({0}).", "Je hebt de nieuwste versie ({0}).", "Tienes la última versión ({0}).", "Hai l'ultima versione ({0})."],
        ["UpdateFailed"] = ["Vérification impossible : GitHub ne répond pas.", "Check failed: GitHub is not responding.", "Prüfung nicht möglich: GitHub antwortet nicht.", "Controle mislukt: GitHub antwoordt niet.", "No se pudo comprobar: GitHub no responde.", "Controllo non riuscito: GitHub non risponde."],

        ["DialLimit"] = ["Cadran agrandi sous", "Enlarged dial below", "Vergrößerte Anzeige unter", "Vergrote meter onder", "Velocímetro ampliado por debajo de", "Tachimetro ingrandito sotto"],
        ["SpeedLimit"] = ["Vitesse limite", "Speed limit", "Tempolimit", "Snelheidslimiet", "Límite de velocidad", "Limite di velocità"],
        ["SpeedLimitNone"] = ["aucune", "none", "keines", "geen", "ninguno", "nessuno"],
        ["SpeedLimitHelp"] =
        [
            "Repère rouge sur le cadran agrandi. À 0, pas de limite.",
            "Red mark on the enlarged dial. At 0, no limit.",
            "Rote Marke auf der vergrößerten Anzeige. Bei 0 kein Limit.",
            "Rode streep op de vergrote meter. Bij 0 geen limiet.",
            "Marca roja en el velocímetro ampliado. En 0, sin límite.",
            "Tacca rossa sul tachimetro ingrandito. A 0, nessun limite.",
        ],
        ["Less"] = ["Moins", "Less", "Weniger", "Minder", "Menos", "Meno"],
        ["More"] = ["Plus", "More", "Mehr", "Meer", "Más", "Più"],
        ["Never"] = ["Jamais", "Never", "Nie", "Nooit", "Nunca", "Mai"],

        ["MapTop"] = ["En haut de la carte", "Top of the map", "Oben auf der Karte", "Bovenaan de kaart", "Arriba en el mapa", "In alto sulla mappa"],
        ["TopNorth"] = ["Toujours le nord", "Always north", "Immer Norden", "Altijd het noorden", "Siempre el norte", "Sempre il nord"],
        ["TopHeading"] = ["La direction suivie", "Direction of travel", "Die Fahrtrichtung", "De vaarrichting", "La dirección seguida", "La direzione seguita"],

        ["OpenGoogle"] = ["Ouvrir dans Google Maps", "Open in Google Maps", "In Google Maps öffnen", "Openen in Google Maps", "Abrir en Google Maps", "Apri in Google Maps"],
        ["Directions"] = ["Itinéraire", "Directions", "Route", "Route", "Cómo llegar", "Indicazioni"],
        ["SourceOther"] =
        [
            "Lune et Soleil : calculés sur l'appareil avec Astronomy Engine (Don Cross, MIT). Image de la Lune : NASA's Scientific Visualization Studio. Carte : © OpenStreetMap contributors, affichée avec Leaflet. Balises et bouées : OpenSeaMap (CC BY-SA 2.0). Positions : GeoNames (CC BY 4.0).",
            "Moon and Sun: computed on the device with Astronomy Engine (Don Cross, MIT). Moon image: NASA's Scientific Visualization Studio. Map: © OpenStreetMap contributors, displayed with Leaflet. Buoys and beacons: OpenSeaMap (CC BY-SA 2.0). Positions : GeoNames (CC BY 4.0).",
            "Mond und Sonne: auf dem Gerät berechnet mit Astronomy Engine (Don Cross, MIT). Mondbild: NASA's Scientific Visualization Studio. Karte: © OpenStreetMap contributors, dargestellt mit Leaflet. Seezeichen: OpenSeaMap (CC BY-SA 2.0). Positions : GeoNames (CC BY 4.0).",
            "Maan en zon: berekend op het toestel met Astronomy Engine (Don Cross, MIT). Maanbeeld: NASA's Scientific Visualization Studio. Kaart: © OpenStreetMap contributors, weergegeven met Leaflet. Bakens en boeien: OpenSeaMap (CC BY-SA 2.0). Positions : GeoNames (CC BY 4.0).",
            "Luna y Sol: calculados en el dispositivo con Astronomy Engine (Don Cross, MIT). Imagen de la Luna: NASA's Scientific Visualization Studio. Mapa: © OpenStreetMap contributors, mostrado con Leaflet. Balizas y boyas: OpenSeaMap (CC BY-SA 2.0). Positions : GeoNames (CC BY 4.0).",
            "Luna e Sole: calcolati sul dispositivo con Astronomy Engine (Don Cross, MIT). Immagine della Luna: NASA's Scientific Visualization Studio. Mappa: © OpenStreetMap contributors, visualizzata con Leaflet. Boe e segnali: OpenSeaMap (CC BY-SA 2.0). Positions : GeoNames (CC BY 4.0).",
        ],

        ["Language"] = ["Langue", "Language", "Sprache", "Taal", "Idioma", "Lingua"],
        ["FranceData"] = ["Marées françaises", "French tides", "Französische Gezeiten", "Franse getijden", "Mareas francesas", "Maree francesi"],
        ["KeyHelp"] =
        [
            "Les ports français demandent une clé personnelle api-maree.fr. Crée un compte sur le site, copie ta clé, puis colle-la ici. Elle reste chiffrée sur cet appareil.",
            "French ports need a personal api-maree.fr key. Create an account on the site, copy your key and paste it here. It stays encrypted on this device.",
            "Französische Häfen benötigen einen persönlichen Schlüssel von api-maree.fr. Erstelle dort ein Konto, kopiere den Schlüssel und füge ihn hier ein. Er bleibt verschlüsselt auf diesem Gerät.",
            "Franse havens vragen een persoonlijke sleutel van api-maree.fr. Maak een account aan op de site, kopieer je sleutel en plak hem hier. Hij blijft versleuteld op dit toestel.",
            "Los puertos franceses necesitan una clave personal de api-maree.fr. Crea una cuenta en el sitio, copia tu clave y pégala aquí. Se guarda cifrada en este dispositivo.",
            "I porti francesi richiedono una chiave personale di api-maree.fr. Crea un account sul sito, copia la chiave e incollala qui. Resta cifrata su questo dispositivo.",
        ],
        ["KeyPlaceholder"] = ["Clé api-maree.fr", "api-maree.fr key", "api-maree.fr-Schlüssel", "api-maree.fr-sleutel", "Clave de api-maree.fr", "Chiave api-maree.fr"],
        ["KeySave"] = ["Enregistrer et tester", "Save and test", "Speichern und testen", "Opslaan en testen", "Guardar y probar", "Salva e prova"],
        ["KeyGet"] = ["Ouvrir api-maree.fr", "Open api-maree.fr", "api-maree.fr öffnen", "api-maree.fr openen", "Abrir api-maree.fr", "Apri api-maree.fr"],
        ["KeyTesting"] = ["Test en cours…", "Testing…", "Wird getestet…", "Bezig met testen…", "Probando…", "Verifica in corso…"],
        ["KeyOk"] = ["Clé acceptée : les ports français sont disponibles.", "Key accepted: French ports are available.", "Schlüssel akzeptiert: Die französischen Häfen sind verfügbar.", "Sleutel aanvaard: de Franse havens zijn beschikbaar.", "Clave aceptada: los puertos franceses están disponibles.", "Chiave accettata: i porti francesi sono disponibili."],
        ["KeyRemoved"] = ["Clé effacée.", "Key deleted.", "Schlüssel gelöscht.", "Sleutel gewist.", "Clave eliminada.", "Chiave eliminata."],

        ["ErrMissingKey"] = ["Ce port français demande ta clé api-maree.fr. Ajoute-la dans les réglages.", "This French port needs your api-maree.fr key. Add it in the settings.", "Dieser französische Hafen benötigt deinen api-maree.fr-Schlüssel. Füge ihn in den Einstellungen hinzu.", "Deze Franse haven vraagt je api-maree.fr-sleutel. Voeg hem toe in de instellingen.", "Este puerto francés necesita tu clave de api-maree.fr. Añádela en los ajustes.", "Questo porto francese richiede la tua chiave api-maree.fr. Aggiungila nelle impostazioni."],
        ["ErrInvalidKey"] = ["La clé api-maree.fr est refusée. Vérifie-la dans les réglages.", "The api-maree.fr key was rejected. Check it in the settings.", "Der api-maree.fr-Schlüssel wurde abgelehnt. Prüfe ihn in den Einstellungen.", "De api-maree.fr-sleutel wordt geweigerd. Controleer hem in de instellingen.", "La clave de api-maree.fr ha sido rechazada. Compruébala en los ajustes.", "La chiave api-maree.fr è stata rifiutata. Controllala nelle impostazioni."],
        ["ErrQuota"] = ["Trop de demandes à api-maree.fr. Réessaie dans une heure.", "Too many requests to api-maree.fr. Try again in an hour.", "Zu viele Anfragen an api-maree.fr. Versuche es in einer Stunde erneut.", "Te veel aanvragen bij api-maree.fr. Probeer het over een uur opnieuw.", "Demasiadas solicitudes a api-maree.fr. Inténtalo de nuevo en una hora.", "Troppe richieste ad api-maree.fr. Riprova tra un'ora."],
        ["ErrNetwork"] = ["Pas de connexion : impossible de télécharger les marées de ce port.", "No connection: this port's tides cannot be downloaded.", "Keine Verbindung: Die Gezeiten dieses Hafens können nicht geladen werden.", "Geen verbinding: de getijden van deze haven kunnen niet worden opgehaald.", "Sin conexión: no se pueden descargar las mareas de este puerto.", "Nessuna connessione: impossibile scaricare le maree di questo porto."],
        ["ErrService"] = ["api-maree.fr répond mal pour l'instant. Réessaie plus tard.", "api-maree.fr is not responding properly. Try again later.", "api-maree.fr antwortet derzeit nicht richtig. Versuche es später erneut.", "api-maree.fr antwoordt momenteel niet goed. Probeer het later opnieuw.", "api-maree.fr no responde bien por ahora. Inténtalo más tarde.", "api-maree.fr al momento non risponde correttamente. Riprova più tardi."],
        ["ErrOutOfRange"] = ["Pas de marées pour la date du jour. Vérifie la date de l'appareil ou installe la dernière version de l'application.", "No tides for today's date. Check the device's date or install the latest version of the app.", "Keine Gezeiten für das heutige Datum. Prüfe das Gerätedatum oder installiere die neueste Version der App.", "Geen getijden voor vandaag. Controleer de datum van het toestel of installeer de nieuwste versie van de app.", "No hay mareas para la fecha de hoy. Comprueba la fecha del dispositivo o instala la última versión de la aplicación.", "Nessuna marea per la data odierna. Controlla la data del dispositivo o installa l'ultima versione dell'app."],
        ["Offline"] = ["Mise à jour impossible : marées gardées en mémoire.", "Update failed: showing saved tides.", "Aktualisierung nicht möglich: gespeicherte Gezeiten.", "Bijwerken mislukt: opgeslagen getijden.", "No se pudo actualizar: mareas guardadas.", "Aggiornamento non riuscito: maree salvate."],

        ["About"] = ["À propos", "About", "Über die App", "Over de app", "Acerca de", "Informazioni"],
        ["Tagline"] = ["La marée du moment, en un coup d'œil.", "The tide right now, at a glance.", "Die Gezeiten im Moment, auf einen Blick.", "Het getij van nu, in één oogopslag.", "La marea del momento, de un vistazo.", "La marea del momento, a colpo d'occhio."],
        ["Version"] = ["Version", "Version", "Version", "Versie", "Versión", "Versione"],
        ["DevelopedBy"] = ["Développé par", "Developed by", "Entwickelt von", "Ontwikkeld door", "Desarrollado por", "Sviluppato da"],
        ["Latest"] = ["Dernière version", "Latest version", "Neueste Version", "Laatste versie", "Última versión", "Ultima versione"],
        ["Support"] = ["Offrir un café sur Ko-fi", "Buy a coffee on Ko-fi", "Einen Kaffee auf Ko-fi spendieren", "Een koffie trakteren op Ko-fi", "Invitar a un café en Ko-fi", "Offri un caffè su Ko-fi"],
        ["SourceCode"] = ["Code source", "Source code", "Quellcode", "Broncode", "Código fuente", "Codice sorgente"],
        ["Sources"] = ["Sources des données", "Data sources", "Datenquellen", "Gegevensbronnen", "Fuentes de los datos", "Fonti dei dati"],
        ["SourceBelgium"] =
        [
            "Belgique : « MDK - afdeling Kust - Vlaamse Hydrografie », Getijtafels 2026 et 2027. Hauteurs au-dessus du LAT (ALAT 2027).",
            "Belgium: “MDK - afdeling Kust - Vlaamse Hydrografie”, Getijtafels 2026 and 2027. Heights above LAT (ALAT 2027).",
            "Belgien: „MDK - afdeling Kust - Vlaamse Hydrografie“, Getijtafels 2026 und 2027. Höhen über LAT (ALAT 2027).",
            "België: “MDK - afdeling Kust - Vlaamse Hydrografie”, Getijtafels 2026 en 2027. Hoogten boven LAT (ALAT 2027).",
            "Bélgica: «MDK - afdeling Kust - Vlaamse Hydrografie», Getijtafels 2026 y 2027. Alturas sobre LAT (ALAT 2027).",
            "Belgio: «MDK - afdeling Kust - Vlaamse Hydrografie», Getijtafels 2026 e 2027. Altezze sopra LAT (ALAT 2027).",
        ],
        ["SourceFrance"] =
        [
            "France : données de marée fournies par api-maree.fr (CC BY 4.0), calculées à partir des composantes harmoniques Ifremer / PREVIMER (CC BY) et recalées sur les observations REFMAR (Shom et partenaires, Licence Ouverte 2.0) : doi.org/10.17183/REFMAR#RONIM et doi.org/10.17183/REFMAR#PARTENAIRES. Hauteurs arrondies.",
            "France: tide data provided by api-maree.fr (CC BY 4.0), computed from the Ifremer / PREVIMER harmonic constituents (CC BY) and adjusted to REFMAR observations (Shom and partners, Open Licence 2.0): doi.org/10.17183/REFMAR#RONIM and doi.org/10.17183/REFMAR#PARTENAIRES. Heights are rounded.",
            "Frankreich: Gezeitendaten von api-maree.fr (CC BY 4.0), berechnet aus den harmonischen Komponenten von Ifremer / PREVIMER (CC BY) und an REFMAR-Beobachtungen angepasst (Shom und Partner, Licence Ouverte 2.0): doi.org/10.17183/REFMAR#RONIM und doi.org/10.17183/REFMAR#PARTENAIRES. Höhen gerundet.",
            "Frankrijk: getijgegevens van api-maree.fr (CC BY 4.0), berekend met de harmonische componenten van Ifremer / PREVIMER (CC BY) en afgestemd op REFMAR-waarnemingen (Shom en partners, Licence Ouverte 2.0): doi.org/10.17183/REFMAR#RONIM en doi.org/10.17183/REFMAR#PARTENAIRES. Hoogten afgerond.",
            "Francia: datos de marea de api-maree.fr (CC BY 4.0), calculados con las componentes armónicas de Ifremer / PREVIMER (CC BY) y ajustados a las observaciones REFMAR (Shom y socios, Licence Ouverte 2.0): doi.org/10.17183/REFMAR#RONIM y doi.org/10.17183/REFMAR#PARTENAIRES. Alturas redondeadas.",
            "Francia: dati di marea forniti da api-maree.fr (CC BY 4.0), calcolati dalle componenti armoniche Ifremer / PREVIMER (CC BY) e adattati alle osservazioni REFMAR (Shom e partner, Licence Ouverte 2.0): doi.org/10.17183/REFMAR#RONIM e doi.org/10.17183/REFMAR#PARTENAIRES. Altezze arrotondate.",
        ],
        ["HeightMethod"] = ["Calcul de la hauteur", "Height calculation", "Berechnung der Höhe", "Berekening van de hoogte", "Cálculo de la altura", "Calcolo dell'altezza"],
        ["MethodTwelfths"] = ["Règle des douzièmes", "Rule of twelfths", "Zwölftelregel", "Twaalfdenregel", "Regla de los doceavos", "Regola dei dodicesimi"],
        ["MethodSine"] = ["Calcul sinusoïdal", "Sine curve", "Sinuskurve", "Sinuskromme", "Curva sinusoidal", "Curva sinusoidale"],
        ["MethodTwelfthsNote"] =
        [
            "Entre deux marées, l'horloge estime les hauteurs par la règle des douzièmes.",
            "Between two tides, the clock estimates heights with the rule of twelfths.",
            "Zwischen zwei Gezeiten schätzt die Uhr die Höhen mit der Zwölftelregel.",
            "Tussen twee getijden schat de klok de hoogten met de twaalfdenregel.",
            "Entre dos mareas, el reloj estima las alturas con la regla de los doceavos.",
            "Tra due maree, l'orologio stima le altezze con la regola dei dodicesimi.",
        ],
        ["MethodSineNote"] =
        [
            "Entre deux marées, l'horloge estime les hauteurs par un calcul sinusoïdal.",
            "Between two tides, the clock estimates heights with a sine curve.",
            "Zwischen zwei Gezeiten schätzt die Uhr die Höhen mit einer Sinuskurve.",
            "Tussen twee getijden schat de klok de hoogten met een sinuskromme.",
            "Entre dos mareas, el reloj estima las alturas con una curva sinusoidal.",
            "Tra due maree, l'orologio stima le altezze con una curva sinusoidale.",
        ],

        ["FallsFor"] = ["Descend pendant", "Falls for", "Fällt in", "Daalt gedurende", "Baja durante", "Scende per"],
        ["RisesFor"] = ["Monte pendant", "Rises for", "Steigt in", "Stijgt gedurende", "Sube durante", "Sale per"],
        ["NowShort"] = ["Maint.", "Now", "Jetzt", "Nu", "Ahora", "Ora"],
        ["TemperatureChart"] = ["Températures sur 24 heures", "Temperatures over 24 hours", "Temperaturen über 24 Stunden", "Temperaturen over 24 uur", "Temperaturas en 24 horas", "Temperature nelle 24 ore"],
        ["MapDetached"] =
        [
            "La carte ne te suit plus : recentrer", "The map no longer follows you: recentre", "Die Karte folgt dir nicht mehr: zentrieren",
            "De kaart volgt je niet meer: centreren", "El mapa ya no te sigue: centrar", "La mappa non ti segue più: centra",
        ],
    };

    public static event EventHandler? Changed;

    public static AppLanguage Current { get; private set; } = Load();

    public static CultureInfo Culture => Current.Culture;

    public static DialLabels DialLabels => new(Get("HighTide"), Get("LowTide"), Get("Coef"), Culture,
        Get("HighIn"), Get("HighAgo"), Get("LowIn"), Get("LowAgo"));

    public static string Get(string key)
    {
        for (var i = 0; i < Languages.Count; i++)
        {
            if (Languages[i] == Current)
            {
                return Table[key][i];
            }
        }

        return Table[key][0];
    }

    public static string CountryName(TideCountry country) => Get(country == TideCountry.Belgium ? "Belgium" : "France");

    public static string UnitName(WindUnit unit) => Get(unit.ToString());

    public static string UnitName(SpeedUnit unit) => Get(unit.ToString());

    public static string UnitSymbol(WindUnit unit) => Get(unit + "Symbol");

    /// <summary>« NO » pour un vent de nord-ouest.</summary>
    public static string Compass(double degrees) => Get("Compass").Split('|')[Winds.CompassIndex(degrees)];

    public static string SkyName(SkyState state) => Get(state == SkyState.Rain ? "RainFall" : state.ToString());

    /// <summary>« Dimanche 27 décembre », avec la majuscule de début de ligne.</summary>
    public static string LongDate(DateOnly date)
    {
        var text = date.ToString("dddd d MMMM", Culture);
        return char.ToUpper(text[0], Culture) + text[1..];
    }

    public static void Select(AppLanguage language)
    {
        if (language == Current)
        {
            return;
        }

        Current = language;
        Preferences.Default.Set(LanguageKey, language.Code);
        Publish();
        Changed?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>Pousse les textes de la langue courante vers les vues.</summary>
    public static void Publish()
    {
        if (Application.Current is not { } app)
        {
            return;
        }

        foreach (var key in Table.Keys)
        {
            app.Resources["L_" + key] = Get(key);
        }
    }

    /// <summary>La langue choisie, sinon celle de l'appareil, sinon l'anglais.</summary>
    private static AppLanguage Load()
    {
        var code = Preferences.Default.Get(LanguageKey, CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
        return Languages.FirstOrDefault(language => language.Code == code) ?? Languages[1];
    }
}
