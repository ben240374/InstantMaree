# Instant Marée

La marée du moment, en un coup d'œil : une horloge des marées pour Android.

- **En haut**, la prochaine marée haute ; **en bas**, la prochaine marée basse, avec leur heure et leur hauteur.
- **La flèche** descend à droite et remonte à gauche ; elle porte le temps écoulé depuis la dernière marée et le temps restant avant la prochaine. Entre deux marées, six parts égales portent chacune leur heure et une hauteur estimée par la règle des douzièmes ou, au choix, par un calcul sinusoïdal.
- **Le niveau de la mer** monte et descend dans le cadran.
- Coefficient de marée pour les ports français.
- **Marées du jour**, avec la courbe de la journée, la durée et la différence de hauteur entre deux marées, par simple balayage vers la gauche.
- **Calendrier à 30 jours**, imprimable sur une page A4 (ou en PDF).
- **Météo** : temps, température, vent, rafales, vagues et houle, heure par heure sur trois jours, avec un graphique des températures et de la pluie sur 24 heures. Vent en nœuds, km/h ou Beaufort.
- **Lune** : phase, éclairement, lever et coucher de la Lune et du Soleil au port, quatre prochaines phases, durée du jour et écart avec la veille, saint du jour (en français).
- **Vitesse** : compteur GPS (nœuds, km/h ou mph) qui s'agrandit à basse vitesse, vitesse limite réglable, cap, trajet, distance totale et coordonnées, sur une carte marine (balises et bouées) ou terrestre, avec rose des vents, direction ou nord en haut (cap du GPS en marche, boussole du téléphone à l'arrêt), claire le jour et sombre la nuit. Le GPS ne fonctionne que sur cet écran, téléphone allumé.
- Annonce des **nouvelles versions** publiées ici.
- **Zoom** du cadran en double touche.
- **Carte** du port, avec ouverture dans Google Maps et itinéraire.
- Ports favoris, affichage téléphone et tablette, portrait et paysage.
- Français, anglais, allemand, néerlandais, espagnol, italien.

> Prédictions indicatives, sans l'effet du vent ni de la pression. **Ne pas utiliser pour la navigation.**

## Ports et données

| Pays | Ports | Source |
| --- | --- | --- |
| Belgique | Nieuwpoort, Oostende, Blankenberge, Zeebrugge | Tables officielles embarquées, sans réseau ni clé, jusqu'à fin 2027 |
| France | 139 ports et sites, de Dunkerque à Saint-Jean-de-Luz | [api-maree.fr](https://api-maree.fr), avec une clé personnelle |

Pour la France, chacun crée son compte sur api-maree.fr et saisit sa clé dans les réglages. Elle est chiffrée sur l'appareil. Les marées des 30 jours suivants sont gardées en mémoire pour fonctionner sans réseau.

## Localisation

La position n'est lue que sur l'écran Vitesse. L'application ne l'enregistre pas et ne l'envoie à personne ; seuls les serveurs de cartes voient, comme pour toute carte en ligne, quelle zone est affichée.

## Compiler

Il faut le SDK .NET 11, la charge de travail `maui-android` et Visual Studio 2026 (18.12 ou plus récent) si l'on veut l'éditeur.

```
dotnet run --project tests/InstantMaree.Tests
dotnet publish src/InstantMaree.App -f net11.0-android -c Release
```

- `src/InstantMaree.Core` : calcul des marées et géométrie du cadran, sans dépendance à Android.
- `src/InstantMaree.App` : l'application .NET MAUI.
- `tests/InstantMaree.Tests` : les tests, sans bibliothèque externe.
- `tools` : extraction des tables belges et essai sur appareil virtuel.

### Mettre à jour les marées belges (une fois par an)

Télécharger les PDF « Getijtafels » (édition LAT) de la Vlaamse Hydrografie, puis :

```
pip install pdfplumber
python tools/extraire_tables_belges.py 2027.pdf 2028.pdf --depuis 2027-12-25 --sortie src/InstantMaree.Core/Data/belgique.csv
```

Le script contrôle chaque marée et s'arrête à la moindre anomalie.

### Signature

L'APK compilé par GitHub est signé avec une clé jetable, sauf si les secrets `KEYSTORE_BASE64`, `KEYSTORE_ALIAS` et `KEYSTORE_PASSWORD` sont définis dans le dépôt.

## Crédits

- Belgique : « MDK - afdeling Kust - Vlaamse Hydrografie ».
- France : données de marée fournies par [api-maree.fr](https://api-maree.fr/) sous licence [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/), calculées à partir des composantes harmoniques Ifremer / PREVIMER (CC BY) et recalées sur les observations REFMAR (Shom et producteurs partenaires, Licence Ouverte 2.0) : [RONIM](https://doi.org/10.17183/REFMAR#RONIM), [partenaires](https://doi.org/10.17183/REFMAR#PARTENAIRES). Hauteurs arrondies à l'affichage.
- Météo, vent et vagues : [Open-Meteo](https://open-meteo.com/) ([CC BY 4.0](https://creativecommons.org/licenses/by/4.0/)), d'après les modèles des services météorologiques nationaux, dont Météo-France, et EWAM du Deutscher Wetterdienst pour les vagues. Usage non commercial, sans clé.
- Saints : calendrier français usuel, recoupé avec [Les saints et fêtes du calendrier](https://www.data.gouv.fr/datasets/les-saints-et-fetes-du-calendrier) (data.gouv.fr).
- Lune et Soleil : [Astronomy Engine](https://github.com/cosinekitty/astronomy) de Don Cross, licence MIT.
- Image de la Lune, d'après le [CGI Moon Kit](https://science.nasa.gov/svs/cgi-moon-kit/) : NASA's Scientific Visualization Studio.
- Carte : © [OpenStreetMap](https://www.openstreetmap.org/copyright) contributors, affichée avec [Leaflet](https://leafletjs.com) (BSD-2-Clause).
- Balises et bouées : [OpenSeaMap](https://www.openseamap.org) ([CC BY-SA 2.0](https://creativecommons.org/licenses/by-sa/2.0/)). Données saisies par des bénévoles, à ne pas utiliser pour la navigation.
- Position de certains ports : [GeoNames](https://www.geonames.org) (CC BY 4.0). Positions indicatives.
- Police Montserrat, licence [SIL OFL](docs/OFL-Montserrat.txt).

## Licence

[MIT](LICENSE) — © 2026 Benoît Barbaix (BNoITDev). Le projet est indépendant des organismes cités.
