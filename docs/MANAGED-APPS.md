# Vom MatLauncher verwaltete Apps – verbindliche Schnittstelle

Stand 31.12.2026. Gilt für den MatLauncher ab dem Release vom 21.12.2026 und für jede Desktop-App, die er installiert (`LauncherLink` in ihrem
Core, eine Kopie von [tools/app-side/LauncherLink.cs](../tools/app-side/LauncherLink.cs)).

## Was gilt

1. **Der MatLauncher aktualisiert keine offene App.** Das Setup einer App beendet sie, deshalb:
   - Offen heißt: Die App hat ein Fenster (auch ein minimiertes). **Eine App, die nur im Tray wartet, wird sofort aktualisiert**
     (`AppActivity`: `NotRunning` | `InTray` | `InUse`; Windows: kein sichtbares Fenster, Werkzeugfenster wie die Widgets von ThixBar zählen nicht;
     macOS: nicht im Dock). In den ersten 15 Sekunden nach ihrem Start zählt eine App als offen, denn ihr Fenster kommt vielleicht noch.
   - Das automatische Update und „Alle aktualisieren“ lassen eine offene App aus. Ihr Update wartet, bis sie geschlossen oder nur noch im Tray ist;
     der Launcher sieht alle 30 Sekunden nach und spielt es dann ein (`AppService.UpdateWhenClosed`, `UpdateClosedAppsAsync`).
   - **Nach dem Update ist die App, wie sie vorher war:** zu, im Tray (`trayArgument` im Katalog, sonst `--tray`) oder mit ihrem Fenster. Darum ruft
     der Launcher ihr Setup mit `--quiet` auf, nicht mit `--update`: `--quiet` behält über einer installierten App alle Einstellungen und startet sie
     nicht. Auch nach einem Setup, das scheitert, startet er eine beendete App wieder.
   - Apps mit `worksInTray` im Katalog (ThixFlash schreibt dort einen Stick) und MSI-Apps unter Windows (ThixShot) warten auch im Tray, bis sie
     beendet sind. Unter Linux wartet jede laufende App.
   - Startet der Launcher beim Anmelden am Computer, kommen die Updates als Erstes („Apps automatisch aktualisieren“ an). Ohne Netz versucht er es
     bald wieder, erst nach 15 Sekunden, dann immer seltener. Die Apps im Autostart startet das System selbst: Sie laufen dann schon im Tray und werden dort aktualisiert.
   - „Aktualisieren“ von Hand fragt bei einer offenen App: **Nach dem Schließen aktualisieren** (Standard), **Beenden und aktualisieren**,
     **Abbrechen** (`AppOpenDialog`). Apps mit stundenlangen Aufträgen (`leaveAloneWhileRunning`: ThixRescue, ThixShred) werden nie aus dem
     Launcher beendet: für sie gibt es nur „Nach dem Schließen aktualisieren“.
   - Die Frage vor dem Start („Aktualisieren und starten“) kommt nur, wenn die App nicht schon läuft – sonst kommt nur ihr Fenster nach vorn.
2. **Eine App, die der MatLauncher installiert hat, aktualisiert sich nicht selbst.** Sie erkennt das an ihrer Merkdatei (unten) und zeigt unter
   Einstellungen › Updates statt ihrer eigenen Updates: „Updates kommen über den MatLauncher“ mit dem Knopf „Im MatLauncher öffnen“.
3. **Ohne MatLauncher aktualisiert sich jede App wieder selbst**: direkt geladen, die Merkdatei fehlt, oder der Launcher, den sie nennt, ist nicht
   mehr da (deinstalliert, auf dem Mac gelöscht). Eine App darf nie ohne Updates zurückbleiben.

## Die Merkdatei

Ort, je Benutzer:

| System  | Ordner |
|---------|--------|
| Windows | `%LOCALAPPDATA%\Thix\MatLauncher\managed\` |
| macOS   | `~/Library/Application Support/Thix/MatLauncher/managed/` |
| Linux   | `~/.local/share/Thix/MatLauncher/managed/` |

Eine Datei je App: `<App-ID des Katalogs>.json` (die `id` aus `docs/catalog.json`, z. B. `thixclip.json`, `matnote.json`, `thixwrite.json`).

```json
{
  "format": 1,
  "app": "thixclip",
  "launcher": "C:\\Users\\anna\\AppData\\Local\\Programs\\MatLauncher\\MatLauncher.exe",
  "executable": "C:\\Users\\anna\\AppData\\Local\\Programs\\ThixClip\\ThixClip.exe",
  "showApp": ["--show-app", "thixclip"],
  "writtenAt": "2026-12-21T10:15:00.0000000+01:00"
}
```

- `launcher`: die Programmdatei des installierten MatLaunchers (macOS: `…/MatLauncher.app/Contents/MacOS/MatLauncher`).
- `executable`: das Programm der App, wie der Launcher es gefunden hat (Windows: die exe; macOS: das Bundle, z. B. `/Applications/ThixClip.app`).
  Daran erkennt eine App ihre Datei, ohne ihre Katalog-ID zu kennen – auch jedes der sechs ThixOffice-Programme.
- `showApp`: die Argumente, mit denen die App ihre Seite im Launcher öffnet. Ein zweiter Start reicht sie an den laufenden Launcher weiter.

**Der Launcher** (`ManagedApps`) schreibt die Datei nach jeder Erkennung für jede installierte App und löscht sie für jede App, die nicht mehr
installiert ist; gleich nach einer Installation und nach dem Entfernen auch. Nur der **installierte** Launcher schreibt (Windows: die exe im
Programmordner; macOS: ein App-Bundle eines Release- oder Nightly-Builds), nie ein Entwicklungslauf oder einer mit eigenem Datenordner.
Deinstalliert sich der Launcher, löscht er den ganzen Ordner.

**Die App** (`LauncherLink`) sucht unter den Dateien des Ordners die, deren `executable` ihr eigenes Programm ist (Windows: dieselbe exe;
macOS: das Bundle, aus dem sie läuft), höchstens alle 30 Sekunden. Sie gilt als verwaltet, wenn:

- es diese Datei gibt und sie sich lesen lässt,
- `format` genau `1` ist,
- die Datei unter `launcher` existiert.

Sonst – auch bei kaputter Datei oder anderem Format – aktualisiert sie sich selbst wie bisher.

## In den Apps

Ausgerollt mit `node tools/managed-rollout.mjs <Repo-Ordner> …` (legt `LauncherLink.cs` ins Core, ändert `UpdateService` und die Updates-Seite):

- `LauncherLink.IsManaged` – die Prüfung oben; `LauncherLink.AppId` – die ID aus der Datei; `LauncherLink.ShowInLauncher()` startet den Launcher
  mit `--show-app <ID>`.
- `UpdateService.CanUpdate` jeder App wird `false`, solange sie verwaltet ist: keine eigene Prüfung, kein Download, kein Hinweis „Update verfügbar“.
- Einstellungen › Updates: die Karte „Updates kommen über den MatLauncher“ mit dem Knopf „Im MatLauncher öffnen“; „Nach Updates suchen“ und die
  Schalter für automatische Updates sind gesperrt, solange die App verwaltet ist.
- Das ändert nichts an Richtlinien (`DisableUpdates`) und lokalen Builds: beide schalten die Updates weiter selbst ab.

## MatTalk und MatCloud

Bei der Erstinstallation erhält MatTalk wie die anderen Cloud-Apps eine einmalige Anmeldung für die App-ID `talk`, wenn
der Launcher angemeldet ist und „Neue Apps gleich verbinden“ aktiv ist. Updates behalten die bisherige Anmeldung.

Ein bereits installiertes MatTalk kann mit `--connect-app mattalk` eine neue Anmeldung anfordern. Das funktioniert auch bei
laufendem Launcher. Der Launcher prüft den eingebauten Katalog, die erkannte Installation und die Verwaltungsdatei. Vor der
Freigabe zeigt er App, Konto und Server zur Bestätigung an. Abbrechen ist vorausgewählt. Bei gesperrter Cloud oder deaktivierter
Verbindung erfolgt keine Übergabe. Die App holt die Anmeldung über `CloudHandoff` ab. Weitere Argumente sind unzulässig.

Das Feld `installer` im Update-Manifest bestimmt die Fragen bei der Erstinstallation. Bei einer MSI-Installation wendet
die installierte App die gewählten Optionen anschließend mit `--configure` an. MatTalk unterstützt Desktopverknüpfung
(Windows), Autostart und Minimieren in den Infobereich. Ein Update verändert diese Einstellungen nicht.
