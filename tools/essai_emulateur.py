"""Parcourt l'application sur un appareil Android virtuel et enregistre des captures.

Usage : python essai_emulateur.py InstantMaree.apk dossier_captures
"""
import re, subprocess, sys, time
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

def elements():
    for _ in range(6):
        adb("shell", "uiautomator", "dump", "/sdcard/ui.xml", controle=False)
        texte = adb("exec-out", "cat", "/sdcard/ui.xml", controle=False)
        if "<hierarchy" in texte:
            return list(ET.fromstring(texte[texte.index("<?xml"):]).iter("node"))
        time.sleep(1)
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

def onglets():
    """Parcourt les écrans par balayage, puis imprime le calendrier."""
    balayer()
    trouver(r"^Saint-Malo · Aujourd'hui$")
    trouver(r"^Marée haute$")
    capture("20-jour")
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
    balayer()
    trouver(r"^Prévision reçue à \d\d:\d\d$", essais=20)
    trouver(r"^\d+ nd (N|NE|E|SE|S|SO|O|NO)$")
    trouver(r"^Vagues \(houle\)$")
    trouver(r"^\d,\d m$")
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

def lancer():
    adb("shell", "am", "force-stop", PAQUET)
    adb("shell", "monkey", "-p", PAQUET, "-c", "android.intent.category.LAUNCHER", "1")

def verifier_disposition(port, couche=False):
    """L'en-tête, le cadran et les détails ne doivent jamais se chevaucher."""
    # Les trois positions viennent du même relevé : sinon, une rotation en cours fausserait la comparaison.
    trouver(rf"^{port}\. ", essais=30)
    for _ in range(10):
        vus = elements()
        places = []
        for motif in (rf"^{port}\. ", rf"^{port}  ", r"^(Marée|Tide)$"):
            n = next((n for n in vus if re.search(motif, n.get("text") or "") or re.search(motif, n.get("content-desc") or "")), None)
            places.append(n is not None and list(map(int, re.findall(r"-?\d+", n.get("bounds")))))
        if all(places):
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
    adb("shell", "input", "keyevent", "BACK")
    adb("install", "-r", APK)
    adb("logcat", "-c", controle=False)
    lancer()
    trouver(r"^Oostende", essais=40)
    capture("01-accueil")
    verifier_disposition("Oostende")
    trouver(r"^Oostende\. (Rising|Falling), ≈ \d\.\d m\. HIGH TIDE \d\d:\d\d\. LOW TIDE \d\d:\d\d\.$")

    toucher(r"^Settings$")
    trouver(r"^Language$")
    toucher(r"^Language, English$")
    toucher(r"^Français$")
    trouver(r"^Langue$")
    capture("02-reglages")

    # Clé de démonstration publiée dans la documentation d'api-maree.fr (quelques ports).
    champ = next(n for n in elements() if n.get("class", "").endswith("EditText") and n.get("password") == "true")
    x, y = centre(champ)
    adb("shell", "input", "tap", str(x), str(y))
    adb("shell", "input", "text", "cle-fausse")
    adb("shell", "input", "keyevent", "BACK")
    toucher(r"^Enregistrer et tester$")
    trouver(r"clé api-maree\.fr est refusée", essais=30)
    capture("03-cle-refusee")
    adb("shell", "input", "tap", str(x), str(y))
    adb("shell", "input", "keyevent", "KEYCODE_MOVE_END")
    adb("shell", "input", "keyevent", *["KEYCODE_DEL"] * 12)
    adb("shell", "input", "text", "0" * 32)
    adb("shell", "input", "keyevent", "BACK")
    toucher(r"^Enregistrer et tester$")
    trouver(r"^Clé acceptée", essais=30)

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
        for onglet, suffixe in ((r"^Jour$", "jour"), (r"^30 jours$", "calendrier"), (r"^Météo$", "meteo"), (r"^Lune$", "lune")):
            toucher(onglet)
            time.sleep(1)
            capture(f"{nom}-{suffixe}")

    adb("shell", "wm", "size", "reset")
    adb("shell", "wm", "density", "reset")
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
