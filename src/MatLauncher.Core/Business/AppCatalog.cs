using MatCloud.Contract;
using MatLauncher.Core.Models;

namespace MatLauncher.Core.Business;

/// <summary>
/// The Thix apps the launcher knows. A new app is one entry here (and its logo in the app's Assets/apps folder): where it
/// publishes its builds, how its setup runs on Windows, how its bundle is called on macOS and which pictures of its repository
/// (docs/images, the light ones; the store tries "-dark" in the dark theme) the store shows.
/// </summary>
public static class AppCatalog
{
    public static IReadOnlyList<ThixApp> Apps { get; } =
    [
        // Not offered to everybody: the store on thixapps.de holds the rule "Nur freigegeben" for it (docs/PERSONAL-APPS.md §12), so
        // only the accounts it is granted to see it; its builds lie in a public repository like every built-in app's.
        new ThixApp
        {
            Id = "kommaskorrektus",
            ShortName = "komma",
            CloudApp = CloudApps.Komma,
            Features = [AppFeature.Cloud],
            Name = "KommasKorrektus",
            Tagline = "Lektorat und Korrektorat: Manuskripte, Versionen, Änderungen und Anmerkungen",
            Description = "Das Lektoratsbüro auf dem Computer: Manuskripte aus Word und PDF, jeder Durchgang eine Version, die Änderungen " +
                          "gegen die Version davor im Text, Anmerkungen, Stilblatt, die Prüfung von Zeichensetzung und Typografie und der " +
                          "Export nach Word mit Änderungsverfolgung und Kommentaren – auch offline. Mit der MatCloud sind die Projekte auf " +
                          "allen Computern gleich, verknüpfte Projekte gleichen sich mit der Website von KommasKorrektus ab.",
            Icon = "edit",
            // The repository also holds the web app; the desktop app publishes KommasKorrektusSetup.exe and
            // KommasKorrektus-macOS-{arm64,x64}.zip with the manifest kommaskorrektus-update.json into the rolling releases.
            Repository = "Real-TTX/KommasKorrektus",
            Feed = FeedKind.ChannelManifest,
            ManifestFileName = "kommaskorrektus-update.json",
            WindowsExecutable = "KommasKorrektus.exe",
            WindowsUninstallKey = "KommasKorrektus",
            // KommasKorrektusSetup.exe (the program itself) --update installs or updates without a window and starts it in the tray.
            WindowsQuietInstallArguments = "--update",
            MacBundleName = "KommasKorrektus.app",
            MacBundleId = "info.schmoldt.kommaskorrektus",
            ScreenshotFolder = "docs/images/desktop",
            Screenshots =
            [
                new AppScreenshot("main-editor-light.png", "Der Text mit den Änderungen gegen die Version davor"),
                new AppScreenshot("main-compare-light.png", "Zwei Versionen nebeneinander verglichen"),
                new AppScreenshot("main-documents-light.png", "Dokumente eines Projekts mit ihren Versionen"),
                new AppScreenshot("main-check-light.png", "Die Prüfung von Zeichensetzung und Typografie"),
                new AppScreenshot("main-remarks-light.png", "Anmerkungen zum Text"),
            ],
        },
        new ThixApp
        {
            Id = "thixbar",
            ShortName = "bar",
            CloudApp = CloudApps.Bar,
            Features = [AppFeature.Cloud],
            Name = "ThixBar",
            Tagline = "Widgets für Taskleiste und Menüleiste",
            Description = "Werte auf einen Blick in der Taskleiste von Windows und der Menüleiste des Mac: CPU-Last und -Temperatur, " +
                          "Arbeitsspeicher, Netzwerk, Laufwerke, Akku, Home Assistant (Zustände, Räume, Lichter, Schalter, Dimmer und Thermostate), " +
                          "der Energiefluss aus dem Energie-Dashboard von Home Assistant mit dem Verlauf des Tages wie bei einer Solaranlage, die FRITZ!Box " +
                          "(Internet-Geschwindigkeit, Leitung, Geräte online, das Gästenetz zum Ein- und Ausschalten), UniFi " +
                          "(WAN-Bandbreite, Geräte, Internet-Status), REST-APIs per JSON-Pfad und eigene Skripte in PowerShell oder Shell – mehrere " +
                          "Werte je Widget als Text, Kurve, Balken oder Ring, in eigenen Farben. Entitäten und Räume wählst du mit Suche aus; die Widgets " +
                          "weichen den Knöpfen der Taskleiste aus und lassen sich mit der Maus verschieben. Ein Klick öffnet das Fenster des Widgets mit " +
                          "Verlauf, Details und Schnellaktionen; Vorlagen für alles. Mit der MatCloud sind Widgets und Datenquellen auf allen Computern " +
                          "gleich – Token und Passwörter bleiben auf jedem Gerät.",
            Icon = "dashboard",
            Repository = "Real-TTX/ThixBar",
            Feed = FeedKind.ChannelManifest,
            ManifestFileName = "thixbar-update.json",
            WindowsExecutable = "ThixBar.exe",
            WindowsUninstallKey = "ThixBar",
            // ThixBarSetup.exe (the program itself) --update installs or updates without a window and starts ThixBar in the tray.
            WindowsQuietInstallArguments = "--update",
            MacBundleName = "ThixBar.app",
            MacBundleId = "info.schmoldt.thixbar",
            Screenshots =
            [
                new AppScreenshot("main-widgets-light.png", "Deine Widgets mit Live-Wert"),
                new AppScreenshot("widget-energy-light.png", "Energiefluss aus Home Assistant – mit dem Verlauf des Tages"),
                new AppScreenshot("widget-energy-hours-light.png", "Energie je Stunde: woher der Strom kam, wohin er ging"),
                new AppScreenshot("widget-fritz-light.png", "FRITZ!Box: Internet-Geschwindigkeit mit Kurve – und das Gästenetz als Schalter"),
                new AppScreenshot("main-entity-picker-light.png", "Entitäten und Räume von Home Assistant auswählen"),
                new AppScreenshot("widget-window-light.png", "Ein Klick: Werte, Kurve, Details und Schnellaktionen"),
                new AppScreenshot("main-templates-light.png", "Vorlagen für Computer, Home Assistant, UniFi, REST und Skripte"),
                new AppScreenshot("bar-preview-light.png", "In der Taskleiste und in der Menüleiste"),
            ],
        },
        new ThixApp
        {
            Id = "matbill",
            ShortName = "bill",
            CloudApp = CloudApps.Bill,
            Features = [AppFeature.Cloud],
            Name = "MatBill",
            Tagline = "Rechnungen, Angebote und Ausgaben",
            Description = "MatBill für Windows und macOS: Rechnungen und Angebote mit Vorschau wie das PDF, E-Rechnung nach ZUGFeRD und " +
                          "XRechnung, Storno, Zahlungen, Serien und Ausgaben mit Belegen – eine E-Rechnung des Lieferanten füllt sie selbst. Alles liegt " +
                          "als lesbare Dateien statt in einer Datenbank: jede Rechnung als JSON mit ihrem PDF daneben, sortiert nach Jahren. Die Ablage " +
                          "darf auf der NAS liegen – mehrere Computer sehen sie zugleich, eine Nummer gibt es nie doppelt –, in der MatCloud auf allen " +
                          "Geräten oder auf dem MatBill-Server.",
            Icon = "file-text",
            Repository = "Real-TTX/MatBillDesktop",
            Feed = FeedKind.ChannelManifest,
            ManifestFileName = "matbill-update.json",
            WindowsExecutable = "MatBill.exe",
            WindowsUninstallKey = "MatBill",
            // MatBillSetup.exe (the program itself) --update installs or updates without a window and starts MatBill in the tray.
            WindowsQuietInstallArguments = "--update",
            MacBundleName = "MatBill.app",
            MacBundleId = "info.schmoldt.matbill.desktop",
            Screenshots =
            [
                new AppScreenshot("main-overview-light.png", "Die Übersicht: offen, überfällig, Umsatz und Ausgaben"),
                new AppScreenshot("main-invoice-draft-light.png", "Eine Rechnung schreiben"),
                new AppScreenshot("main-invoice-preview-light.png", "Die Vorschau – so wird das PDF"),
                new AppScreenshot("main-invoices-light.png", "Rechnungen mit Stand und Storno"),
                new AppScreenshot("main-company-paper-light.png", "Logo, Farbe und Gestaltung des Papiers"),
            ],
        },
        new ThixApp
        {
            Id = "thixcalc",
            ShortName = "calc",
            CloudApp = CloudApps.Calc,
            Features = [AppFeature.Cloud],
            Name = "ThixCalc",
            Tagline = "Tabellenkalkulation für Zahlen, Listen und Auswertungen",
            Description = "Rechnen wie in Excel: Formeln mit 459 Funktionen unter deutschen Namen, Zahlenformate, Sortieren und Filtern, " +
                          "Drucken und Export als PDF. Excel-Mappen (.xlsx, .xlsm) und CSV-Dateien öffnet und speichert ThixCalc " +
                          "direkt, mit der MatCloud auch in MatDrive.",
            Icon = "table",
            // ThixOffice publishes every app of the suite (ThixWrite, ThixCalc, ThixShow, ThixContacts, ThixMail) into the same rolling releases;
            // the manifest and the package names tell them apart.
            Repository = "Real-TTX/ThixOffice",
            Feed = FeedKind.ChannelManifest,
            ManifestFileName = "thixcalc-update.json",
            WindowsExecutable = "ThixCalc.exe",
            WindowsUninstallKey = "ThixCalc",
            // ThixCalcSetup.exe (the program itself, the same install code as ThixWrite) --update installs or updates without a
            // window: a fresh install takes the default choices (Start menu, "Öffnen mit" for its document types, no desktop
            // shortcut, no default program taken); a running ThixCalc keeps its unsaved changes as recovery files and ends, it is
            // not started again (that would take "--restart").
            WindowsQuietInstallArguments = "--update",
            MacBundleName = "ThixCalc.app",
            MacBundleId = "info.schmoldt.thixcalc",
            Screenshots =
            [
                new AppScreenshot("thixcalc-main-light.png", "Tabellen mit Formeln und Zahlenformaten"),
                new AppScreenshot("thixcalc-main-chart-light.png", "Diagramme aus den Daten der Tabelle"),
                new AppScreenshot("thixcalc-main-formula-light.png", "Formeln mit deutschen Funktionsnamen"),
                new AppScreenshot("thixcalc-dialog-format-cells-light.png", "Zellen formatieren wie gewohnt"),
            ],
        },
        new ThixApp
        {
            Id = "thixcalendar",
            ShortName = "calendar",
            CloudApp = CloudApps.Calendar,
            Features = [AppFeature.Cloud],
            Name = "ThixCalendar",
            Tagline = "Alle Kalender, keine verpasste Erinnerung",
            Description = "Microsoft 365, Google Kalender, ICS-Abos und eigene Kalender in einem Fenster – mit Erinnerungen, die stehen " +
                          "bleiben, bis du sie beantwortest, und Online-Besprechungen mit einem Klick. Mit der MatCloud sind Konten, " +
                          "eigene Kalender und erledigte Erinnerungen auf all deinen Computern gleich.",
            Icon = "calendar",
            Repository = "Real-TTX/ThixCalendar",
            Feed = FeedKind.ChannelManifest,
            ManifestFileName = "thixcalendar-update.json",
            WindowsExecutable = "ThixCalendar.exe",
            WindowsUninstallKey = "ThixCalendar",
            // ThixCalendarSetup.exe --update installs or updates without a window and starts ThixCalendar in the tray.
            WindowsQuietInstallArguments = "--update",
            MacBundleName = "ThixCalendar.app",
            MacBundleId = "info.schmoldt.thixcalendar",
            Screenshots =
            [
                new AppScreenshot("desktop-week-light.png", "Alle Kalender in einer Woche"),
                new AppScreenshot("desktop-month-light.png", "Der Monat auf einen Blick"),
                new AppScreenshot("desktop-reminder-light.png", "Erinnerungen, die stehen bleiben"),
                new AppScreenshot("desktop-editor-light.png", "Termine anlegen und bearbeiten"),
            ],
        },
        new ThixApp
        {
            Id = "thixcleaner",
            ShortName = "clean",
            CloudApp = CloudApps.Clean,
            Features = [AppFeature.Cloud],
            Name = "ThixCleaner",
            Tagline = "Computer reinigen und pflegen",
            Description = "Aufräumen ohne Risiko: Die Zustandsprüfung zeigt mit einem Klick, was sich lohnt – temporäre Dateien, Browser-Caches, " +
                          "Cookies (mit Ausnahmen) und Verlauf, die Registry unter Windows bzw. App-Reste unter macOS. Dazu Autostart, Tweaks (geprüfte " +
                          "versteckte Einstellungen von Windows und macOS), Programme deinstallieren, Software-Updates, Speicher-Analyse und " +
                          "Duplikate. Alles wird vorher gesichert und protokolliert und lässt " +
                          "sich mit einem Klick rückgängig machen; mit der MatCloud sind Profile, Ausnahmen und Cookie-Listen auf allen Computern gleich.",
            Icon = "broom",
            Repository = "Real-TTX/ThixCleaner",
            Feed = FeedKind.ChannelManifest,
            ManifestFileName = "thixcleaner-update.json",
            WindowsExecutable = "ThixCleaner.exe",
            WindowsUninstallKey = "ThixCleaner",
            // ThixCleanerSetup.exe (the program itself) --update installs or updates without a window and starts ThixCleaner in the tray.
            WindowsQuietInstallArguments = "--update",
            MacBundleName = "ThixCleaner.app",
            MacBundleId = "info.schmoldt.thixcleaner",
            Screenshots =
            [
                new AppScreenshot("main-overview-light.png", "Zustandsprüfung mit einem Klick"),
                new AppScreenshot("main-clean-light.png", "Reinigung mit Analyse vorher"),
                new AppScreenshot("main-run-light.png", "Jede Reinigung im Verlauf – mit Rückgängig"),
                new AppScreenshot("main-startup-light.png", "Autostart im Griff"),
                new AppScreenshot("main-tweaks-light.png", "Tweaks – geprüft und mit einem Klick zurück"),
            ],
        },
        new ThixApp
        {
            Id = "thixclip",
            ShortName = "clip",
            CloudApp = CloudApps.Clip,
            Features = [AppFeature.Cloud],
            Name = "ThixClip",
            Tagline = "Zwischenablage-Verlauf",
            Description = "ThixClip merkt sich, was du kopierst – Texte, Links und Bilder samt erkanntem Text – und holt es mit einem " +
                          "Tastenkürzel zurück. Mit der MatCloud ist der Verlauf auf all deinen Computern gleich.",
            Icon = "clipboard",
            Repository = "Real-TTX/ThixClip",
            Feed = FeedKind.ChannelManifest,
            ManifestFileName = "thixclip-update.json",
            WindowsExecutable = "ThixClip.exe",
            WindowsUninstallKey = "ThixClip",
            // ThixClipSetup.exe --update installs or updates without a window and starts ThixClip in the tray.
            WindowsQuietInstallArguments = "--update",
            MacBundleName = "ThixClip.app",
            MacBundleId = "info.schmoldt.thixclip",
            Screenshots =
            [
                new AppScreenshot("main-history-light.png", "Der Verlauf: Texte, Links und Bilder"),
                new AppScreenshot("dialog-viewer-light.png", "Ein Eintrag mit erkanntem Text"),
                new AppScreenshot("main-settings-light.png", "Tastenkürzel und Einstellungen"),
                new AppScreenshot("main-cloud-light.png", "Mit der MatCloud auf allen Computern"),
            ],
        },
        new ThixApp
        {
            Id = "thixcontacts",
            ShortName = "contacts",
            CloudApp = CloudApps.Contacts,
            Features = [AppFeature.Cloud],
            Name = "ThixContacts",
            Tagline = "Adressbuch für Kontakte und Kontaktgruppen",
            Description = "Kontakte verwalten wie in Outlook: Personen mit Adressen, Telefonnummern und Bild, Gruppen, Kategorien und " +
                          "Favoriten, doppelte Kontakte finden und zusammenführen, Import und Export als vCard und CSV, Drucken und " +
                          "Export als PDF. Mit der MatCloud sind die Kontakte auf all deinen Computern und im Browser gleich.",
            Icon = "users",
            // ThixOffice publishes every app of the suite (ThixWrite, ThixCalc, ThixShow, ThixContacts, ThixMail) into the same rolling
            // releases; the manifest and the package names tell them apart.
            Repository = "Real-TTX/ThixOffice",
            Feed = FeedKind.ChannelManifest,
            ManifestFileName = "thixcontacts-update.json",
            WindowsExecutable = "ThixContacts.exe",
            WindowsUninstallKey = "ThixContacts",
            // ThixContactsSetup.exe (the program itself, the same install code as the other ThixOffice apps) --update installs or
            // updates without a window: a fresh install takes the default choices (Start menu, "Öffnen mit" for vCard files, no
            // desktop shortcut, no default program taken); a running ThixContacts ends (its contacts are in its store), it is not
            // started again (that would take "--restart").
            WindowsQuietInstallArguments = "--update",
            MacBundleName = "ThixContacts.app",
            MacBundleId = "info.schmoldt.thixcontacts",
            Screenshots =
            [
                new AppScreenshot("thixcontacts-main-light.png", "Alle Kontakte mit Suche und Visitenkarte"),
                new AppScreenshot("thixcontacts-dialog-edit-light.png", "Einen Kontakt bearbeiten"),
                new AppScreenshot("thixcontacts-dialog-merge-light.png", "Doppelte Kontakte zusammenführen"),
                new AppScreenshot("thixcontacts-dialog-import-mapping-light.png", "Import aus CSV mit Spaltenzuordnung"),
            ],
        },
        new ThixApp
        {
            Id = "thixdata",
            ShortName = "data",
            Name = "ThixData",
            Tagline = "Datenbanken mit Tabellen, Abfragen und Beziehungen",
            Description = "Datenbanken wie in Access: Tabellen im Datenblatt und in der Entwurfsansicht, Abfragen in Access-SQL mit " +
                          "Kreuztabellen und Parametern, Beziehungen mit referentieller Integrität, Import und Export als CSV. " +
                          "Access-Datenbanken (.accdb, .mdb) und SQLite-Dateien öffnet und speichert ThixData direkt – ohne Access.",
            Icon = "database",
            // ThixOffice publishes every app of the suite (ThixWrite, ThixCalc, ThixShow, ThixContacts, ThixMail, ThixData) into the same
            // rolling releases; the manifest and the package names tell them apart. ThixData has no cloud (yet).
            Repository = "Real-TTX/ThixOffice",
            Feed = FeedKind.ChannelManifest,
            ManifestFileName = "thixdata-update.json",
            WindowsExecutable = "ThixData.exe",
            WindowsUninstallKey = "ThixData",
            // ThixDataSetup.exe (the program itself, the same install code as the other ThixOffice apps) --update installs or updates
            // without a window: a fresh install takes the default choices (Start menu, "Öffnen mit" for .accdb, .mdb and SQLite files,
            // no desktop shortcut, no default program taken); a running ThixData keeps its unsaved changes as recovery files and ends,
            // it is not started again (that would take "--restart").
            WindowsQuietInstallArguments = "--update",
            MacBundleName = "ThixData.app",
            MacBundleId = "info.schmoldt.thixdata",
            Screenshots =
            [
                new AppScreenshot("thixdata-main-light.png", "Tabellen im Datenblatt, alle Objekte im Navigationsbereich"),
                new AppScreenshot("thixdata-main-design-light.png", "Die Entwurfsansicht mit den Feldeigenschaften"),
                new AppScreenshot("thixdata-main-relationships-light.png", "Beziehungen mit referentieller Integrität"),
                new AppScreenshot("thixdata-main-sql-light.png", "Abfragen in Access-SQL"),
            ],
        },
        new ThixApp
        {
            Id = "matdesk",
            ShortName = "desk",
            CloudApp = CloudApps.Desk,
            Features = [AppFeature.Cloud],
            Name = "MatDesk",
            Tagline = "Fernwartung: einen anderen PC sehen und steuern",
            Description = "Fernwartung wie TeamViewer, über deinen eigenen Server: den PC eines anderen mit seiner Desk-ID und seinem Kennwort " +
                          "sehen und steuern – mit Maus, Tastatur und Strg+Alt+Entf; wer unterstützt wird, muss jeden Zugriff am eigenen PC erlauben. " +
                          "Verbunden wird über einen MatDesk- oder MatGate-Server (die Desk-API), die Anmeldung läuft im Browser. Wartende PCs mit " +
                          "QuickDesk-Einladung stehen in einer Liste, oft gesteuerte Computer als Favoriten. Mit der MatCloud kennen alle Computer " +
                          "deines Kontos dieselben Server und Favoriten – Anmeldungen und Kennwörter bleiben auf jedem Gerät.",
            Icon = "monitor",
            Repository = "Real-TTX/MatDeskDesktop",
            Feed = FeedKind.ChannelManifest,
            ManifestFileName = "matdesk-update.json",
            WindowsExecutable = "MatDesk.exe",
            WindowsUninstallKey = "MatDesk",
            // MatDeskSetup.exe (the program itself) --update installs or updates without a window; a running MatDesk closes its
            // sessions and ends, the installed one starts in the tray.
            WindowsQuietInstallArguments = "--update",
            MacBundleName = "MatDesk.app",
            MacBundleId = "info.schmoldt.matdesk.desktop",
            Screenshots =
            [
                new AppScreenshot("main-start-light.png", "Anderen PC steuern: Server, Desk-ID, Favoriten und wartende Sitzungen"),
                new AppScreenshot("main-start-invite-light.png", "QuickDesk erstellen: Code und Links für Windows und macOS"),
                new AppScreenshot("session-waiting.png", "Warten auf die Bestätigung am anderen PC"),
                new AppScreenshot("session-picture.png", "Die Sitzung mit Statusleiste"),
                new AppScreenshot("main-settings-servers-light.png", "Die Server: MatGate oder MatDesk"),
            ],
        },
        new ThixApp
        {
            Id = "matdo",
            ShortName = "do",
            CloudApp = CloudApps.Do,
            Features = [AppFeature.Cloud],
            Name = "MatDo",
            Tagline = "Aufgaben, Projekte und Labels",
            Description = "MatDo für Windows und macOS: Aufgaben mit einer Schnelleingabe in einer Zeile – „Angebot schreiben übermorgen " +
                          "9:30 #Kunde @wichtig p1“ wird Datum, Uhrzeit, Projekt, Label und Priorität. Eingang, Heute, Demnächst, Projekte mit " +
                          "Abschnitten und Unteraufgaben, Wiederholungen, Fristen und Erinnerungen. Eine Liste liegt als lesbare Dateien im Ordner " +
                          "oder auf der NAS – mehrere Computer zugleich –, in der MatCloud auf allen Geräten (auch mit MatDo fürs iPhone) oder auf " +
                          "dem eigenen MatDo-Server, angemeldet im Browser.",
            Icon = "check-square",
            Repository = "Real-TTX/MatDoDesktop",
            Feed = FeedKind.ChannelManifest,
            ManifestFileName = "matdo-update.json",
            WindowsExecutable = "MatDo.exe",
            WindowsUninstallKey = "MatDo",
            // MatDoSetup.exe (the program itself) --update installs or updates without a window and starts MatDo in the tray.
            WindowsQuietInstallArguments = "--update",
            MacBundleName = "MatDo.app",
            MacBundleId = "info.schmoldt.matdo.desktop",
            Screenshots =
            [
                new AppScreenshot("main-today-light.png", "Heute: Überfälliges und die Aufgaben des Tages"),
                new AppScreenshot("main-quick-add-light.png", "Die Schnelleingabe erkennt Datum, Projekt, Label und Priorität"),
                new AppScreenshot("main-project-light.png", "Ein Projekt mit Abschnitten und Unteraufgaben"),
                new AppScreenshot("main-task-light.png", "Eine Aufgabe mit Wiederholung, Frist und Labels"),
                new AppScreenshot("main-library-matdo-light.png", "Eine Liste auf dem eigenen MatDo-Server"),
            ],
        },
        new ThixApp
        {
            Id = "matdrive",
            ShortName = "drive",
            CloudApp = CloudApps.Drive,
            Features = [AppFeature.Cloud],
            Name = "MatDrive",
            Tagline = "Deine Ablage als Ordner auf dem Computer",
            Description = "MatDrive für Windows und macOS: ein Ordner auf dem Computer, der immer gleich deiner Ablage in MatDrive ist – " +
                          "wie Dropbox. Änderungen kommen in Sekunden auf allen Computern an, in beide Richtungen, mit Konfliktkopien statt " +
                          "Datenverlust und dem Papierkorb für Gelöschtes. Unter Windows liegen Dateien bei Bedarf im Explorer und laden erst " +
                          "beim Öffnen, auf dem Mac im Finder. MatDrive startet mit der Anmeldung im Hintergrund und zeigt im Infobereich bzw. " +
                          "in der Menüleiste, ob alles aktuell ist. Verbindet sich mit der MatCloud oder dem eigenen MatDrive-Server, angemeldet " +
                          "im Browser.",
            Icon = "folder",
            Repository = "Real-TTX/MatDriveDesktop",
            Feed = FeedKind.ChannelManifest,
            ManifestFileName = "matdrive-update.json",
            WindowsExecutable = "MatDrive.exe",
            WindowsUninstallKey = "MatDrive",
            // MatDriveSetup.exe (the program itself) --update installs or updates without a window and starts MatDrive in the tray.
            WindowsQuietInstallArguments = "--update",
            MacBundleName = "MatDrive.app",
            MacBundleId = "info.schmoldt.matdrive.desktop",
            Screenshots =
            [
                new AppScreenshot("main-overview-light.png", "Übersicht: aktuell, Speicher und Ordner"),
                new AppScreenshot("main-activity-light.png", "Aktivität: was gerade kommt und geht"),
                new AppScreenshot("main-selection-light.png", "Auswahl: welche Ordner auf diesem Computer liegen"),
                new AppScreenshot("main-signin-light.png", "Anmelden im Browser – MatCloud oder eigener MatDrive"),
                new AppScreenshot("main-settings-light.png", "Einstellungen: Ordner, Bandbreite, Autostart"),
            ],
        },
        new ThixApp
        {
            Id = "thixdock",
            ShortName = "dock",
            CloudApp = CloudApps.Dock,
            Features = [AppFeature.Cloud],
            Name = "ThixDock",
            Tagline = "Docker für Windows und macOS",
            Description = "Container, Images, Volumes, Netzwerke und Compose-Stacks in einem Fenster – mit Logs, Statistik und Terminal " +
                          "für jeden Container. Die eigene Engine richtet ThixDock mit einem Klick ein (WSL unter Windows, Colima unter " +
                          "macOS), weitere Engines erreicht es über SSH, TCP oder TLS. Mit der MatCloud sind Verbindungen, Registries, " +
                          "Vorlagen und Stacks auf all deinen Computern gleich.",
            Icon = "box",
            Repository = "Real-TTX/ThixDock",
            Feed = FeedKind.ChannelManifest,
            ManifestFileName = "thixdock-update.json",
            WindowsExecutable = "ThixDock.exe",
            WindowsUninstallKey = "ThixDock",
            // ThixDockSetup.exe (the program itself) --update installs or updates without a window; a running ThixDock ends (its own
            // engine keeps running, the containers stay up), the installed one starts in the tray.
            WindowsQuietInstallArguments = "--update",
            MacBundleName = "ThixDock.app",
            MacBundleId = "info.schmoldt.thixdock",
            Screenshots =
            [
                new AppScreenshot("main-overview-light.png", "Die Engine auf einen Blick"),
                new AppScreenshot("main-containers-light.png", "Alle Container, nach Stacks gruppiert"),
                new AppScreenshot("main-logs-light.png", "Die Logs eines Containers"),
                new AppScreenshot("main-terminal-light.png", "Ein Terminal im Container"),
                new AppScreenshot("main-images-light.png", "Images ziehen, bauen und taggen"),
                new AppScreenshot("main-stacks-light.png", "Compose-Stacks starten und stoppen"),
            ],
        },
        new ThixApp
        {
            Id = "thixflash",
            ShortName = "flash",
            CloudApp = CloudApps.Flash,
            Features = [AppFeature.Cloud],
            Name = "ThixFlash",
            Tagline = "USB-Sticks und SD-Karten erstellen",
            Description = "So einfach wie Rufus: ein Image auf USB-Stick, SD-Karte oder externes Laufwerk – Windows- und Linux-Installer, Raspberry Pi OS " +
                          "mit Einrichtung (Benutzer, WLAN, SSH), jedes .img, auch gepackt. Images gleich in ThixFlash herunterladen – immer die neuesten " +
                          "Versionen mit Prüfsumme, auch ältere zur Wahl: Windows 11 von Microsoft, Windows Server und Windows 11 Enterprise als " +
                          "Testversion, Ubuntu, Debian, Fedora, Linux Mint, Kali, Arch und Tails, Proxmox, TrueNAS, Unraid, OPNsense und Home Assistant, " +
                          "Werkzeuge wie ShredOS zum sicheren Löschen, GParted, Clonezilla und Memtest86+, die Systeme für den Raspberry Pi. " +
                          "Windows-Sticks mit den Optionen von Rufus (ohne TPM-Prüfung, lokales Konto …) und Windows To Go, Unraid-Sticks wie mit Unraids " +
                          "USB Creator – Servername und feste IP-Adresse gleich mit –, eigene Dateien mit auf den Stick, Sticks sichern und " +
                          "wiederherstellen, prüfen und formatieren; mit der MatCloud sind die Profile auf allen Computern gleich.",
            Icon = "hard-drive",
            Repository = "Real-TTX/ThixFlash",
            Feed = FeedKind.ChannelManifest,
            ManifestFileName = "thixflash-update.json",
            WindowsExecutable = "ThixFlash.exe",
            WindowsUninstallKey = "ThixFlash",
            // ThixFlashSetup.exe --update installs or updates without a window and starts ThixFlash in the tray.
            WindowsQuietInstallArguments = "--update",
            MacBundleName = "ThixFlash.app",
            MacBundleId = "info.schmoldt.thixflash",
            Screenshots =
            [
                new AppScreenshot("main-write-windows-light.png", "Stick erstellen: Image, Laufwerk, Optionen"),
                new AppScreenshot("download-windows-light.png", "Images herunterladen: Windows, Linux, Server & NAS, Werkzeuge, Raspberry Pi"),
                new AppScreenshot("download-server-light.png", "Proxmox, TrueNAS, Unraid & Co. – die neuesten Versionen zur Wahl"),
                new AppScreenshot("main-write-unraid-light.png", "Unraid-Stick mit Servername und fester IP-Adresse"),
                new AppScreenshot("download-tools-light.png", "Werkzeuge: Festplatten sicher löschen, partitionieren, klonen, RAM prüfen"),
                new AppScreenshot("main-write-windows-options-light.png", "Windows-Optionen wie bei Rufus"),
                new AppScreenshot("main-write-pi-light.png", "Raspberry Pi einrichten: Benutzer, WLAN, SSH"),
                new AppScreenshot("main-profiles-light.png", "Profile für Sticks, die du immer wieder machst"),
                new AppScreenshot("main-backups-light.png", "Sticks und Karten sichern und wiederherstellen"),
            ],
        },
        new ThixApp
        {
            Id = "thixfred",
            ShortName = "fred",
            CloudApp = CloudApps.Fred,
            Features = [AppFeature.Cloud],
            Name = "ThixFred",
            Tagline = "Launcher für Programme und Befehle",
            Description = "Ein Tastenkürzel, ein Suchfeld: Programme starten und beenden, rechnen, Befehle im Terminal ausführen, im Web " +
                          "suchen – dazu Themes, Plugins mit eigenem Store und deine eigenen Skripte.",
            Icon = "rocket",
            Repository = "Real-TTX/ThixFred",
            Feed = FeedKind.ChannelManifest,
            ManifestFileName = "thixfred-update.json",
            WindowsExecutable = "ThixFred.exe",
            WindowsUninstallKey = "ThixFred",
            // ThixFredSetup.exe --update installs or updates without a window and starts ThixFred in the tray.
            WindowsQuietInstallArguments = "--update",
            MacBundleName = "ThixFred.app",
            MacBundleId = "info.schmoldt.thixfred",
            Screenshots =
            [
                new AppScreenshot("main-themes-light.png", "Themes für den Launcher"),
                new AppScreenshot("launcher-search-light.png", "Ein Suchfeld für Programme und Befehle"),
                new AppScreenshot("launcher-calc-light.png", "Rechnen direkt im Launcher"),
                new AppScreenshot("launcher-terminal-light.png", "Befehle im eingebauten Terminal"),
                new AppScreenshot("main-plugins-light.png", "Plugins und eigene Skripte"),
            ],
        },
        new ThixApp
        {
            Id = "matgate",
            ShortName = "gate",
            CloudApp = CloudApps.Gate,
            Features = [AppFeature.Cloud],
            Name = "MatGate",
            Tagline = "Remote-Verbindungen an einem Ort: Remote Desktop, VNC, SSH, Dateien und Datenbanken",
            Description = "Ordner, Verbindungen und gespeicherte Zugangsdaten in einer Bibliothek; jede Verbindung öffnet als Tab. " +
                          "Remote Desktop und VNC mit der Engine von MatGate – mit Zwischenablage in beide Richtungen, eigenen Ordnern als " +
                          "Laufwerk, mehreren Monitoren, Ton und Statusleiste. SSH im eigenen Terminal, Dateien über SFTP, FTP, SMB und " +
                          "WebDAV, Datenbanken (SQL Server, MySQL, PostgreSQL) und Websites. Mit der MatCloud sind Ordner, Verbindungen und " +
                          "Zugangsdaten auf all deinen Computern gleich (Passwörter nie); wer mag, verbindet sich über einen MatGate-Server.",
            Icon = "network",
            Repository = "Real-TTX/MatGateDesktop",
            Feed = FeedKind.ChannelManifest,
            ManifestFileName = "matgate-update.json",
            WindowsExecutable = "MatGate.exe",
            WindowsUninstallKey = "MatGate",
            // MatGateSetup.exe (the program itself) --update installs or updates without a window; a running MatGate closes its
            // sessions and ends, the installed one starts in the tray.
            WindowsQuietInstallArguments = "--update",
            MacBundleName = "MatGate.app",
            MacBundleId = "info.schmoldt.matgate.desktop",
            Screenshots =
            [
                new AppScreenshot("main-connections-light.png", "Alle Verbindungen mit Ordnern und Suche"),
                new AppScreenshot("session-status.png", "Remote Desktop im Tab mit Statusleiste"),
                new AppScreenshot("session-ssh.png", "SSH im eigenen Terminal"),
                new AppScreenshot("session-files.png", "Dateien über SFTP, FTP, SMB und WebDAV"),
                new AppScreenshot("session-database.png", "Datenbanken abfragen und bearbeiten"),
                new AppScreenshot("main-connection-form-general-light.png", "Eine Verbindung bearbeiten"),
                new AppScreenshot("main-matgate-connections-light.png", "Die Verbindungen aus MatGate"),
            ],
        },
        new ThixApp
        {
            Id = "thixgit",
            ShortName = "git",
            CloudApp = CloudApps.Git,
            Features = [AppFeature.Cloud],
            Name = "ThixGit",
            Tagline = "Git-Client im Stil von GitKraken",
            Description = "Git für Windows und macOS: GitKrakens farbiger Commit-Graph in der Übersicht von SourceTree. Das Repository wählst du " +
                          "oben im Titel, Branches, Remotes, Tags und Stashes stehen im Menü, Verlauf und Änderungen sind Tabs – Commits, " +
                          "Dateiverlauf, Blame und Pull Requests öffnen sich als weitere Tabs. Staging von Dateien, Hunks und einzelnen Zeilen, " +
                          "Diff nebeneinander, ein Konflikt-Editor, interaktives Rebase und Rückgängig für fast alles. Projektordner: ThixGit " +
                          "findet die Repositories in deinen Ordnern selbst und nimmt neue auf. Profile für deine Git-Identitäten, Konten bei " +
                          "GitHub, GitLab, Gitea und MatGit mit Pull Requests. Mit der MatCloud hat jeder deiner Computer dieselbe " +
                          "Repository-Liste, dieselben Projektordner, Profile und Konten – die Inhalte der Repositories und die Tokens bleiben auf dem Computer.",
            Icon = "git",
            Repository = "Real-TTX/ThixGit",
            Feed = FeedKind.ChannelManifest,
            ManifestFileName = "thixgit-update.json",
            WindowsExecutable = "ThixGit.exe",
            WindowsUninstallKey = "ThixGit",
            // ThixGitSetup.exe (the program itself) --update installs or updates without a window and starts ThixGit in the tray.
            WindowsQuietInstallArguments = "--update",
            MacBundleName = "ThixGit.app",
            MacBundleId = "info.schmoldt.thixgit",
            Screenshots =
            [
                new AppScreenshot("main-repository-light.png", "Commit-Graph mit dem gewählten Commit darunter"),
                new AppScreenshot("main-repository-changes-light.png", "Änderungen: Staging und Commit"),
                new AppScreenshot("main-repository-picker-light.png", "Die Repository-Auswahl im Titel"),
                new AppScreenshot("main-folders-light.png", "Projektordner: Repositories findet ThixGit selbst"),
                new AppScreenshot("diff-split-light.png", "Diff nebeneinander mit Zeilen-Staging"),
                new AppScreenshot("conflict-editor-light.png", "Konflikte lösen"),
                new AppScreenshot("interactive-rebase-light.png", "Interaktives Rebase"),
            ],
        },
        new ThixApp
        {
            Id = "thixglide",
            ShortName = "glide",
            CloudApp = CloudApps.Glide,
            Features = [AppFeature.Cloud],
            Name = "ThixGlide",
            Tagline = "Eine Maus und Tastatur für alle Computer",
            Description = "Der Desktop-PC mit Maus und Tastatur, daneben das Notebook: Zeiger über den Rand des Bildschirms bewegen und am " +
                          "Nachbarn weiterarbeiten – mit Tastatur, Mausrad und Zwischenablage, Windows und Mac gemischt (Strg und Cmd tauschbar). " +
                          "Die Computer stehen in einer Anordnung wie auf dem Tisch und koppeln sich einmal – per Anfrage mit Vergleichscode oder " +
                          "mit dem Kopplungscode; jede Verbindung ist Ende-zu-Ende verschlüsselt. Mit der MatCloud kennen alle Computer deines " +
                          "Kontos dieselbe Anordnung und dieselben Kopplungen – wer einmal erlaubt ist, wird nicht noch einmal gefragt.",
            Icon = "keyboard",
            Repository = "Real-TTX/ThixGlide",
            Feed = FeedKind.ChannelManifest,
            ManifestFileName = "thixglide-update.json",
            WindowsExecutable = "ThixGlide.exe",
            WindowsUninstallKey = "ThixGlide",
            // ThixGlideSetup.exe (the program itself) --update installs or updates without a window and starts ThixGlide in the tray.
            WindowsQuietInstallArguments = "--update",
            MacBundleName = "ThixGlide.app",
            MacBundleId = "info.schmoldt.thixglide",
            Screenshots =
            [
                new AppScreenshot("main-overview-light.png", "Die Anordnung: über den Rand zum Nachbarn"),
                new AppScreenshot("main-computers-dark.png", "Alle Computer mit Platz und Zustand"),
                new AppScreenshot("dialog-pair-waiting-light.png", "Einmal koppeln – mit Vergleichscode"),
                new AppScreenshot("dialog-code-dark.png", "Oder mit dem Kopplungscode"),
                new AppScreenshot("main-sharing-light.png", "Teilen: Anfragen, Ecken, Verzögerung, Port"),
            ],
        },
        new ThixApp
        {
            Id = "thixmail",
            ShortName = "mail",
            CloudApp = CloudApps.Mail,
            Features = [AppFeature.Cloud],
            Name = "ThixMail",
            Tagline = "E-Mail, Kalender und Personen in einem Fenster",
            Description = "Mailen wie in Outlook: Konten über IMAP und SMTP, offline lesen, schreiben und ordnen, Unterhaltungen, Suche und " +
                          "Einladungen zu Terminen. Mit der MatCloud kommen Kalender und Personen ins selbe Fenster; die Nachrichten bleiben " +
                          "auf dem Mailserver und deinem Computer. Gmail und Microsoft 365 brauchen vorerst ein App-Passwort.",
            Icon = "mail",
            // ThixOffice publishes every app of the suite (ThixWrite, ThixCalc, ThixShow, ThixContacts, ThixMail) into the same
            // rolling releases; the manifest and the package names tell them apart.
            Repository = "Real-TTX/ThixOffice",
            Feed = FeedKind.ChannelManifest,
            ManifestFileName = "thixmail-update.json",
            WindowsExecutable = "ThixMail.exe",
            WindowsUninstallKey = "ThixMail",
            // ThixMailSetup.exe (the program itself, the same install code as the other ThixOffice apps) --update installs or
            // updates without a window: a fresh install takes the default choices (Start menu, "Öffnen mit" for .eml files, no
            // desktop shortcut, no default program taken); a running ThixMail ends (its messages are in its store and on the mail
            // server), it is not started again (that would take "--restart").
            WindowsQuietInstallArguments = "--update",
            MacBundleName = "ThixMail.app",
            MacBundleId = "info.schmoldt.thixmail",
            Screenshots =
            [
                new AppScreenshot("thixmail-main-newsletter-light.png", "Posteingang mit Lesebereich"),
                new AppScreenshot("thixmail-compose-light.png", "Eine Nachricht verfassen"),
                new AppScreenshot("thixmail-main-calendar-light.png", "Der Kalender im selben Fenster"),
                new AppScreenshot("thixmail-main-invitation-light.png", "Einladungen zusagen oder absagen"),
            ],
        },
        new ThixApp
        {
            Id = "matnote",
            ShortName = "note",
            CloudApp = CloudApps.Note,
            Features = [AppFeature.Cloud],
            Name = "MatNote",
            Tagline = "Notizen als Dateien",
            Description = "MatNote für Windows und macOS: eine bewusst einfache Notiz-App – Markdown, Text und kennwortgeschützte Notizen als " +
                          "normale Dateien, mit Tabs wie in einem Editor. Bibliotheken auf diesem Computer, auf dem eigenen MatNote-Server oder " +
                          "in der MatCloud, mit Freigaben, Links zwischen Notizen und Platzhaltern. Bis 1.1 hieß sie ThixNote.",
            Icon = "file-text",
            Repository = "Real-TTX/MatNoteDesktop",
            Feed = FeedKind.ChannelManifest,
            ManifestFileName = "matnote-update.json",
            WindowsExecutable = "MatNote.exe",
            WindowsUninstallKey = "MatNote",
            // MatNoteSetup.exe --update installs or updates without a window; a running MatNote saves its notes and ends,
            // it is not started again (that would take "--restart").
            WindowsQuietInstallArguments = "--update",
            MacBundleName = "MatNote.app",
            MacBundleId = "info.schmoldt.matnote.desktop",
            Screenshots =
            [
                new AppScreenshot("main-notes-light.png", "Notizen als Dateien"),
                new AppScreenshot("main-preview-light.png", "Markdown mit Vorschau"),
                new AppScreenshot("main-compact-light.png", "Kompakt neben der Arbeit"),
                new AppScreenshot("main-settings-connections-light.png", "Bibliotheken auf dem Server oder in der MatCloud"),
            ],
        },
        new ThixApp
        {
            Id = "matpaper",
            ShortName = "paper",
            CloudApp = CloudApps.Paper,
            Features = [AppFeature.Cloud],
            Name = "MatPaper",
            Tagline = "Dokumente verwalten",
            Description = "MatPaper für Windows und macOS – die Dokumentenverwaltung ohne Datenbank, die nur ein Computer lesen kann: Die Dokumente liegen als " +
                          "Dateien in lesbaren Ordnern (Korrespondent/Jahr/Typ/Datum Titel), ihre Angaben stehen in .matpaper.json daneben. Die Bibliothek darf auf " +
                          "der NAS liegen – mehrere Computer sehen sie zugleich – oder auf dem MatPaper-Server. Eingang mit Texterkennung und Vorschlägen, Volltextsuche, " +
                          "Korrespondenten, Tags und Projekte; mit der MatCloud sind die Bibliotheken auf allen Computern gleich.",
            Icon = "file-text",
            Repository = "Real-TTX/MatPaperDesktop",
            Feed = FeedKind.ChannelManifest,
            ManifestFileName = "matpaper-update.json",
            WindowsExecutable = "MatPaper.exe",
            WindowsUninstallKey = "MatPaper",
            // MatPaperSetup.exe --update installs or updates without a window and starts MatPaper in the tray.
            WindowsQuietInstallArguments = "--update",
            MacBundleName = "MatPaper.app",
            MacBundleId = "info.schmoldt.matpaper.desktop",
            Screenshots =
            [
                new AppScreenshot("main-documents-light.png", "Alle Dokumente mit Korrespondenten, Tags und Beträgen"),
                new AppScreenshot("main-document-inbox-light.png", "Der Eingang: was der Text eines Scans sagt"),
                new AppScreenshot("main-documents-list-light.png", "Die Liste mit Volltextsuche und Filtern"),
                new AppScreenshot("main-library-connection-light.png", "Eine Bibliothek auf der NAS"),
            ],
        },
        new ThixApp
        {
            Id = "thixpdf",
            ShortName = "pdf",
            CloudApp = CloudApps.Pdf,
            Features = [AppFeature.Cloud],
            Name = "ThixPdf",
            Tagline = "PDFs ansehen, kommentieren, ausfüllen und unterschreiben",
            Description = "Alles für PDFs in einem Programm: lesen und durchsuchen, markieren und kommentieren, Formulare ausfüllen und " +
                          "selbst anlegen, von Hand oder digital mit Zertifikat unterschreiben, Seiten drehen, verschieben, zusammenführen " +
                          "und teilen, mit Kennwort schützen. Mit der MatCloud liegen deine PDFs in MatDrive, Unterschriften und Stempel " +
                          "sind auf all deinen Computern gleich.",
            Icon = "file-text",
            Repository = "Real-TTX/ThixPdf",
            Feed = FeedKind.ChannelManifest,
            ManifestFileName = "thixpdf-update.json",
            WindowsExecutable = "ThixPdf.exe",
            WindowsUninstallKey = "ThixPdf",
            // ThixPdfSetup.exe (the program itself, the install code of ThixOffice) --update installs or updates without a window: a
            // fresh install takes the default choices (Start menu, "Öffnen mit" for PDFs, no desktop shortcut, no default program
            // taken); a running ThixPdf keeps its unsaved changes as recovery files and ends, it is not started again (that would take
            // "--restart").
            WindowsQuietInstallArguments = "--update",
            MacBundleName = "ThixPdf.app",
            MacBundleId = "info.schmoldt.thixpdf",
            Screenshots =
            [
                new AppScreenshot("thixpdf-main-light.png", "PDFs lesen und durchsuchen"),
                new AppScreenshot("thixpdf-main-comment-light.png", "Markieren und kommentieren"),
                new AppScreenshot("thixpdf-main-form-light.png", "Formulare ausfüllen"),
                new AppScreenshot("thixpdf-main-sign-light.png", "Unterschreiben"),
                new AppScreenshot("thixpdf-main-pages-light.png", "Seiten ordnen"),
            ],
        },
        new ThixApp
        {
            Id = "matphoto",
            ShortName = "photo",
            CloudApp = CloudApps.Photo,
            Features = [AppFeature.Cloud],
            Name = "MatPhoto",
            Tagline = "Fotos verwalten und entwickeln",
            Description = "Eine Alternative zu Lightroom ohne Katalog, den nur ein Computer lesen kann: Die Fotos liegen in lesbaren Album-Ordnern, " +
                          "Sterne, Favoriten, Farben, Stichwörter und Entwicklungen stehen in XMP-Dateien daneben. Die Bibliothek darf auf der NAS liegen – " +
                          "mehrere Computer sehen sie zugleich – oder auf dem MatPhoto-Server. Entwickeln mit Histogramm und Vorgaben, RAW, Import von der Speicherkarte, " +
                          "Export; mit der MatCloud sind Bibliotheken und Vorgaben auf allen Computern gleich.",
            Icon = "image",
            Repository = "Real-TTX/MatPhotoDesktop",
            Feed = FeedKind.ChannelManifest,
            ManifestFileName = "matphoto-update.json",
            WindowsExecutable = "MatPhoto.exe",
            WindowsUninstallKey = "MatPhoto",
            // MatPhotoSetup.exe --update installs or updates without a window and starts MatPhoto in the tray.
            WindowsQuietInstallArguments = "--update",
            MacBundleName = "MatPhoto.app",
            MacBundleId = "info.schmoldt.matphoto.desktop",
            Screenshots =
            [
                new AppScreenshot("main-photos-light.png", "Alle Fotos mit Sternen, Favoriten und Farben"),
                new AppScreenshot("main-develop-light.png", "Entwickeln mit Histogramm und Vorgaben"),
                new AppScreenshot("main-albums-light.png", "Alben als lesbare Ordner"),
                new AppScreenshot("main-library-connection-light.png", "Eine Bibliothek auf der NAS"),
            ],
        },
        new ThixApp
        {
            Id = "thixrescue",
            ShortName = "rescue",
            Name = "ThixRescue",
            Tagline = "RAID-Finder und Datenrettung",
            Description = "Findet heraus, welche Platte zu welchem RAID gehört: aus den Metadaten von NAS und Controllern oder allein am Inhalt der " +
                          "Platten, auch wenn du sie nacheinander ansteckst. Veraltete und fehlende Platten siehst du am Verbund, Etiketten zum " +
                          "Aufkleben gibt es als PDF. Kranke Platten sicherst du als Image, die guten Bereiche zuerst. Verbünde (RAID 0 bis 60, " +
                          "LVM, Synology SHR, ZFS) öffnet ThixRescue auch mit fehlenden Platten und rettet die Dateien auf ein anderes Laufwerk. " +
                          "Es findet verlorene Partitionen und gelöschte Dateien, auch nach einer Formatierung, öffnet BitLocker und LUKS mit " +
                          "deinem Schlüssel und hängt ein gerettetes Laufwerk nur lesbar ein. Die Platten werden dabei nur gelesen; einzig eine " +
                          "gefundene Partition trägst du auf Wunsch wieder ein, mit Rückweg.",
            Icon = "layers",
            Repository = "Real-TTX/ThixRescue",
            Feed = FeedKind.ChannelManifest,
            ManifestFileName = "thixrescue-update.json",
            WindowsExecutable = "ThixRescue.exe",
            WindowsUninstallKey = "ThixRescue",
            // an image of a dying disk or a deep search takes hours: an update must not end it
            IsLeftAloneWhileRunning = true,
            // ThixRescueSetup.exe (the program itself) --update installs or updates without a window, without administrator rights:
            // ThixRescue asks for them only when it reads a disk. It has no cloud (yet).
            WindowsQuietInstallArguments = "--update",
            MacBundleName = "ThixRescue.app",
            MacBundleId = "info.schmoldt.thixrescue",
            Screenshots =
            [
                new AppScreenshot("main-arrays-light.png", "Welche Platte zu welchem Verbund gehört"),
                new AppScreenshot("main-disks-light.png", "Alle Platten mit Zustand, Anschluss und Verbund"),
                new AppScreenshot("main-images-light.png", "Eine kranke Platte als Image sichern, mit Karte der Sektoren"),
                new AppScreenshot("main-rescue-light.png", "Ordner ansehen und Dateien retten"),
                new AppScreenshot("main-rescue-deleted-light.png", "Gelöschte Dateien in einer verlorenen Partition"),
                new AppScreenshot("main-rescue-deep-light.png", "Die Tiefensuche nach einer Formatierung"),
                new AppScreenshot("main-array-build-light.png", "Der Aufbau eines Verbunds, auch ohne Metadaten"),
                new AppScreenshot("main-labels-light.png", "Etiketten für die Platten"),
            ],
        },
        new ThixApp
        {
            Id = "thixscribe",
            ShortName = "scribe",
            CloudApp = CloudApps.Scribe,
            Features = [AppFeature.Cloud],
            Name = "ThixScribe",
            Tagline = "Schreibprogramm für Romane und Geschichten",
            Description = "Das Manuskript in Kapiteln und Szenen mit Fokus- und Schreibmaschinenmodus, Figuren, Orte und Recherche, ein " +
                          "Zeitstrahl der Handlung und ein Denkbrett für Ideen. Dazu Stilanalyse mit Lesbarkeit, Schreibziele mit Statistik und " +
                          "der Export als Normseite, Word, PDF und E-Book. Mit der MatCloud ist jedes Buch auf all deinen Computern gleich.",
            Icon = "book",
            Repository = "Real-TTX/ThixScribe",
            Feed = FeedKind.ChannelManifest,
            ManifestFileName = "thixscribe-update.json",
            WindowsExecutable = "ThixScribe.exe",
            WindowsUninstallKey = "ThixScribe",
            // ThixScribeSetup.exe (the program itself) --update installs or updates without a window; a running ThixScribe saves the
            // open text and ends, the installed one starts in the tray.
            WindowsQuietInstallArguments = "--update",
            MacBundleName = "ThixScribe.app",
            MacBundleId = "info.schmoldt.thixscribe",
            Screenshots =
            [
                new AppScreenshot("main-manuscript-light.png", "Kapitel, Szenen und der Text"),
                new AppScreenshot("main-element-light.png", "Figuren, Orte und Recherche"),
                new AppScreenshot("main-timeline-light.png", "Der Zeitstrahl der Handlung"),
                new AppScreenshot("main-board-light.png", "Das Denkbrett"),
                new AppScreenshot("main-analysis-light.png", "Stilanalyse und Lesbarkeit"),
                new AppScreenshot("main-goals-light.png", "Schreibziele und Statistik"),
            ],
        },
        new ThixApp
        {
            Id = "thixsense",
            ShortName = "sense",
            CloudApp = CloudApps.Sense,
            Features = [AppFeature.Cloud],
            Name = "ThixSense",
            Tagline = "Hardware-Monitor für Windows und macOS",
            Description = "Alle Sensoren des Computers wie bei HWiNFO – Temperaturen, Takte, Auslastung, Leistung, Spannungen, Lüfter, Laufwerke, " +
                          "Netzwerk und Akku mit aktuellem Wert, Minimum, Maximum und Durchschnitt –, dazu eine Systemübersicht mit Prozessor, " +
                          "Grafik, Speicher, Mainboard und Laufwerken. Eine Kompaktansicht bleibt immer im Vordergrund, Werte erscheinen auf Wunsch " +
                          "im Infobereich bzw. in der Menüleiste. Protokolle als CSV mit Diagrammen und Statistik, Warnungen bei zu hohen Werten. " +
                          "Unter Windows liest ein optionaler Sensordienst auch CPU-Temperaturen, Spannungen und Lüfter. Mit der MatCloud sind " +
                          "Warnungen und Protokolle auf allen Computern gleich, und du siehst den Zustand all deiner Computer.",
            Icon = "activity",
            Repository = "Real-TTX/ThixSense",
            Feed = FeedKind.ChannelManifest,
            ManifestFileName = "thixsense-update.json",
            WindowsExecutable = "ThixSense.exe",
            WindowsUninstallKey = "ThixSense",
            // ThixSenseSetup.exe (the program itself) --update installs or updates without a window and starts ThixSense in the tray.
            WindowsQuietInstallArguments = "--update",
            MacBundleName = "ThixSense.app",
            MacBundleId = "info.schmoldt.thixsense",
            Screenshots =
            [
                new AppScreenshot("main-overview-light.png", "Alles auf einen Blick"),
                new AppScreenshot("main-sensors-light.png", "Jeder Sensor mit Minimum, Maximum und Durchschnitt"),
                new AppScreenshot("main-sensor-light.png", "Der Verlauf eines Sensors"),
                new AppScreenshot("main-log-light.png", "Protokolle mit Diagrammen"),
                new AppScreenshot("main-alerts-light.png", "Warnungen bei zu hohen Werten"),
                new AppScreenshot("main-system-light.png", "Die Systemübersicht"),
                new AppScreenshot("main-devices-light.png", "Alle Computer des Kontos"),
            ],
        },
        new ThixApp
        {
            Id = "thixshot",
            ShortName = "shot",
            Name = "ThixShot",
            Tagline = "Screenshots und Bildschirmvideos mit bearbeitbaren Zooms",
            Description = "Nimm den Bildschirm oder einen Ausschnitt auf. Screenshots kannst du mit Zeitverzögerung aufnehmen, " +
                          "zuschneiden und markieren. Im Videoeditor lassen sich Zooms nachträglich setzen, verschieben und anpassen. " +
                          "Die schwebende Aufnahmeleiste startet Screenshots und Videos direkt vom Desktop.",
            Icon = "monitor",
            Repository = "Real-TTX/ThixShot",
            Feed = FeedKind.ChannelManifest,
            ManifestFileName = "thixshot-update.json",
            WindowsExecutable = "ThixShot.exe",
            WindowsUninstallKey = "ThixShot",
            WindowsMsiUpgradeCode = new Guid("B75BDAC5-9408-45CC-B1BE-0AE9049DD8C0"),
            MacBundleName = "ThixShot.app",
            MacBundleId = "de.thixapps.thixshot",
            ScreenshotFolder = "docs",
            Screenshots =
            [
                new AppScreenshot("aufnahmestudio.png", "Screenshots und Bildschirmvideos im Aufnahmestudio"),
                new AppScreenshot("videoeditor.png", "Zooms auf der Zeitleiste des Videoeditors bearbeiten"),
                new AppScreenshot("bereitschaft.png", "Die Aufnahmeleiste am Bildschirmrand"),
            ],
        },
        new ThixApp
        {
            Id = "thixshow",
            ShortName = "show",
            CloudApp = CloudApps.Show,
            Features = [AppFeature.Cloud],
            Name = "ThixShow",
            Tagline = "Präsentationen mit Folien, Designs und Bildschirmpräsentation",
            Description = "Präsentieren wie in PowerPoint: Folien mit Layouts und Designs, Formen, Bilder und Diagramme, " +
                          "Übergänge und Animationen, Bildschirmpräsentation mit Referentenansicht, Drucken und Export als PDF. " +
                          "PowerPoint-Präsentationen (.pptx, .pptm) öffnet und speichert ThixShow direkt, mit der MatCloud auch in MatDrive.",
            Icon = "tv",
            // ThixOffice publishes every app of the suite (ThixWrite, ThixCalc, ThixShow, ThixContacts, ThixMail) into the same rolling releases; the
            // manifest and the package names tell them apart.
            Repository = "Real-TTX/ThixOffice",
            Feed = FeedKind.ChannelManifest,
            ManifestFileName = "thixshow-update.json",
            WindowsExecutable = "ThixShow.exe",
            WindowsUninstallKey = "ThixShow",
            // ThixShowSetup.exe (the program itself, the same install code as ThixWrite and ThixCalc) --update installs or updates
            // without a window: a fresh install takes the default choices (Start menu, "Öffnen mit" for its document types, no
            // desktop shortcut, no default program taken); a running ThixShow keeps its unsaved changes as recovery files and ends,
            // it is not started again (that would take "--restart").
            WindowsQuietInstallArguments = "--update",
            MacBundleName = "ThixShow.app",
            MacBundleId = "info.schmoldt.thixshow",
            Screenshots =
            [
                new AppScreenshot("thixshow-main-light.png", "Folien gestalten"),
                new AppScreenshot("thixshow-main-design-light.png", "Designs für die ganze Präsentation"),
                new AppScreenshot("thixshow-main-animations-light.png", "Animationen und Übergänge"),
                new AppScreenshot("thixshow-main-sorter-light.png", "Alle Folien im Überblick"),
            ],
        },
        new ThixApp
        {
            Id = "thixshred",
            ShortName = "shred",
            CloudApp = CloudApps.Shred,
            Features = [AppFeature.Cloud],
            Name = "ThixShred",
            Tagline = "Festplatten sicher löschen",
            Description = "Löscht Festplatten und SSDs so, dass niemand mehr an die Daten kommt, viele gleichzeitig: 40 Platten und mehr, mit " +
                          "Warteschlange, Tempo, Restzeit und Temperatur für jede. Verfahren nach NIST 800-88, DoD, BSI VSITR, HMG IS5, " +
                          "Schneier und Gutmann; NVMe-SSDs löschen sich unter Windows 11 selbst. Danach prüft ThixShred das Ergebnis und " +
                          "stellt für jede Platte ein Löschzertifikat als PDF aus, mit Kunde, Barcode, Unterschriftenfeld, Verlauf und " +
                          "SMART-Werten. Den Zustand aller angeschlossenen Platten siehst du auch, ohne sie zu löschen. Platten, die das " +
                          "laufende System braucht, löscht es nie. Mit MatCloud liegen die Zertifikate auch in deiner Ablage.",
            Icon = "hard-drive",
            Repository = "Real-TTX/ThixShred",
            Feed = FeedKind.ChannelManifest,
            ManifestFileName = "thixshred-update.json",
            WindowsExecutable = "ThixShred.exe",
            WindowsUninstallKey = "ThixShred",
            // forty disks take a day and longer: an update must not end them
            IsLeftAloneWhileRunning = true,
            // ThixShredSetup.exe (the program itself) --update installs or updates without a window, without administrator rights:
            // ThixShred asks for them only when it erases a disk.
            WindowsQuietInstallArguments = "--update",
            MacBundleName = "ThixShred.app",
            MacBundleId = "info.schmoldt.thixshred",
            Screenshots =
            [
                new AppScreenshot("main-queue-light.png", "Viele Platten zugleich, jede mit Tempo und Restzeit"),
                new AppScreenshot("main-disks-light.png", "Alle Platten mit Zustand, Temperatur und Schutz"),
                new AppScreenshot("main-plan-light.png", "Verfahren, Prüfung und Kunde wählen, dann bestätigen"),
                new AppScreenshot("main-queue-list-light.png", "Die Warteschlange als Liste, mit Verlauf"),
                new AppScreenshot("main-disk-light.png", "Alle SMART-Werte einer Platte"),
                new AppScreenshot("main-log-light.png", "Für jede Platte ein Löschzertifikat"),
                new AppScreenshot("certificate-light.png", "Das Zertifikat: Datenträger, Verfahren, Prüfung, Unterschrift"),
            ],
        },
        new ThixApp
        {
            Id = "thixspace",
            ShortName = "space",
            CloudApp = CloudApps.Space,
            Features = [AppFeature.Cloud],
            Name = "ThixSpace",
            Tagline = "Speicheranalyse mit interaktiver Karte",
            Description = "ThixSpace analysiert Laufwerke und SMB-Freigaben und zeigt auf einer interaktiven Karte, was wie viel Platz belegt. " +
                          "Dateien und Ordner öffnest oder löschst du direkt dort, und jede neue Analyse zeigt, was seit der letzten gewachsen " +
                          "oder geschrumpft ist. Mit der MatCloud sind Quellen und Analysen auf all deinen Computern gleich.",
            Icon = "hard-drive",
            Repository = "Real-TTX/ThixSpace",
            Feed = FeedKind.ChannelManifest,
            ManifestFileName = "thixspace-update.json",
            WindowsExecutable = "ThixSpace.exe",
            WindowsUninstallKey = "ThixSpace",
            // ThixSpaceSetup.exe --update installs or updates without a window and starts ThixSpace in the tray.
            WindowsQuietInstallArguments = "--update",
            MacBundleName = "ThixSpace.app",
            MacBundleId = "info.schmoldt.thixspace",
            Screenshots =
            [
                new AppScreenshot("main-map-light.png", "Die Speicherkarte"),
                new AppScreenshot("main-sources-light.png", "Quellen"),
                new AppScreenshot("main-analyses-light.png", "Analysen und Veränderungen"),
            ],
        },
        new ThixApp
        {
            Id = "thixsync",
            ShortName = "sync",
            CloudApp = CloudApps.Sync,
            Features = [AppFeature.Cloud],
            Name = "ThixSync",
            Tagline = "Synchronisation und Backup für alle Speicher",
            Description = "ThixSync gleicht Ordner zwischen Computer, USB-Laufwerk, NAS, Server und Cloud ab – bidirektional, als Spiegel oder als " +
                          "Backup mit Versionen. Konflikte erkennt es, Änderungen zeigt es vorher, und viele kleine Dateien kopiert es parallel. " +
                          "SMB, SFTP, FTP, WebDAV, S3, Google Drive, OneDrive, Dropbox und mehr; mit der MatCloud sind Aufträge auf allen Computern gleich.",
            Icon = "refresh",
            Repository = "Real-TTX/ThixSync",
            Feed = FeedKind.ChannelManifest,
            ManifestFileName = "thixsync-update.json",
            WindowsExecutable = "ThixSync.exe",
            WindowsUninstallKey = "ThixSync",
            // ThixSyncSetup.exe --update installs or updates without a window and starts ThixSync in the tray.
            WindowsQuietInstallArguments = "--update",
            MacBundleName = "ThixSync.app",
            MacBundleId = "info.schmoldt.thixsync",
            Screenshots =
            [
                new AppScreenshot("main-jobs-light.png", "Synchronisationen"),
                new AppScreenshot("main-activity-light.png", "Aktivität mit Geschwindigkeit"),
                new AppScreenshot("main-connections-light.png", "Geräte und Cloud-Speicher"),
            ],
        },
        new ThixApp
        {
            Id = "tapsale",
            ShortName = "tapsale",
            CloudApp = CloudApps.TapSale,
            Features = [AppFeature.Cloud],
            Name = "TapSale",
            Tagline = "Die Kasse für Vereine und Veranstaltungen",
            Description = "Produkte antippen, kassieren, Rückgeld sehen: die Kasse für Sommerfest, Vereinsheim und Basar, für Finger und Tastatur und " +
                          "im Vollbild für eine feste Theke. Bezahlen mit Ziffernblock, Scheinen und „Passend“, Pfand und Pfandrückgabe, Belege auf jedem " +
                          "Drucker (auch auf einem Bondrucker), Barcode-Scanner, Steuersätze je Produkt, Schichten mit gezähltem Geld und " +
                          "Differenz. Verkaufslisten mit Kategorien, Farben, Symbolen und Bildern, Verkäufe mit Storno und " +
                          "CSV-Export, die Auswertung nach Produkt, Tag, Person, Steuersatz und Schicht. Ein Verkauf liegt immer zuerst auf dem Computer, auch " +
                          "ohne Internet. Ganz ohne Konto auf diesem Computer, oder in MatCloud bzw. auf einem eigenen TapSale-Server auf allen " +
                          "Geräten und mit anderen geteilt, als Verkäufer oder Verwalter. " +
                          "Wer in Deutschland seine Einnahmen für die Steuer aufzeichnen muss, darf Barverkäufe nur mit einer Kasse erfassen, die eine " +
                          "zertifizierte technische Sicherheitseinrichtung (TSE) hat (§ 146a AO). TapSale hat selbst keine; eine Verkaufsliste in MatCloud oder " +
                          "auf einem Server lässt sich mit der Cloud-TSE von fiskaly verbinden, bisher nur mit Testgeräten. Bis sich das ändert, darf TapSale " +
                          "für solche Einnahmen nicht benutzt werden. Andere Länder haben eigene Regeln.",
            Icon = "calculator",
            Repository = "Real-TTX/TapSaleDesktop",
            Feed = FeedKind.ChannelManifest,
            ManifestFileName = "tapsale-update.json",
            WindowsExecutable = "TapSale.exe",
            WindowsUninstallKey = "TapSale",
            // TapSaleSetup.exe (the program itself) --update installs or updates without a window and starts TapSale in the tray.
            WindowsQuietInstallArguments = "--update",
            MacBundleName = "TapSale.app",
            MacBundleId = "info.schmoldt.tapsale.desktop",
            Screenshots =
            [
                new AppScreenshot("till-order-light.png", "Die Kasse: Produkte antippen, rechts die Bestellung"),
                new AppScreenshot("till-payment-light.png", "Bezahlen mit Ziffernblock, Scheinen und Rückgeld"),
                new AppScreenshot("till-fullscreen-light.png", "Vollbild für eine feste Theke"),
                new AppScreenshot("till-shift-close-light.png", "Schicht schließen: Soll, gezähltes Geld und Differenz"),
                new AppScreenshot("report-light.png", "Auswertung nach Produkt, Tag, Person und Schicht"),
                new AppScreenshot("list-receipt-light.png", "Der Beleg einer Verkaufsliste mit eigenem Kopf und Fuß"),
                new AppScreenshot("till-receipt-light.png", "Nach dem Verkauf: der Beleg, hier mit einer Test-TSE"),
                new AppScreenshot("list-products-light.png", "Produkte einer Verkaufsliste, sortiert durch Ziehen"),
                new AppScreenshot("list-share-light.png", "Teilen mit Verkäufern und Verwaltern"),
                new AppScreenshot("settings-connections-light.png", "Dieser Computer, MatCloud und Server zugleich"),
            ],
        },
        new ThixApp
        {
            Id = "thixtunnel",
            ShortName = "tunnel",
            Name = "ThixTunnel",
            Tagline = "SSH-Tunnel",
            Description = "SSH-Profile, mehrere Hops und lokale Portweiterleitungen: ThixTunnel baut Tunnel mit dem OpenSSH des Systems " +
                          "auf (ssh -J … -L …), verbindet auf Wunsch automatisch und nach Abbrüchen erneut – im Infobereich bzw. in der Menüleiste.",
            Icon = "route",
            Repository = "Real-TTX/ThixTunnel",
            Feed = FeedKind.ChannelManifest,
            ManifestFileName = "thixtunnel-update.json",
            WindowsExecutable = "ThixTunnel.exe",
            WindowsUninstallKey = "ThixTunnel",
            // ThixTunnelSetup.exe --update installs or updates without a window; a running ThixTunnel remembers its active
            // tunnels and ends, the installed one starts in the tray and connects them again.
            WindowsQuietInstallArguments = "--update",
            MacBundleName = "ThixTunnel.app",
            MacBundleId = "info.schmoldt.thixtunnel",
            Screenshots =
            [
                new AppScreenshot("main-connections-light.png", "Verbindungen mit einem Klick"),
                new AppScreenshot("main-profiles-light.png", "Server als Profile"),
                new AppScreenshot("main-routes-light.png", "Weiterleitungen je Profil"),
                new AppScreenshot("main-profile-edit-light.png", "Ein Profil bearbeiten"),
            ],
        },
        new ThixApp
        {
            Id = "thixwrite",
            ShortName = "write",
            CloudApp = CloudApps.Write,
            Features = [AppFeature.Cloud],
            Name = "ThixWrite",
            Tagline = "Textverarbeitung für Dokumente, Briefe und Berichte",
            Description = "Schreiben wie in Word: Menüband, Seiten wie auf Papier, Formatvorlagen, Aufzählungen, Suchen und Ersetzen und " +
                          "Export als PDF. Word-Dokumente (.docx) öffnet und speichert ThixWrite direkt – was es noch nicht anzeigt, " +
                          "bleibt beim Speichern erhalten.",
            Icon = "file-text",
            // ThixOffice publishes every app of the suite (ThixWrite, ThixCalc, ThixShow, ThixContacts, ThixMail) into the same rolling releases;
            // the manifest and the package names tell them apart.
            Repository = "Real-TTX/ThixOffice",
            Feed = FeedKind.ChannelManifest,
            ManifestFileName = "thixwrite-update.json",
            WindowsExecutable = "ThixWrite.exe",
            WindowsUninstallKey = "ThixWrite",
            // ThixWriteSetup.exe (the program itself) --update installs or updates without a window: a fresh install takes the
            // default choices (Start menu, "Öffnen mit" for its document types, no desktop shortcut, no default program taken);
            // a running ThixWrite keeps its unsaved changes as recovery files and ends, it is not started again (that would
            // take "--restart").
            WindowsQuietInstallArguments = "--update",
            MacBundleName = "ThixWrite.app",
            MacBundleId = "info.schmoldt.thixwrite",
            Screenshots =
            [
                new AppScreenshot("thixwrite-main-light.png", "Texte schreiben wie in Word"),
                new AppScreenshot("thixwrite-main-table-light.png", "Tabellen im Dokument"),
                new AppScreenshot("thixwrite-main-comments-light.png", "Kommentare und Überarbeitung"),
                new AppScreenshot("thixwrite-main-spelling-light.png", "Rechtschreibprüfung"),
                new AppScreenshot("thixwrite-backstage-print-light.png", "Drucken und als PDF exportieren"),
            ],
        },
    ];

    /// <summary>The app with this id, or null.</summary>
    public static ThixApp? Find(string appId) =>
        Apps.FirstOrDefault(app => string.Equals(app.Id, appId, StringComparison.OrdinalIgnoreCase));
}
