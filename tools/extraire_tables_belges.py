"""Extrait les marées officielles belges des PDF « Getijtafels » (MDK - afdeling Kust - Vlaamse Hydrografie).

Usage : python extraire_tables_belges.py 2026.pdf 2027.pdf --depuis 2026-12-25 --sortie ../src/InstantMaree.Core/Data/belgique.csv
Dépendance : pip install pdfplumber

Chaque table est lue par la position des mots dans la page (pas de reconnaissance de caractères).
Toute anomalie (heure manquante, deux pleines mers de suite, écart anormal) arrête le script.
"""
import argparse, re, sys
from datetime import datetime, timedelta, timezone
from zoneinfo import ZoneInfo
import pdfplumber

ZONE = ZoneInfo("Europe/Brussels")
PORTS = {"Nieuwpoort": "nieuwpoort", "Oostende": "oostende", "Blankenberge": "blankenberge", "Zeebrugge": "zeebrugge"}
MOIS = ["januari", "februari", "maart", "april", "mei", "juni", "juli", "augustus", "september", "oktober", "november", "december"]
JOURS = ["ma", "di", "wo", "do", "vr", "za", "zo"]
HEURE = re.compile(r"^\d{2}:\d{2}$")

def lignes(page):
    """Regroupe les mots par ligne, d'après leur position verticale."""
    groupes = []
    # Le PDF garde, hors du bord droit, le contenu masqué de la page voisine : on l'écarte.
    mots = [m for m in page.extract_words() if 0 <= m["x0"] < page.width]
    for mot in sorted(mots, key=lambda m: m["bottom"]):
        if groupes and abs(groupes[-1][0]["bottom"] - mot["bottom"]) < 4:
            groupes[-1].append(mot)
        else:
            groupes.append([mot])
    return [sorted(g, key=lambda m: m["x0"]) for g in groupes]

def lire(pdf_path):
    marees = {p: [] for p in PORTS.values()}
    vus = set()
    with pdfplumber.open(pdf_path) as pdf:
        for page in pdf.pages:
            lg = lignes(page)
            if not lg:
                continue
            titre = [m["text"] for m in lg[0]]
            if len(titre) != 3 or titre[0] not in PORTS or titre[1] not in MOIS:
                continue
            port, mois, annee = PORTS[titre[0]], MOIS.index(titre[1]) + 1, int(titre[2])
            vus.add((port, mois))
            milieu = page.width / 2
            for moitie in (0, 1):
                jour = None
                for ligne in lg[1:]:
                    mots = [m["text"] for m in ligne if (m["x0"] >= milieu) == bool(moitie)]
                    for i in range(len(mots) - 1):
                        if re.fullmatch(r"\d{2}", mots[i]) and mots[i + 1] in JOURS:
                            jour = datetime(annee, mois, int(mots[i]))
                            assert JOURS[jour.weekday()] == mots[i + 1], (port, jour, mots)
                            mots = mots[i + 2:]
                            break
                    if len(mots) > 4 and mots[0] in ("NM", "VM", "EK", "LK"):
                        mots = mots[1:]
                    if not any(HEURE.match(m) for m in mots):
                        continue
                    assert len(mots) == 4 and jour, (port, annee, mois, mots)
                    for (h, dm), genre in ((mots[0:2], "H"), (mots[2:4], "B")):
                        if h == "-":
                            assert dm == "-"
                            continue
                        hh, mm = map(int, h.split(":"))
                        marees[port].append((jour + timedelta(hours=hh, minutes=mm), genre, int(dm)))
    assert len(vus) == 48, f"{pdf_path} : {len(vus)} pages mensuelles au lieu de 48"
    return marees

def en_utc(liste):
    """Heure locale -> UTC. Au passage à l'heure d'hiver, l'heure double est tranchée par l'écart avec la marée précédente."""
    res = []
    for local, genre, dm in sorted(liste):
        choix = {local.replace(tzinfo=ZONE, fold=f).astimezone(timezone.utc) for f in (0, 1)}
        cible = timedelta(hours=6, minutes=12)
        utc = min(choix, key=lambda u: abs((u - res[-1][0]) - cible)) if res else min(choix)
        assert utc.astimezone(ZONE).replace(tzinfo=None) == local, f"heure inexistante {local}"
        res.append((utc, genre, dm))
    return res

def controler(port, l):
    for a, b in zip(l, l[1:]):
        ecart = (b[0] - a[0]).total_seconds() / 3600
        assert a[1] != b[1], (port, a, b, "deux marées du même type")
        assert 4.5 < ecart < 8.5, (port, a, b, f"écart {ecart:.2f} h")
        assert (a[2] > b[2]) == (a[1] == "H"), (port, a, b, "hauteurs incohérentes")

if __name__ == "__main__":
    ap = argparse.ArgumentParser()
    ap.add_argument("pdf", nargs="+"); ap.add_argument("--depuis", required=True); ap.add_argument("--sortie", required=True)
    o = ap.parse_args()
    total = {p: [] for p in PORTS.values()}
    for f in o.pdf:
        for p, l in lire(f).items():
            total[p] += l
    depuis = datetime.fromisoformat(o.depuis).replace(tzinfo=timezone.utc)
    with open(o.sortie, "w", encoding="utf-8", newline="\n") as s:
        s.write("# Source : MDK - afdeling Kust - Vlaamse Hydrografie (Getijtafels). Heures UTC, hauteurs en dm.\n")
        for p, l in total.items():
            l = en_utc(l)
            controler(p, l)
            ecarts = [(b[0] - a[0]).total_seconds() / 3600 for a, b in zip(l, l[1:])]
            print(f"{p}: {len(l)} marées contrôlées, écarts de {min(ecarts):.2f} à {max(ecarts):.2f} h", file=sys.stderr)
            for u, g, dm in l:
                if u >= depuis:
                    s.write(f"{p};{u:%Y-%m-%dT%H:%M};{g};{dm}\n")
