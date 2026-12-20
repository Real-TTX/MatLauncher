# Vom MatLauncher verwaltete Apps – verbindliche Schnittstelle

Stand 21.12.2026. Gilt für den MatLauncher ab 0.1.286 und für jede Desktop-App, die er installiert (MatDesktop ab 0.6.2, `MatLauncherLink`).

## Was gilt

1. **Der MatLauncher aktualisiert keine offene App.** Das Setup einer App beendet sie, deshalb:
   - Das automatische Update und „Alle aktualisieren“ lassen jede laufende App aus. Ihr Update wartet, bis sie geschlossen ist; der Launcher sieht
     jede Minute nach und spielt es dann ein (`AppService.UpdateWhenClosed`, `UpdateClosedAppsAsync`).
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

Eine Datei je App: `<App-ID des Katalogs>.json` (die `id` aus `docs/catalog.json`, z. B. `thixclip.json`, `matnote.json`, `thixwrite.json`).

```json
{
  "format": 1,
  "app": "thixclip",
  "launcher": "C:\\Users\\anna\\AppData\\Local\\Programs\\MatLauncher\\MatLauncher.exe",
  "showApp": ["--show-app", "thixclip"],
  "writtenAt": "2026-12-21T10:15:00.0000000+01:00"
}
```

- `launcher`: die Programmdatei des installierten MatLaunchers (macOS: `…/MatLauncher.app/Contents/MacOS/MatLauncher`).
- `showApp`: die Argumente, mit denen die App ihre Seite im Launcher öffnet. Ein zweiter Start reicht sie an den laufenden Launcher weiter.

**Der Launcher** (`ManagedApps`) schreibt die Datei nach jeder Erkennung für jede installierte App und löscht sie für jede App, die nicht mehr
installiert ist; gleich nach einer Installation und nach dem Entfernen auch. Nur der **installierte** Launcher schreibt (Windows: die exe im
Programmordner; macOS: ein App-Bundle eines Release- oder Nightly-Builds), nie ein Entwicklungslauf oder einer mit eigenem Datenordner.
Deinstalliert sich der Launcher, löscht er den ganzen Ordner.

**Die App** liest die Datei beim Prüfen auf Updates (nicht nur beim Start). Sie gilt als verwaltet, wenn:

- die Datei da ist und sich lesen lässt,
- `format` genau `1` ist und `app` ihre eigene ID,
- die Datei unter `launcher` existiert.

Sonst – auch bei kaputter Datei oder anderem Format – aktualisiert sie sich selbst wie bisher.

## In den Apps (MatDesktop)

- `MatLauncherLink.IsManaged(appId)` – die Prüfung oben; `MatLauncherLink.ShowInLauncher(appId)` startet den Launcher mit `showApp`.
- `UpdateService.CanUpdate` jeder App wird `false`, solange sie verwaltet ist: keine eigene Prüfung, kein Download, kein Hinweis „Update verfügbar“.
- Einstellungen › Updates: der Hinweis „Updates kommen über den MatLauncher“, der Knopf „Im MatLauncher öffnen“; der Schalter für automatische
  Updates ist ausgeblendet.
