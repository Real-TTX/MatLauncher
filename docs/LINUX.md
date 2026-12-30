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
| `LinuxFiles.cs` | temporäre Ordner je Benutzer; Dateien und fertige Mails für andere Programme | xdg-utils |
| `LinuxDesk.cs` | X11: globale Tastenkürzel, Zwischenablage (auch Dateien), Fenster | libX11, libXtst |
| `LinuxShortcut.cs` | Wayland: der Desktop hält das Tastenkürzel (Portal `GlobalShortcuts`) | GNOME ab 48 oder Plasma ab 5.27, NuGet `Tmds.DBus.Protocol` |
| `LinuxClipboard.cs` | Wayland: die Zwischenablage für ein Programm im Hintergrund (`ext-data-control`, auf älteren Desktops `wlr-data-control`) | Plasma, Sway, Hyprland oder COSMIC; `LinuxDesk.cs` |
| `package-linux.sh`, `install.sh`, `smoke-linux.sh` | Paket bauen, installieren, in der CI starten | – |
| `ci-retry.sh` | CI: Zeitgrenze und bis zu drei Versuche für das Hochladen zu GitHub und die Pakete von Ubuntu | – |

**Nur hier ändern**, dann in die Apps kopieren: `node tools/linux/copy.mjs ../ThixClip ../MatPaperDesktop …` (`--check` nennt nur die Abweichungen).
Was einer App eigen ist, steht in ihrer `scripts/linux-app.conf`.

**GTK endet vor dem Programm:** die Webseiten laufen in einem eigenen Thread mit der Schleife von GTK. `LinuxWebView` beendet sie, sobald das Programm endet
(`ProcessExit`), und wartet darauf höchstens eine Sekunde. Liefe sie weiter, zeichnete sie die Seite noch, während der Prozess seine Bibliotheken schon abbaut
(libX11 gibt dabei seine Sperren frei): Wenige von tausend Programmläufen stürzten so im letzten Augenblick ab, nachdem alles gespeichert war. Das gilt für jede
fremde Schleife in einem eigenen Thread.

**`LinuxWebView.Run` nur in Tests:** Mit dem ersten Skript setzt WebKit im Programm einen eigenen Handler für SIGSEGV ein, mit dem .NET nicht zurechtkommt. Von da
an beendet auf manchen Intel-Prozessoren schon eine abgefangene `NullReferenceException` das Programm, und ein Absturz in einer Bibliothek sieht nach .NET aus:
Exitcode 134 („stack smashing detected“) oder 139, zuoberst `libcoreclr.so`. Die wahre Stelle zeigt der Speicherabzug, wenn das Programm mit
`DOTNET_EnableAlternateStackCheck=1` läuft. Wer in einer App ein Skript braucht, gibt dem Handler danach `SA_ONSTACK` zurück (`sigaction`).

## Tastatur, Dateien, Schlüsselbund, Tray

- **Zeichen einer Taste:** Avalonia nennt unter X11 bei ü ö ä ß @ € kein Zeichen in `KeyDown`, es kommt erst als Text, und nur, wenn niemand die Taste
  vorher nimmt. Eine App, die Tasten weiterreicht (MatGate, MatDesk), wartet deshalb auf den Text (`SessionView.Keys`).
- **Dateien aus der Dateiverwaltung:** Avalonia nimmt unter X11 keine an. `MatFileDrop` (MatDesktop) holt das nach: jedes `MatWindow` hat es, ein
  einfaches `Window` ruft `MatFileDrop.Take(this)` auf. Aus einer App heraus geht es nicht.
- **Dateien in die Zwischenablage:** mit `LinuxDesk.WriteFiles`, nicht mit Avalonia (dort kommt die Liste leer an).
- **Schlüsselbund:** nur über `LinuxApp.SaveSecret`, `ReadSecret`, `DeleteSecret`. Ein Desktop hat einen, ein Testrechner meist nicht: beides prüfen.
- **Gesperrter Schlüsselbund:** meldet sich ein Rechner ohne Kennwort an (von selbst, mit Fingerabdruck), ist er zu. `ReadSecret` lässt den Desktop nach dem Kennwort
  fragen, einmal je Programmlauf; nach einem Nein kommt null. Null heißt dann nicht „weg“: solange `LinuxApp.IsKeyringLocked()` stimmt, vergisst eine App keine
  Verbindung und legt keinen Schlüssel neu an. Ein Abgleich zeigt es an und wartet mit `WaitForKeyringAsync`.
- **Keine Antwort ist nicht „weg“:** ein langsamer Rechner nach der Anmeldung, ein Schlüsselbund, der später startet als die App oder den jemand zwischendurch beendet
  (KeePassXC), eine Sitzung, die gerade endet (der Bus stirbt vor den Apps). `IsKeyringLocked` stimmt auch dann, und erst wenn es seit dem Start der App eine Minute
  lang keinen Schlüsselbund gab oder ein offener das Geheimnis nicht kennt, meldet sie sich ab. Der Thread des Fensters wartet zehn Sekunden auf eine Antwort, dann
  eine Minute lang gar nicht.
- **libsecret merkt sich den Schlüsselbund, mit dem es zuerst sprach.** Startet er neu, fragt es für immer den alten, und kein Geheimnis ist mehr da. `LinuxApp` sieht
  vor jedem Aufruf nach, ob es noch derselbe ist; wer libsecret selbst aufruft, muss das auch.
- **KDE startet KWallet nur für die eigenen Programme:** nach einer Anmeldung ohne Kennwort läuft es oft noch nicht, und der Bus kennt den Schlüsselbund nicht. Wer
  schon eine Brieftasche hat, dem startet `LinuxApp` sie.
- **Speichern und löschen wartet auf niemanden:** ist der Schlüsselbund zu oder gibt es noch keinen, fragt der Desktop, und die App hat ihr neues Geheimnis trotzdem
  sofort. Bis der Schlüsselbund es nimmt, liegt es in der Datei.
- **KWallet und libsecret** verstehen sich bei einem von hundert Programmstarts nicht („Client public key size is invalid“, oder ein Geheimnis fehlt ohne Fehler).
  `LinuxApp` vereinbart dann einen neuen Schlüssel mit ihm; wer libsecret selbst aufruft, muss das auch. Ähnlich GNOME: bei einer von einigen hundert Fragen kommt das
  getippte Kennwort nicht an, der Dialog schließt sich, und der Schlüsselbund bleibt zu. Für die App ist das ein Nein.
- **Geheimnisse im Hintergrund lesen** (`Task.Run`) und dabei keine Sperre halten, die das Fenster braucht: dort wartet `ReadSecret`, solange der Mensch überlegt. Im
  Thread des Fensters höchstens einmal eine Minute, und so lange steht es. Muss er selbst lesen, vorher `await LinuxApp.UnlockAsync(…)`.
- **Listen und Formulare fragen nie:** `IsSecretLocked` sagt, ob ein Geheimnis da ist und nur sein Schlüsselbund zu. Ein leeres Feld heißt dann nicht „vergessen“.
- **Einzelstart und Tray:** `MatSingleInstance` statt eines `Mutex` (der gilt nur je Kernel-Sitzung, ein zweites Programm liefe daneben) und `MatTray`, oder
  `MatTrayHost.Watch` für ein eigenes Symbol: startet die Leiste neu, meldet es sich wieder an.

## Andere Programme, andere Benutzer

- **Temporäre Dateien:** `/tmp` gehört allen Benutzern. Ein fester Name dort gehört dem, der ihn zuerst anlegt: beim zweiten startet die App womöglich nicht, und jeder
  kann hineinsehen. Also `LinuxFiles.TemporaryFolder("ThixData")` oder `Directory.CreateTempSubdirectory`, nie `Path.Combine(Path.GetTempPath(), "ThixData")`.
- **Dateien öffnen:** Programme aus dem Snap Store, unter Ubuntu Firefox und Thunderbird, sehen weder `/tmp` noch versteckte Ordner. `LinuxFiles.Open` statt
  `xdg-open` legt ihnen eine Kopie in ihren eigenen Ordner.
- **Fertige Mails:** `LinuxFiles.OpenMail`. Thunderbird nimmt die `.eml` mit `X-Unsent`, verliert aber einen Anhang aus `xdg-email`. Evolution und KMail nehmen
  `xdg-email`; Evolution zeigt bei der `.eml` nichts an. Mit diesen dreien geprüft.
- **Kennwort (`pkexec`):** es endet mit dem Thread, der es gestartet hat, auch mitten in der Eingabe, und Threads des Pools enden nach 20 Sekunden ohne Arbeit. Also
  über `LinuxDisks` starten oder in einem eigenen Thread, der darauf wartet (ThixGit, `GitService.InstallPackageAsync`).
- **Fehlt ein Programm** (Git, Docker), nennt die App den Weg für dieses System, am besten als Knopf.

## Schrift, Fokus, Zeichnen

- **Schrift:** jede App startet mit `.UseMatFonts()` nach `.UsePlatformDetect()` (MatDesktop). Ohne das nimmt Avalonia auf vielen Desktops die erste
  Schrift des Alphabets, und Code hat keine feste Breite.
- **Breite der Schrift:** DejaVu Sans, die Schrift eines frischen Ubuntu, ist ein Sechstel breiter als Segoe UI, fett ein Viertel. Breiten für Texte deshalb messen
  lassen (`MinWidth`, `Auto`) statt festlegen und an den Bildern von GNOME ansehen; gedruckte Seiten mit festen Spalten setzen sie kleiner.
- **Text, den eine App selbst zeichnet** (SkiaSharp: Druck, PDF, Etiketten): `SKTypeface.Default` kann unter Linux leer sein, der Text fehlt dann ganz.
  Also `MatFonts.Sans` / `MatFonts.Mono` nehmen, in einer Bibliothek ohne Oberfläche `SKFontManager.Default.MatchCharacter('a')`.
- **Fenster ohne Fokus:** `ShowActivated = false` reicht unter Linux nicht. Ein `MatWindow` erledigt es selbst, ein einfaches `Window` braucht
  `MatWindow.TakeNoFocus(this)`, bevor es sich zeigt.
- **Fenster, das sich beim Verlassen schließt:** erst nach 250 ms prüfen, ob es wirklich ohne Fokus ist. X11 meldet den Wechsel spät.

## Grenzen

- **Wayland:** ein Programm darf dort weder Tasten anderer Programme abfangen noch Eingaben senden. Das Tastenkürzel von ThixFred und ThixClip hält
  deshalb der Desktop und fragt einmal danach (`LinuxShortcut`); auf Desktops ohne dieses Portal legt man es in deren Einstellungen an. Kopien
  anderer Programme sieht ein X11-Programm unter GNOME immer, sonst nur, solange es vorn ist; dort hört ThixClip mit `LinuxClipboard` zu. Das direkte
  Einfügen von ThixClip geht nur in einer X11-Sitzung, ThixGlide läuft nur dort. ThixShot fragt den Desktop nach dem Bild (Portal), Bildschirmvideos
  gehen nur unter X11.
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

GitHub und die Paketquellen von Ubuntu hängen ab und zu, ein neuer Versuch geht fast immer. Deshalb steht jeder dieser Aufrufe hinter `scripts/ci-retry.sh`:
`retry 120 gh release upload …`, `create_release …`, `install_packages …`. Ein Lauf zeigt einen verlorenen Versuch als Warnung. `v<version>` bleibt ein Entwurf, bis
alle Dateien da sind; wer den Lauf wiederholt, setzt ihn fort. In einem neuen Ablauf also nie `gh release create`, `gh release upload` oder `apt-get` allein aufrufen.

Sechs Prüfungen von Hand, die ersten fünf mit den veröffentlichten Paketen:

- `gh workflow run desktop.yml -f verify_linux=true`: der MatLauncher installiert und entfernt jede App des Stores.
- `gh workflow run verify-updates.yml -f apps='[{"repo":"ThixClip"}]'`: die App ersetzt ihre Version 0.0.1 selbst durch die veröffentlichte, und die läuft.
  Nötig nach jeder Änderung am Updater oder an `tools/linux`.
- `gh workflow run verify-desktops.yml`: alle Apps auf einem echten GNOME und KDE Plasma ohne Bildschirm (`tools/desktops`). Jede muss ihr Fenster zeigen, einen
  zweiten Start an die erste abgeben und ihr Tray-Symbol nach einem Neustart der Leiste zurückbekommen. Die Bilder liegen drei Tage bei dem Lauf: ansehen.
  Einzelne Apps und 200 %: `-f apps="ThixClip MatPaper" -f scales="1 2"`.
- `gh workflow run verify-desktops.yml -f desktops=none -f distributions="fedora:latest debian:13 opensuse/tumbleweed archlinux"`: jede App mit den Bibliotheken und
  Schriften anderer Distributionen installieren, starten und entfernen. Am 29.12.2026 liefen alle auf Fedora 45, Debian 12 und 13, openSUSE Tumbleweed und Arch.
- `gh workflow run verify-desktops.yml -f desktops=none -f users=true`: zwei Benutzer eines Rechners starten jede App, die des ersten bleibt dabei offen. Nötig,
  wenn eine App etwas außerhalb des Benutzerordners ablegt; was sie in `/tmp` anlegt, steht im Protokoll.
- `gh workflow run verify-desktops.yml -f desktops=none -f keyring=true`: `LinuxApp.cs` mit dem gesperrten Schlüsselbund von GNOME und KDE, samt der echten Frage nach
  dem Kennwort, und mit einem, der nicht läuft, nicht antwortet, später kommt, neu startet oder fehlt. Nötig nach jeder Änderung an den Geheimnissen.
