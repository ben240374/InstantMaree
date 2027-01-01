"""Parcourt l'application sur un appareil Android virtuel et enregistre des captures.

Usage : python essai_emulateur.py InstantMaree.apk dossier_captures
"""
import math, random, re, subprocess, sys, threading, time
import xml.etree.ElementTree as ET
from pathlib import Path

APK, SORTIE = sys.argv[1], Path(sys.argv[2])
PAQUET = "be.barbaix.instantmaree"
SORTIE.mkdir(parents=True, exist_ok=True)

def adb(*args, binaire=False, controle=True):
    r = subprocess.run(["adb", *args], capture_output=True, timeout=180)
    if controle and r.returncode:
        raise RuntimeError(f"adb {args} : {r.stderr.decode(errors='replace')}")
    return r.stdout if binaire else r.stdout.decode(errors="replace")

def capture(nom):
    time.sleep(1.5)
    (SORTIE / f"{nom}.png").write_bytes(adb("exec-out", "screencap", "-p", binaire=True))
    print("capture", nom, flush=True)

def carte_remplie(nom):
    """Le fond uni de l'écran ne doit pas apparaître à travers la carte."""
    from PIL import Image
    image = Image.open(SORTIE / f"{nom}.png").convert("RGB")
    zone = image.crop((0, int(image.height * .18), int(image.width * .8), int(image.height * .62)))
    vide = sum(n for n, c in zone.getcolors(zone.width * zone.height) if c == (26, 46, 74)) / (zone.width * zone.height)
    print(f"carte {nom} : {vide:.1%} de vide", flush=True)
    assert vide < .02, "la carte laisse des vides"

def elements():
    """Relevé de l'écran. Quand il bouge sans cesse, uiautomator renonce : l'ancien fichier ne doit surtout pas être relu."""
    for _ in range(12):
        texte = adb("shell", "rm -f /sdcard/ui.xml; uiautomator dump /sdcard/ui.xml >/dev/null 2>&1; cat /sdcard/ui.xml 2>/dev/null", controle=False)
        if "<hierarchy" in texte:
            return list(ET.fromstring(texte[texte.index("<?xml"):]).iter("node"))
        time.sleep(.3)
    raise RuntimeError("écran illisible")

def trouver(motif, essais=8, classe=None, defiler=False):
    for _ in range(essais):
        vus = elements()
        attendre = next((n for n in vus if n.get("text") == "Wait"), None)
        if attendre is not None:
            x, y = centre(attendre)
            adb("shell", "input", "tap", str(x), str(y))
            continue
        for n in vus:
            if re.search(motif, n.get("text") or "") or re.search(motif, n.get("content-desc") or ""):
                if classe is None or n.get("class", "").endswith(classe):
                    return n
        if defiler:
            faire_defiler()
        time.sleep(1)
    visibles = [n.get("text") or n.get("content-desc") for n in vus if n.get("text") or n.get("content-desc")]
    raise RuntimeError(f"« {motif} » introuvable parmi {visibles}")

def centre(n):
    x1, y1, x2, y2 = map(int, re.findall(r"\d+", n.get("bounds")))
    return (x1 + x2) // 2, (y1 + y2) // 2

def toucher(motif, **options):
    x, y = centre(trouver(motif, **options))
    adb("shell", "input", "tap", str(x), str(y))
    time.sleep(1.5)

def faire_defiler():
    adb("shell", "input", "swipe", "500", "1500", "500", "700", "400")

def balayer(vers_la_gauche=True):
    largeur, hauteur = map(int, re.findall(r"\d+", adb("shell", "wm", "size").splitlines()[-1]))
    a, b = str(int(largeur * .8)), str(int(largeur * .2))
    y = str(int(hauteur * .45))
    adb("shell", "input", "swipe", a if vers_la_gauche else b, y, b if vers_la_gauche else a, y, "200")
    time.sleep(1.5)

def verifier_lune():
    """La part claire mesurée sur l'écran doit suivre le pourcentage affiché."""
    from PIL import Image
    n = trouver(r"\(\d+ %\)$")
    texte = n.get("text") or n.get("content-desc")
    attendu = int(re.search(r"\((\d+) %", texte)[1])
    x1, y1, x2, y2 = map(int, re.findall(r"\d+", next(
        n for n in elements() if re.search(r"\(\d+ %\)$", n.get("content-desc") or "")).get("bounds")))
    image = Image.open(SORTIE / "24-lune.png").convert("L")
    cx, cy, r = (x1 + x2) / 2, (y1 + y2) / 2, min(x2 - x1, y2 - y1) / 2 * .97
    points = [image.getpixel((x, y)) for x in range(x1, x2, 6) for y in range(y1, y2, 6) if (x - cx) ** 2 + (y - cy) ** 2 < r * r]
    mesure = 100 * sum(p > 32 for p in points) / len(points)
    print(f"Lune : {attendu} % affichés, {mesure:.0f} % clairs à l'écran", flush=True)
    assert abs(mesure - attendu) < 12, f"ombre de la Lune incorrecte : {mesure:.0f} % au lieu de {attendu} %"

def toucher_cadran(fois, attente="0"):
    """Touches rapprochées au centre du cadran, puis capture dans la même commande pour ne pas perdre de temps."""
    x1, y1, x2, y2 = map(int, re.findall(r"\d+", trouver(r"^Saint-Malo\. ").get("bounds")))
    x, y = (x1 + x2) // 2, (y1 + y2) // 2
    adb("shell", f"cmd input tap {x} {y} & sleep .15; " * fois + f"wait; sleep {attente}; screencap -p /sdcard/c.png")
    return adb("exec-out", "cat", "/sdcard/c.png", binaire=True), (x1, y1, x2, y2)

def difference(a, b, zone):
    """Part des pixels du cadran nettement différents entre deux captures."""
    from io import BytesIO
    from PIL import Image, ImageChops
    a, b = (Image.open(BytesIO(i)).convert("L").crop(zone) for i in (a, b))
    histogramme = ImageChops.difference(a, b).histogram()
    return sum(histogramme[40:]) / sum(histogramme)

def cadran_anime():
    """Double touche : zoom ; cinq touches : la flèche fait un tour et revient."""
    avant = adb("exec-out", "screencap", "-p", binaire=True)
    zoom, zone = toucher_cadran(2, "1.2")
    (SORTIE / "31-zoom.png").write_bytes(zoom)
    retour, _ = toucher_cadran(2, "1.2")
    tour, _ = toucher_cadran(5, "0.5")
    (SORTIE / "32-tour.png").write_bytes(tour)
    time.sleep(2)
    fin = adb("exec-out", "screencap", "-p", binaire=True)
    mesures = [difference(avant, i, zone) for i in (zoom, retour, tour, fin)]
    print("cadran :", " ".join(f"{m:.3f}" for m in mesures), flush=True)
    assert mesures[0] > .05 and mesures[1] < .02 and .002 < mesures[2] and mesures[3] < .02, "zoom ou tour d'horloge incorrect"

def position(latitude, longitude, noeuds=0, bouge=True):
    if noeuds and bouge:
        # En route, l'appareil tremble toujours un peu.
        adb("emu", "sensor", "set", "acceleration", f"{random.uniform(-.5, .5):.2f}:9.81:{random.uniform(-.5, .5):.2f}")
    adb("emu", "geo", "fix", f"{longitude:.6f}", f"{latitude:.6f}", "0", "10", str(noeuds))

class EnRoute:
    """Fait avancer l'appareil sans interruption pendant qu'on lit l'écran : l'application vérifie le déplacement."""
    def __init__(self, depart, noeuds, cap):
        (self.latitude, self.longitude), self.noeuds, self.cap = depart, noeuds, math.radians(cap)
        self.fin, self.erreur = threading.Event(), None
        self.fil = threading.Thread(target=self.avancer, daemon=True)

    def avancer(self):
        avant = time.time()
        try:
            while not self.fin.wait(.8):
                maintenant = time.time()
                pas = self.noeuds * .5144 * (maintenant - avant)
                self.latitude += pas * math.cos(self.cap) / 111195
                self.longitude += pas * math.sin(self.cap) / (111195 * .6607)
                avant = maintenant
                position(self.latitude, self.longitude, self.noeuds)
        except Exception as erreur:
            self.erreur = erreur

    def __enter__(self):
        self.fil.start()
        return self

    def __exit__(self, *_):
        self.fin.set()
        self.fil.join()
        if self.erreur:
            raise self.erreur

def fausse_vitesse():
    """À l'intérieur : téléphone posé, positions qui sautent, 10 à 35 km/h annoncés. Rien ne doit s'afficher ni compter."""
    adb("emu", "sensor", "set", "acceleration", "0:9.81:0")
    time.sleep(4)
    _, _, avant, total = compteur()
    for tour in range(30):
        position(48.6480 + random.uniform(-4, 4) / 111195, -2.0400 + random.uniform(-4, 4) / 73470, random.uniform(5, 19), bouge=False)
        time.sleep(.8)
        if tour % 6 == 5:
            vitesse_lue, _, trajet, odo = compteur()
            assert vitesse_lue in (0, None), "une vitesse inventée s'affiche"
            assert (trajet, odo) == (avant, total), "une vitesse inventée a compté"
    capture("55-interieur-vitesse-nulle")
    position(48.6480, -2.0400)

def diagnostic(pourquoi):
    """Tout ce qu'Android sait des positions envoyées à l'application, puis l'échec."""
    print("écran :", [n.get("text") or n.get("content-desc") for n in elements() if n.get("text") or n.get("content-desc")], flush=True)
    etat = adb("shell", "dumpsys", "location").splitlines()
    print("\n".join(l[:220] for l in etat if PAQUET in l or "last location" in l)[-6000:], flush=True)
    capture("98-diagnostic")
    raise AssertionError(pourquoi)

def reprises():
    """Quitter l'onglet ou l'application, puis revenir : la vitesse doit toujours réapparaître."""
    with EnRoute((48.6480, -2.0400), 14.2, 312):
        for tour in range(4):
            if tour % 2:
                adb("shell", "input", "keyevent", "KEYCODE_HOME")
                time.sleep(random.uniform(.3, 4))
                adb("shell", "monkey", "-p", PAQUET, "-c", "android.intent.category.LAUNCHER", "1")
            else:
                toucher(r"^Lune$")
                toucher(r"^Vitesse$")
            for _ in range(10):
                lue = compteur()[0]
                if lue and 13 < lue < 15.5:
                    break
                time.sleep(1)
            else:
                diagnostic(f"vitesse absente après la reprise {tour}")
    position(48.6480, -2.0400)
    print("reprises correctes", flush=True)

def carte_detachee():
    """Un toucher qui tremble ne détache pas la carte ; un glissement, oui ; revenir dans l'application la rattache."""
    for dx, dy in ((6, 0), (18, 9)):
        adb("shell", "input", "swipe", "540", "900", str(540 + dx), str(900 + dy), "180")
        time.sleep(1)
        trouver(r"^Recentrer la carte$", essais=2)
    for retour in ("appui", "application", "onglet"):
        adb("shell", "input", "swipe", "540", "900", "760", "1020", "400")
        trouver(r"^La carte ne te suit plus")
        if retour == "appui":
            capture("56-carte-detachee")
            toucher(r"^La carte ne te suit plus")
        elif retour == "application":
            adb("shell", "input", "keyevent", "KEYCODE_HOME")
            time.sleep(4)
            adb("shell", "monkey", "-p", PAQUET, "-c", "android.intent.category.LAUNCHER", "1")
            time.sleep(3)
        else:
            toucher(r"^Lune$")
            toucher(r"^Vitesse$")
        trouver(r"^Recentrer la carte$")
    print("carte détachée puis rattachée : correct", flush=True)

def durees_des_marees():
    """Les durées affichées doivent être l'écart entre les heures affichées."""
    textes = [n.get("text") or "" for n in elements()]
    debut = next(i for i, t in enumerate(textes) if t in ("Marée haute", "Marée basse"))
    suite = [t for t in textes[debut:] if re.fullmatch(r"\d\d:\d\d|\d+ h \d\d|[+−]\d+,\d\d m|(Descend|Monte) pendant|Marée (haute|basse)", t)]
    print("marées du jour :", suite, flush=True)
    minutes = lambda t: int(t[:2]) * 60 + int(t[3:])
    heures = [minutes(t) for t in suite if re.fullmatch(r"\d\d:\d\d", t)]
    durees = [int(t.split(" h ")[0]) * 60 + int(t.split(" h ")[1]) for t in suite if " h " in t]
    assert len(heures) >= 3 and len(durees) >= len(heures) - 1, "durées absentes"
    assert durees[:len(heures) - 1] == [b - a for a, b in zip(heures, heures[1:])], "durées incorrectes"
    sens = [t for t in suite if "pendant" in t]
    ecarts = [t for t in suite if re.match(r"[+−]", t)]
    assert all((s == "Monte pendant") == (e[0] == "+") for s, e in zip(sens, ecarts)), "sens incorrect"

def methode_de_hauteur():
    """Le calcul choisi change l'horloge, pas les heures."""
    lire = lambda: trouver(r"^Saint-Malo\. ").get("content-desc")
    avant = lire()
    toucher(r"^Réglages$")
    toucher(r"^Calcul de la hauteur, Règle des douzièmes$", defiler=True)
    toucher(r"^Calcul sinusoïdal$")
    trouver(r"^Calcul de la hauteur, Calcul sinusoïdal$")
    capture("57-calcul-hauteur")
    trouver(r"par un calcul sinusoïdal\.$", defiler=True)
    adb("shell", "input", "keyevent", "BACK")
    apres = lire()
    print("douzièmes :", avant, "| sinusoïde :", apres, flush=True)
    hauteur = lambda t: float(re.search(r"≈ (-?\d+,\d)", t)[1].replace(",", "."))
    assert abs(hauteur(avant) - hauteur(apres)) <= .5 and avant.split("MARÉE")[1:] == apres.split("MARÉE")[1:], "calcul de hauteur incorrect"
    capture("58-horloge-sinusoide")

def compteur():
    """Lit la description du cadran de vitesse : (vitesse, unité, trajet, distance totale)."""
    texte = trouver(r"TRIP .*ODO", essais=20).get("content-desc")
    print("compteur :", texte, flush=True)
    m = re.match(r"([\d,]+|–)(?: (\S+))?,.*TRIP ([\d,]+) \S+, ODO ([\d,]+)", texte)
    nombre = lambda t: None if t == "–" else float(t.replace(",", "."))
    return nombre(m[1]), m[2], nombre(m[3]), nombre(m[4])

def ecoutes():
    """Demandes de position en cours pour l'application, d'après Android (hors historique)."""
    lignes = [l.strip()[:170] for l in adb("shell", "dumpsys", "location").splitlines()
              if re.match(rf"\s*\d+/{re.escape(PAQUET)}\S* .*Request\[", l)]
    print("demandes de position :", lignes, flush=True)
    return lignes

def boussole(angle):
    """Tourne l'appareil virtuel, tenu debout, vers cette direction magnétique."""
    a = math.radians(angle)
    adb("emu", "sensor", "set", "acceleration", "0:9.81:0")
    adb("emu", "sensor", "set", "magnetic-field", f"{-20 * math.sin(a):.2f}:-43:{-20 * math.cos(a):.2f}")

def direction_lue(attendu, tolerance=12):
    """Attend que le compteur affiche cette direction, à l'arrêt."""
    for _ in range(12):
        description = trouver(r"TRIP .*ODO").get("content-desc")
        m = re.search(r"cap (\d+)°", description)
        ecart = abs((int(m[1]) - attendu + 180) % 360 - 180) if m else 999
        if ecart <= tolerance:
            break
        time.sleep(2)
    print(f"boussole vers {attendu}° :", description, flush=True)
    assert ecart <= tolerance, "la direction ne suit pas la boussole à l'arrêt"

def limite(attendue):
    """Vérifie la vitesse limite affichée sous les réglages du compteur."""
    trouver(rf"^Vitesse limite, {attendue}$")
    trouver(rf"^{attendue}$")
    print("vitesse limite :", attendue, flush=True)

def choisir_cadran(avant, apres):
    toucher(rf"^Cadran agrandi sous, {avant}$")
    toucher(rf"^{apres}$")
    trouver(rf"^Cadran agrandi sous, {apres}$")

def glisser_limite(de, vers):
    """Fait glisser le curseur, d'une part à l'autre de sa course (de 0 à 1)."""
    x1, y1, x2, y2 = map(int, re.findall(r"\d+", trouver(r"^Vitesse limite, ", classe="SeekBar").get("bounds")))
    marge = (x2 - x1) * .05
    place = lambda part: str(int(x1 + marge + part * (x2 - x1 - 2 * marge)))
    adb("shell", "input", "swipe", place(de), str((y1 + y2) // 2), place(vers), str((y1 + y2) // 2), "600")
    time.sleep(1.5)

def limite_lue():
    return int(re.search(r"(\d+)", trouver(r"^Vitesse limite, ", classe="SeekBar").get("content-desc"))[1])

def vitesse():
    """Une sortie en mer simulée : 14,2 nœuds au départ de Saint-Malo, cap au nord-ouest."""
    latitude, longitude = 48.6480, -2.0400
    position(latitude, longitude)
    toucher(r"^Vitesse$")
    trouver(r"While using the app", essais=15)
    capture("33-autorisation")
    toucher(r"^While using the app$")
    trouver(r"^GPS ±", essais=30)
    capture("34-vitesse-arret")

    # À l'arrêt, la rose et la carte suivent la boussole.
    for angle in (90, 180, 315):
        boussole(angle)
        direction_lue(angle)
        capture(f"49-arret-boussole-{angle}")
        carte_remplie(f"49-arret-boussole-{angle}")
    boussole(0)
    fausse_vitesse()
    carte_detachee()
    reprises()
    toucher(r"^Remettre le trajet à zéro$")
    toucher(r"^Effacer$")
    avant = compteur()[3]
    with EnRoute((latitude, longitude), 14.2, 312) as route:
        time.sleep(42)
        capture("35-vitesse")
        carte_remplie("35-vitesse")
        print("satellites :", [l.strip()[:120] for l in adb("shell", "dumpsys", "location").splitlines() if re.search(r"cn0", l, re.I)][:6], flush=True)
        assert ecoutes(), "aucune demande de position alors que le compteur est affiché"
        noeuds, unite, trajet, total = compteur()
        if not (unite == "NŒUDS" and noeuds and 13.5 < noeuds < 15):
            diagnostic("vitesse incorrecte")
        description = trouver(r"TRIP .*ODO").get("content-desc")
        assert re.search(r"max 1[34],", description) and re.search(r"cap 31\d° NO", description), "maximum ou cap incorrect"
        coordonnees = trouver(r"^48°\d\d,\d{3}' N   2°\d\d,\d{3}' W$").get("text")
        attendues = [abs(v) % 1 * 60 for v in (route.latitude, route.longitude)]
        lues = [float(t.replace(",", ".")) for t in re.findall(r"°(\d\d,\d{3})'", coordonnees)]
        print("coordonnées :", coordonnees, flush=True)
        assert all(abs(a - b) < .03 for a, b in zip(attendues, lues)), "coordonnées incorrectes"
        assert .15 <= trajet <= .3 and abs(total - avant - trajet) < .11, "trajet incorrect"
        toucher(r"^Unité de vitesse, NŒUDS$")
        kmh, unite, trajet_km, _ = compteur()
        assert unite == "KM/H" and abs(kmh - noeuds * 1.852) < 1 and -.15 < trajet_km - trajet * 1.852 < .4, "conversion incorrecte"
        toucher(r"^Unité de vitesse, KM/H$")
        toucher(r"^Unité de vitesse, MPH$")
    latitude, longitude = route.latitude, route.longitude
    position(latitude, longitude)
    time.sleep(6)
    trajet = compteur()[2]

    # Écran éteint : deux milles parcourus ne doivent rien ajouter.
    adb("shell", "input", "keyevent", "KEYCODE_SLEEP")
    time.sleep(3)
    time.sleep(7)
    assert not ecoutes(), "le GPS reste demandé écran éteint"
    for _ in range(12):
        latitude += .0028
        position(latitude, longitude, 14.2)
        time.sleep(1)
    adb("shell", "input", "keyevent", "KEYCODE_WAKEUP")
    adb("shell", "wm", "dismiss-keyguard")
    trouver(r"^GPS ±", essais=30)
    position(latitude, longitude)
    time.sleep(4)
    apres = compteur()
    assert abs(apres[2] - trajet) < .06, "le trajet a compté écran éteint"

    toucher(r"^Remettre le trajet à zéro$")
    capture("36-remise-a-zero")
    toucher(r"^Effacer$")
    _, _, trajet, reste = compteur()
    assert trajet == 0 and reste > .1, "remise à zéro incorrecte"

    # Une mer où il fait jour quand il fait nuit à Saint-Malo : la carte doit y être claire.
    position(16.2250, -61.5450)
    time.sleep(12)
    capture("37-vitesse-guadeloupe")
    position(48.6500, -2.0500)
    time.sleep(8)
    adb("shell", "settings", "put", "system", "user_rotation", "1")
    time.sleep(4)
    capture("38-vitesse-paysage")
    adb("shell", "settings", "put", "system", "user_rotation", "0")
    time.sleep(4)
    adb("shell", "input", "keyevent", "BACK")
    trouver(r"^Saint-Malo\. ")
    time.sleep(3)
    assert not ecoutes(), "le GPS reste demandé sur un autre onglet"

    # Réglages : carte terrestre et km/h.
    toucher(r"^Réglages$")
    toucher(r"^Unité de vitesse, Nœuds$")
    toucher(r"^km/h$")
    trouver(r"^Cadran agrandi sous, 10 km/h$")

    # Vitesse limite : l'ascenseur s'arrête à la fin du cadran agrandi, qui la ramène avec lui.
    limite("6 km/h")
    choisir_cadran("10 km/h", "40 km/h")
    limite("6 km/h")
    glisser_limite(6 / 40, .6)
    lue = limite_lue()
    assert 20 <= lue <= 28, f"ascenseur : {lue}"
    glisser_limite(lue / 40, 1.1)
    limite("40 km/h")
    toucher(r"^Plus$")
    limite("40 km/h")
    toucher(r"^Moins$")
    limite("39 km/h")
    capture("50-limite-39")
    choisir_cadran("40 km/h", "20 km/h")
    limite("20 km/h")
    choisir_cadran("20 km/h", "Jamais")
    capture("51-limite-grisee")
    choisir_cadran("Jamais", "10 km/h")
    limite("10 km/h")
    glisser_limite(1, -.1)
    limite("aucune")
    for _ in range(6):
        toucher(r"^Plus$")
    limite("6 km/h")
    toucher(r"^Carte du compteur, Marine")
    toucher(r"^Terrestre$")
    toucher(r"^En haut de la carte, La direction suivie$")
    toucher(r"^Toujours le nord$")
    capture("39-reglages-vitesse")
    adb("shell", "input", "keyevent", "BACK")
    toucher(r"^Vitesse$")
    assert compteur()[1] in (None, "KM/H"), "unité des réglages ignorée"
    trouver(r"^Unité de vitesse, KM/H$")
    time.sleep(6)
    capture("40-vitesse-terrestre")

    # Nord en haut : cap au nord-est, seule la flèche tourne.
    with EnRoute((48.6500, -2.0500), 14.2, 45):
        time.sleep(18)
        capture("47-nord-en-haut")
        carte_remplie("47-nord-en-haut")
        assert "NE" in trouver(r"TRIP .*ODO").get("content-desc"), "cap nord-est non reconnu"

    # Allure de port : cadran agrandi, orange puis rouge ; au large, cadran habituel ; puis retour.
    lieu = (48.6500, -2.0500)
    for noeuds, echelle, nom in ((2.8, "0-10", "42-port-5-km-h"), (4.1, "0-10", "43-port-trop-vite"), (14.2, "0-80", "44-large"), (48.6, "0-120", "52-route-90"), (70.2, "0-160", "53-route-130"), (54, "0-120", None), (32.4, "0-80", None), (2.8, "0-10", None)):
        with EnRoute(lieu, noeuds, 45) as route:
            time.sleep(10)
            description = trouver(r"TRIP .*ODO").get("content-desc")
            print("cadran agrandi :", description, flush=True)
            assert description.endswith(echelle), "échelle du compteur incorrecte"
            lue = float(description.split()[0].replace(",", "."))
            assert abs(lue - noeuds * 1.852) < 1, "vitesse incorrecte"
            if nom:
                capture(nom)
        lieu = route.latitude, route.longitude
    position(48.6500, -2.0500)
    toucher(r"^Horloge$")

    # Balises marines sur la carte tournée.
    toucher(r"^Réglages$")
    toucher(r"^Carte du compteur, Terrestre$")
    toucher(r"^Marine")
    toucher(r"^En haut de la carte, Toujours le nord$")
    toucher(r"^La direction suivie$")
    choisir_cadran("10 km/h", "40 km/h")
    glisser_limite(6 / 40, .6)
    lue = limite_lue()
    adb("shell", "input", "keyevent", "BACK")
    toucher(r"^Vitesse$")
    with EnRoute((48.6500, -2.0500), 14.2, 45):
        time.sleep(18)
        capture("48-marine-direction-en-haut")
        carte_remplie("48-marine-direction-en-haut")
        description = trouver(r"TRIP .*ODO").get("content-desc")
        print(f"limite {lue} km/h :", description, flush=True)
        assert description.endswith("0-40"), "le cadran agrandi jusqu'à 40 km/h ne s'affiche pas"
    position(48.6500, -2.0500)
    toucher(r"^Horloge$")
    print("vitesse correcte", flush=True)
    methode_de_hauteur()

def onglets():
    """Parcourt les écrans par balayage, puis imprime le calendrier."""
    balayer()
    trouver(r"^Saint-Malo · Aujourd'hui$")
    trouver(r"^Marée haute$")
    capture("20-jour")
    durees_des_marees()
    toucher(r"^Jour suivant$")
    trouver(r"^Lundi 28 décembre$" if time.gmtime()[1:3] == (12, 27) else r"^Saint-Malo$")
    balayer()
    trouver(r"^Imprimer$")
    capture("21-trente-jours")
    faire_defiler()
    capture("22-trente-jours-suite")
    toucher(r"^Imprimer$")
    trouver(r"Save as PDF|Select a printer|Paper size|Copies", essais=25)
    trouver(r"^1/1$", essais=15)
    capture("23-impression")
    adb("shell", "input", "keyevent", "BACK")
    trouver(r"^Imprimer$", essais=15)
    for _ in range(8):
        if any(re.search(r"c\. 1\d\d", n.get("text") or "") for n in elements()):
            faire_defiler()
            time.sleep(1)
            capture("45-coefficient-100")
            break
        faire_defiler()
    else:
        print("aucun coefficient de 100 ou plus dans les 30 jours", flush=True)
    balayer()
    trouver(r"^Prévision reçue à \d\d:\d\d$", essais=20)
    trouver(r"^\d+ nd (N|NE|E|SE|S|SO|O|NO)$")
    trouver(r"^Vagues \(houle\)$")
    trouver(r"^\d,\d m$")
    graphique = trouver(r"^Températures sur 24 heures : ").get("content-desc")
    print(graphique, flush=True)
    assert len(re.findall(r"\d\d:00 -?\d+°", graphique)) == 9, "graphique incomplet"
    capture("27-meteo")
    faire_defiler()
    capture("28-meteo-suite")
    balayer()
    trouver(r"^Lever de la Lune$")
    trouver(r"\(\d+ %\)$")
    capture("24-lune")
    verifier_lune()
    trouver(r"^[+−] (\d min )?\d+ s$", defiler=True)
    trouver(r"^Saint du jour$", defiler=True)
    capture("29-lune-saint")
    faire_defiler()
    adb("shell", "settings", "put", "system", "user_rotation", "1")
    time.sleep(3)
    capture("25-lune-paysage")
    adb("shell", "settings", "put", "system", "user_rotation", "0")
    time.sleep(3)
    balayer()
    trouver(r"^Ouvrir dans Google Maps$")
    time.sleep(8)
    capture("26-carte")
    balayer(vers_la_gauche=False)
    trouver(r"^Ouvrir dans Google Maps$")
    toucher(r"^Lune$")
    balayer(vers_la_gauche=False)
    trouver(r"^Prévision reçue")
    balayer(vers_la_gauche=False)
    trouver(r"^Imprimer$")
    adb("shell", "input", "keyevent", "BACK")
    trouver(r"^Saint-Malo\. ")
    print("onglets, balayage et impression corrects", flush=True)

# Largeur d'un téléphone étroit (355 dp) : c'est là que les textes risquent d'être coupés.
DENSITE_TELEPHONE = "488"

def lancer():
    adb("shell", "am", "force-stop", PAQUET)
    adb("shell", "monkey", "-p", PAQUET, "-c", "android.intent.category.LAUNCHER", "1")

def verifier_disposition(port, couche=False):
    """L'en-tête, le cadran et les détails ne doivent jamais se chevaucher."""
    # Les trois positions viennent du même relevé : sinon, une rotation en cours fausserait la comparaison.
    trouver(rf"^{port}\. ", essais=30)
    for _ in range(20):
        vus = elements()
        places = []
        for motif in (rf"^{port}\. ", rf"^{port}  ", r"^(Marée|Tide)$"):
            n = next((n for n in vus if re.search(motif, n.get("text") or "") or re.search(motif, n.get("content-desc") or "")), None)
            places.append(n is not None and list(map(int, re.findall(r"-?\d+", n.get("bounds")))))
        # Le cadran est à gauche de l'en-tête en paysage, en dessous en portrait : on attend la fin de la rotation.
        largeur, hauteur = (max(int(re.findall(r"\d+", n.get("bounds"))[i]) for n in vus) for i in (2, 3))
        if all(places) and (largeur > hauteur) == couche:
            break
        time.sleep(1)
    assert all(places), "écran incomplet"
    cadran, entete, details = places
    if couche:
        correct = cadran[2] <= entete[0] and cadran[2] <= details[0] and entete[3] <= details[1]
    else:
        correct = entete[3] <= cadran[1] and cadran[3] <= details[1]
    assert correct, f"éléments superposés : en-tête {entete}, cadran {cadran}, détails {details}"
    print("disposition correcte", "couchée" if couche else "debout", flush=True)

def parcours():
    # Les boîtes « ne répond pas » de l'écran d'accueil virtuel masqueraient l'application.
    adb("shell", "settings", "put", "global", "hide_error_dialogs", "1")
    # Animations de l'application actives, comme sur un vrai téléphone ; sans elles, le tour d'horloge est instantané.
    adb("shell", "settings", "put", "global", "animator_duration_scale", "1")
    adb("shell", "wm", "density", DENSITE_TELEPHONE)
    adb("shell", "input", "keyevent", "BACK")
    adb("install", "-r", APK)
    adb("logcat", "-c", controle=False)
    lancer()
    trouver(r"^Oostende", essais=40)
    capture("01-accueil")
    verifier_disposition("Oostende")

    # Version plus récente sur GitHub : seulement quand cet essai porte un numéro ancien (branche essai/).
    if re.search(r"versionName=0\.", adb("shell", "dumpsys", "package", PAQUET)):
        trouver(r"^Version \d+\.\d+\.\d+ available$", essais=20, defiler=True)
        capture("41-mise-a-jour")
        toucher(r"^Later$")
        assert not any(re.search(r" available$", n.get("text") or "") for n in elements()), "bannière encore là"
        print("annonce de mise à jour correcte", flush=True)
        return
    trouver(r"^Oostende\. (Rising|Falling), ≈ \d\.\d m\. HIGH TIDE \d\d:\d\d\. LOW TIDE \d\d:\d\d\.$")

    toucher(r"^Settings$")
    trouver(r"^Language$")
    toucher(r"^Language, English$")
    toucher(r"^Français$")
    trouver(r"^Langue$")
    capture("02-reglages")

    # Clé de démonstration publiée dans la documentation d'api-maree.fr (quelques ports).
    def champ_cle():
        for _ in range(6):
            champ = next((n for n in elements() if n.get("class", "").endswith("EditText") and n.get("password") == "true"), None)
            if champ is not None:
                x, y = centre(champ)
                adb("shell", "input", "tap", str(x), str(y))
                time.sleep(1)
                return
            faire_defiler()
        raise RuntimeError("champ de la clé introuvable")

    champ_cle()
    adb("shell", "input", "text", "cle-fausse")
    adb("shell", "input", "keyevent", "BACK")
    toucher(r"^Enregistrer et tester$", defiler=True)
    trouver(r"clé api-maree\.fr est refusée", essais=30)
    capture("03-cle-refusee")
    champ_cle()
    adb("shell", "input", "keyevent", "KEYCODE_MOVE_END")
    adb("shell", "input", "keyevent", *["KEYCODE_DEL"] * 12)
    adb("shell", "input", "text", "0" * 32)
    adb("shell", "input", "keyevent", "BACK")
    toucher(r"^Enregistrer et tester$", defiler=True)
    trouver(r"^Clé acceptée", essais=30)
    toucher(r"^Vérifier les mises à jour$", defiler=True)
    trouver(r"^Tu as la dernière version|^Version [\d.]+ disponible", essais=20)

    trouver(r"^Offrir un café", defiler=True)
    capture("04-a-propos")
    trouver(r"^Sources des données", defiler=True)
    faire_defiler()
    capture("05-sources")
    adb("shell", "input", "keyevent", "BACK")

    toucher(r"^Oostende  ")
    trouver(r"^Nieuwpoort$")
    capture("06-ports")
    toucher(r"^Rechercher un port$")
    adb("shell", "input", "text", "malo")
    toucher(r"^Saint-Malo$")
    trouver(r"^Saint-Malo\. .*MARÉE HAUTE \d\d:\d\d", essais=30)
    toucher(r"^Ajouter ou retirer des favoris$")
    capture("07-saint-malo")
    adb("shell", "settings", "put", "system", "accelerometer_rotation", "0")
    onglets()
    cadran_anime()
    vitesse()

    adb("shell", "settings", "put", "system", "accelerometer_rotation", "0")
    adb("shell", "settings", "put", "system", "user_rotation", "1")
    time.sleep(3)
    capture("08-paysage")
    verifier_disposition("Saint-Malo", couche=True)
    adb("shell", "settings", "put", "system", "user_rotation", "0")
    time.sleep(4)

    # Plusieurs démarrages à froid : la disposition doit être bonne à chaque fois.
    for _ in range(4):
        lancer()
        time.sleep(3)
        verifier_disposition("Saint-Malo")

    for nom, taille, couche in (("09-tablette", "1200x1920", False), ("10-tablette-paysage", "1920x1200", True)):
        adb("shell", "wm", "size", taille)
        adb("shell", "wm", "density", "240")
        time.sleep(3)
        lancer()
        time.sleep(3)
        verifier_disposition("Saint-Malo", couche)
        capture(nom)
        for onglet, suffixe in ((r"^Jour$", "jour"), (r"^30 jours$", "calendrier"), (r"^Météo$", "meteo"), (r"^Lune$", "lune"), (r"^Vitesse$", "vitesse")):
            toucher(onglet)
            time.sleep(1)
            capture(f"{nom}-{suffixe}")

    adb("shell", "wm", "size", "reset")
    adb("shell", "wm", "density", DENSITE_TELEPHONE)
    time.sleep(3)

    # Un port de rivière : pas de vagues ; et le vent en km/h.
    lancer()
    toucher(r"^Saint-Malo  ")
    toucher(r"^Rechercher un port$")
    adb("shell", "input", "text", "bordeaux")
    toucher(r"^Bordeaux$")
    toucher(r"^Réglages$")
    toucher(r"^Unité du vent, Nœuds$")
    toucher(r"^km/h$")
    adb("shell", "input", "keyevent", "BACK")
    trouver(r"^\d+ / \d+ km/h$", essais=20)
    toucher(r"^Vent / rafales$")
    trouver(r"^\d+ km/h (N|NE|E|SE|S|SO|O|NO)$", essais=20)
    assert not any(re.search("Vagues|Houle", n.get("text") or "") for n in elements()), "des vagues à Bordeaux"
    capture("30-meteo-bordeaux")
    adb("shell", "input", "keyevent", "BACK")
    toucher(r"^Saint-Malo$", defiler=True)

    # Sans réseau : la copie locale doit suffire après un redémarrage de l'application.
    adb("shell", "cmd", "connectivity", "airplane-mode", "enable")
    time.sleep(3)
    lancer()
    trouver(r"^Saint-Malo\. .*MARÉE HAUTE \d\d:\d\d", essais=30)
    verifier_disposition("Saint-Malo")
    capture("11-hors-ligne")
    toucher(r"^Météo$")
    trouver(r"^Prévision reçue")
    toucher(r"^Horloge$")

    # Un port jamais téléchargé, sans réseau : un message, pas de plantage.
    toucher(r"^Saint-Malo  ")
    toucher(r"^Aber Wrac", defiler=True)
    trouver(r"^Pas de connexion", essais=30)
    capture("12-sans-donnees")
    adb("shell", "cmd", "connectivity", "airplane-mode", "disable")
    toucher(r"^Aber Wrac.*  ")
    toucher(r"^Rechercher un port$")
    adb("shell", "input", "text", "utah")
    toucher(r"Utah")
    time.sleep(4)
    capture("13-nom-long")

    # Les deux sens de marée : l'horloge du téléphone avance de six heures, à Oostende (données embarquées).
    toucher(r"^Sainte-Marie.*  ")
    toucher(r"^Oostende$", defiler=True)
    if "cannot" not in adb("root"):
        time.sleep(5)
        adb("wait-for-device")
        vus = set()
        for tour in range(3):
            description = trouver(r"^Oostende\. ", essais=30).get("content-desc")
            sens = re.search(r"Montante|Descendante", description)[0]
            if sens not in vus:
                vus.add(sens)
                capture(f"46-{sens.lower()}")
            if len(vus) == 2:
                break
            adb("shell", "am", "force-stop", PAQUET)
            adb("shell", "settings", "put", "global", "auto_time", "0")
            instant = int(adb("shell", "date", "+%s")) + 6 * 3600
            adb("shell", "cmd", "alarm", "set-time", str(instant * 1000))
            adb("shell", "date", "-s", f"@{instant}")
            print("heure du téléphone :", adb("shell", "date").strip(), flush=True)
            lancer()
            time.sleep(10)
        assert len(vus) == 2, "un seul sens de marée vu"
    assert adb("shell", "pidof", PAQUET).strip(), "l'application ne tourne plus"

try:
    parcours()
    print("Parcours réussi.")
except Exception as erreur:
    print("ÉCHEC :", erreur)
    try:
        capture("99-echec")
    except Exception as autre:
        print(autre)
    raise SystemExit(1)
finally:
    journal = adb("logcat", "-d", "-t", "8000", controle=False)
    (SORTIE / "journal.txt").write_text(journal, encoding="utf-8")
    for ligne in journal.splitlines():
        if re.search(r"FATAL|E AndroidRuntime|instantmaree.*(died|crash)|Unhandled|MonoDroid|DOTNET", ligne):
            print(ligne)
