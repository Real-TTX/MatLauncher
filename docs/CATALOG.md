# Der Katalog des Stores

`docs/catalog.json` ist die **eine Quelle** aller Apps: was es gibt, wo die Builds liegen, wie der Store sie einordnet. Drei lesen sie:

| Wer | Wie |
| --- | --- |
| **MatLauncher** | live von GitHub (`raw.githubusercontent.com/Real-TTX/MatLauncher/main/docs/catalog.json`): beim Start, alle 6 Stunden, bei „Nach Updates suchen“ und beim Öffnen des Stores, höchstens alle 5 Minuten. Eine Kopie steckt im Programm und gilt ohne Verbindung. |
| **thixapps.de** (MatCMS-Plugin `thix-store`) | dieselbe Adresse, 30 Minuten Cache |
| die Tests | die Datei im Repository |

**Eine neue App braucht deshalb kein Release des Launchers.** Ein Push der Datei auf `main` genügt, wenige Minuten später steht die App in
jedem installierten MatLauncher ab der Version, die das kann. `desktop.yml` ignoriert Pushes, die nur den Katalog oder Logos ändern;
`catalog.yml` prüft sie.

## Eine neue App eintragen

1. Die App hat ein öffentliches Repository `Real-TTX/<Repo>` und ein Release im Kanal `release-channel` mit ihrem Manifest.
2. Logo als `src/MatLauncher/Assets/apps/<id>.png` ablegen (256 × 256, aus dem Icon-System).
3. In `docs/catalog.json` unter `apps` einen Eintrag anlegen:

   ```json
   {
     "id": "thixneu",
     "shortName": "neu",
     "name": "ThixNeu",
     "tagline": "Eine Zeile: was sie ist",
     "description": "Ein paar Sätze für die Seite der App.",
     "category": "everyday",
     "relevance": "normal",
     "keywords": ["Excel", "PDF unterschreiben", "invoice"],
     "accent": "#4e08dd",
     "symbol": "rocket",
     "repository": "Real-TTX/ThixNeu",
     "windows": { "executable": "ThixNeu.exe", "uninstallKey": "ThixNeu", "quietArguments": "--update" },
     "mac": { "bundle": "ThixNeu.app", "bundleId": "info.schmoldt.thixneu" },
     "linux": { "executable": "ThixNeu" },
     "cloudApp": "neu",
     "screenshots": [
       { "url": "https://raw.githubusercontent.com/Real-TTX/ThixNeu/main/docs/images/main-light.png", "caption": "Was man sieht" }
     ]
   }
   ```

4. `node tools/catalog.mjs` ausführen. Es ergänzt, was sich aus dem Rest ergibt (Adressen, Prüfsumme des Logos, Funktionen, Tag, Zeit),
   sortiert die Apps und sagt, was fehlt. Dafür fragt es GitHub nach jedem Bild: `dark` steht nur da, wo es neben `…-light.png` auch
   `…-dark.png` gibt, sonst zeigt der Store überall das helle. Ein Bild, das es nicht mehr gibt, meldet es als Fehler.
5. Committen und auf `main` pushen. Auf `dev` ist kein zweiter Commit nötig, auch Nightlies lesen den Katalog von `main`.

Mit `cloudApp` muss die MatCloud die App kennen. Kennt die Kopie des Vertrags im Launcher die App noch nicht, installiert er sie trotzdem.
Sie meldet sich dann beim ersten Start selbst an, bis der Vertrag im Launcher nachgezogen ist.

## Die Felder

| Feld | Bedeutung |
| --- | --- |
| `category` | genau eine der `categories`; ohne gültige steht die App nur unter „Alle Apps“ |
| `relevance` | `top`: für alle, steht überall vorn · `normal` · `special`: Spezialwerkzeug, steht überall hinten und auf der Startseite im Abschnitt „Für besondere Fälle“ |
| `keywords` | Wörter, nach denen Leute suchen und die nicht im Text stehen: das Programm, das sie ersetzt, die Aufgabe, der Dateityp, englische Wörter |
| `accent` | Farbe der App, das untere Ende des Verlaufs im Logo. Weiß muss darauf lesbar sein (4,5 : 1, ein Test prüft es) |
| `added` | Tag der Aufnahme: ordnet „Neu im Store“ und zeigt 14 Tage lang „Neu“ |
| `symbol` | Icon aus MatDesktops Sprite, falls das Logo fehlt |
| `leaveAloneWhileRunning` | Die App arbeitet stundenlang an einem Auftrag und wird nie aktualisiert, solange sie läuft |
| `worksInTray` | Die App arbeitet auch im Tray an etwas, das nicht abbrechen darf (ThixFlash schreibt einen Stick). Ihr Update wartet, bis sie beendet ist |
| `trayArgument` | Damit startet die App ohne Fenster im Tray. Nur nötig, wenn es nicht `--tray` ist |
| `retired` | Der Store bietet die App nicht mehr an. Wer sie installiert hat, behält sie mit Updates |
| `windows.quietArguments` | So installiert und aktualisiert das Setup ohne Fenster. Fehlt es, öffnet sich das Setup und fragt |
| `windows.msiUpgradeCode` | nur für eine MSI-App (ThixShot) |

**Eine App nie einfach löschen**, sondern `"retired": true` setzen. Sonst kennt ein Launcher, der sie nur aus dem Live-Katalog hatte, sie
nicht mehr und kann sie auch nicht mehr entfernen.

Für den ganzen Store:

- `categories`: die Leiste oben und die Abschnitte der Startseite, in dieser Reihenfolge.
- `collections`: Sammlungen quer durch die Kategorien, von Hand gewählt.
- `spotlights`: die Apps auf dem großen Banner mit eigener Überschrift. Wer sie schon hat, sieht zuerst die anderen.
- `searches`: Vorschläge, wenn eine Suche nichts findet.

Diese Texte gibt es deutsch und englisch (`{ "de": …, "en": … }`), die Texte der Apps nur deutsch.

## Was der Launcher prüft

Der Katalog entscheidet, welche Programme der Launcher installiert, startet und entfernt. `CatalogFile` nimmt deshalb nur:

- Repositorys von `Real-TTX` und das Manifest im `release-channel` desselben Repositorys; Bilder nur vom `main` desselben Repositorys,
- schlichte Namen für Programm, Bundle und Deinstallationseintrag, nichts, was dem Launcher selbst gehört, und nichts doppelt,
- ein Logo nur mit der Prüfsumme aus dem Katalog.

Ein Eintrag, der dagegen verstößt, fällt allein heraus (Zeile im Protokoll). Unbekannte Felder stören nicht. Ist die ganze Datei unlesbar oder
älter als die Kopie im Launcher, bleibt der bisherige Katalog. Die Pakete selbst prüft der Launcher wie immer per SHA-256.
Der Katalog kommt damit aus derselben Quelle wie die Pakete und die Updates des Launchers; eine eigene Signatur hat er nicht.

Wer eine App sieht (Öffentlich, Nur freigegeben, Ausgeblendet), regelt weiter der Store auf thixapps.de, siehe
[PERSONAL-APPS.md](PERSONAL-APPS.md) §12.
