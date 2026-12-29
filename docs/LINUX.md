# MatLauncher und die Apps unter Linux

Seit 29.12.2026, für alle Apps des Stores außer MatTalk. Nur x86-64 (`linux-x64`). Diese Datei beschreibt das Paket, die gemeinsamen Bausteine und
die Grenzen; die Bausteine liegen in [tools/linux](../tools/linux) und werden in jede App kopiert.

## Das Paket

`<Programm>-linux-x64.tar.gz` enthält genau einen Ordner `<Programm>/`:

| Datei | Zweck |
| --- | --- |
| `<Programm>` und seine Bibliotheken | das Programm samt .NET-Laufzeit |
| `linux-app.json` | `id` (die ID des Katalogs), `version`, `executable` |
| `linux-app.png` | das Symbol, 256 × 256 |
| `linux-mime.xml` | eigene Dateitypen, wenn die App welche hat |
| `install.sh` | installiert für den angemeldeten Benutzer, ohne root |

```sh
tar -xzf MatLauncher-linux-x64.tar.gz
./MatLauncher/install.sh            # nach ~/.local/opt/MatLauncher, mit Menüeintrag und Symbol
~/.local/opt/MatLauncher/install.sh --remove   # nimmt alles wieder weg, die Daten der App bleiben
```

Dasselbe `install.sh` läuft von Hand, aus dem MatLauncher und beim Selbst-Update. Schlägt es fehl, bleibt die alte Version.

Kein AppImage und kein Paket einer Distribution: ein AppImage braucht FUSE und trägt keinen Menüeintrag ein, .deb und .rpm brauchen root bei
jedem Update.

## Wo was liegt

| Was | Ort |
| --- | --- |
| Programme | `~/.local/opt/<Programm>` |
| Menü, Symbol, Dateitypen | `~/.local/share/applications`, `icons/hicolor`, `mime` |
| Autostart | `~/.config/autostart/<Programm>.desktop` |
| Daten | `~/.local/share/<Programm>` bzw. `~/.local/share/Thix/…` |
| Merkdateien des Launchers (MANAGED-APPS.md) | `~/.local/share/Thix/MatLauncher/managed/` |
| Schlüssel und Kennwörter | Schlüsselbund des Desktops (libsecret); ohne ihn eine Datei nur für den Benutzer in `~/.local/share/Thix/secrets` |

## Der MatLauncher

- `LinuxAppSystem` erkennt eine App an `linux-app.json`. Der Katalog nennt das Programm: `"linux": { "executable": "ThixClip" }`. Apps ohne diesen
  Teil zeigt der Store unter Linux nicht.
- Eine laufende App beendet er nie (`NeverEndsApps`): ihr Update wartet, bis sie geschlossen ist.
- Persönliche Apps gibt es unter Linux nicht.

## Gemeinsame Bausteine (tools/linux)

| Datei | Inhalt | Braucht |
| --- | --- | --- |
| `LinuxApp.cs` | Paket, Update, Autostart, Schlüsselbund, Papierkorb, Terminal | libsecret (sonst Datei) |
| `LinuxShares.cs` | Netzwerkfreigaben: eingehängte und die der Dateiverwaltung (GVfs) | – |
| `LinuxWebView.cs` | Webseiten im Fenster | `libwebkit2gtk-4.1-0` |
| `LinuxDisks.cs` | Datenträger: Liste, Schutz der Systemplatte, Zugriff über `pkexec` | `lsblk`, Polkit |
| `LinuxDesk.cs` | X11: globale Tastenkürzel, Zwischenablage, Fenster | libX11, libXtst |
| `package-linux.sh`, `install.sh`, `smoke-linux.sh` | Paket bauen, installieren, in der CI starten | – |

**Nur hier ändern**, dann in die Apps kopieren: `node tools/linux/copy.mjs ../ThixClip ../MatPaperDesktop …` (`--check` nennt nur die Abweichungen).
Was einer App eigen ist, steht in ihrer `scripts/linux-app.conf`.

## Grenzen

- **Wayland:** ein Programm darf dort weder Tasten anderer Programme abfangen noch Eingaben senden. Das globale Tastenkürzel und das direkte
  Einfügen von ThixClip und ThixFred gehen deshalb nur in einer X11-Sitzung, ThixGlide läuft nur dort. ThixShot fragt den Desktop nach dem Bild
  (Portal), Bildschirmvideos gehen nur unter X11.
- **Desktops ohne Symbolbereich** (GNOME ohne Erweiterung, z. B. Fedora und Debian): eine App mit „Anwendung ins Tray minimieren“ läuft nach dem
  Schließen ohne Symbol weiter. Ein neuer Start holt ihr Fenster zurück; ohne diese Einstellung beendet das Schließen sie, und ihr Update kommt dran.
- **MatPhoto:** Videos zeigen nur ihr Vorschaubild; die eigenen Video-Bibliotheken gibt es für Windows und macOS.
- **MatDrive:** ein normaler Ordner, alle Dateien liegen lokal. Platzhalter gibt es nur unter Windows und macOS.
- **MatDesk:** kein unbeaufsichtigter Zugriff und kein H.264; QuickDesk gibt es für Linux nicht.
- **ThixBar:** eine eigene Leiste am oberen Rand des Bildschirms statt in der des Desktops.
- **ThixSense:** was der Kernel meldet. Lüfter und Spannungen brauchen das Modul des Mainboards (`sensors-detect`).
- **ThixCleaner:** Reinigung, Speicheranalyse, Duplikate, Verlauf und Profile; Registry, Autostart, Programme und Software-Updates nicht.
- **ThixDock:** nutzt ein vorhandenes Docker, die eigene Engine und das Nachladen der Docker-Programme gibt es nicht.
- **ThixRescue:** Abbilder und Platten lesen geht, ein Ergebnis als Laufwerk einhängen nicht.
- **ThixFlash:** formatiert mit `sfdisk` und `mkfs.*`; große Windows-Abbilder brauchen `wimtools`.
- **ThixPdf, ThixOffice, TapSale:** drucken über CUPS.

## CI

Der Job `linux` läuft auf `ubuntu-latest`: Tests, Paket, dann `smoke-linux.sh` – in einem leeren Benutzerordner installieren, unter Xvfb starten,
ein Fenster abwarten, Bild machen, entfernen. Der Veröffentlichungs-Job wartet auf den Job `linux` und legt das Paket mit SHA-256 ins Manifest (`linux-x64`).

Zwei Prüfungen von Hand, mit den veröffentlichten Paketen:

- `gh workflow run desktop.yml -f verify_linux=true`: der MatLauncher installiert und entfernt jede App des Stores.
- `gh workflow run verify-updates.yml -f apps='[{"repo":"ThixClip"}]'`: die App ersetzt ihre Version 0.0.1 selbst durch die veröffentlichte, und die läuft.
  Nötig nach jeder Änderung am Updater oder an `tools/linux`.
