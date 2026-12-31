# CLAUDE.md

Guidance for working in this repository. Keep it in sync with the code: update it whenever architecture, interfaces or conventions change.

## What MatLauncher is

The launcher of the Thix apps for **Windows, macOS and Linux** (`docs/LINUX.md`; the shared parts for all apps are in `tools/linux` and copied from there; desktop app, tray / menu bar): it installs the apps with one
click, keeps them up to date, starts them and removes them. **The apps are data, not code: `docs/catalog.json` is their one source**
(`docs/CATALOG.md`: the fields, how to add one). The launcher reads it live from the main branch (`LiveCatalog`) and carries a copy
(embedded, `AppCatalog.Bundled`); the website (MatCMS plugin `thix-store`) reads the same address. **A new app, another text, another order of the
store: edit the file, put the logo into `src/MatLauncher/Assets/apps/<id>.png`, run `node tools/catalog.mjs`, push to main – no release of the launcher, no
second commit on dev, no code, no test and no text here that names the app.** Every app has a `shortName` ("clip": thixapps.de/apps/clip), a `category`, a
`relevance` (top | normal | special: the special ones stand last everywhere), `keywords` for the search, its `accent`, the day it was `added`. Its `Features`
(`AppFeature`: Cloud, MCP – words in `AppFeatures`) are chips; Cloud goes with `cloudApp` (an id the launcher's copy of the contract does not know yet: the app
installs and signs in by itself, `CloudService.HandOffAsync`). **No app is updated while it is open** (its setup would end it; docs/MANAGED-APPS.md): open = it has a window (`AppActivity.InUse`). One that only waits
in the tray (`InTray`) is updated at once and started there again; after an update every app is as it was before (`AppService.StartAsBefore`: closed, in the tray, with its
window), so its setup runs with `--quiet`, which starts nothing. The catalog's `trayArgument` (default `--tray`) starts it hidden, `worksInTray` (ThixFlash) makes it wait in
the tray too. The automatic update and "Alle aktualisieren" put an open app aside until it
is closed (`AppService.UpdateWhenClosed`, looked at every 30 seconds by `AppCoordinator`), "Aktualisieren" asks (`AppOpenDialog`: Nach dem Schließen
aktualisieren / Beenden und aktualisieren / Abbrechen); an app with jobs of hours (`leaveAloneWhileRunning`: ThixRescue, ThixShred) is never ended
from here. **An app the launcher installed does not update itself**: `ManagedApps` keeps a file per installed app in
%LOCALAPPDATA%\Thix\MatLauncher\managed (macOS ~/Library/Application Support/Thix/MatLauncher/managed) naming the installed launcher; the app's
updater (MatDesktop `MatLauncherLink`) stands down while it is there and opens its page here with `--show-app <id>`. An app leaves the store with
`"retired": true`, never by deleting its entry. ThixWrite, ThixCalc, ThixShow, ThixContacts, ThixMail and ThixData come from ThixOffice, one repository with
shared rolling releases. KommasKorrektus is offered only to the accounts it is granted to (rule of the store on thixapps.de). The apps come
straight from their GitHub releases (public, no token), every package is checked by **SHA-256** before it runs. The launcher has no token: an app's repository must be public and have a release in `release-channel` before its entry goes to main, else the store shows an app that does not install.
With **MatCloud** (`../MatCloud`, the cloud of the Thix apps) the launcher signs in once and
hands its sign-in to every app it installs (`CloudService`, contract `POST /api/v1/devices/handoff` + `CloudHandoff`); the cloud never holds up
an installation. For managed MatTalk, `--connect-app mattalk` requests a new handoff with explicit account approval (docs/MANAGED-APPS.md).
Signed in, it also shows the **personal apps** the store on thixapps.de (MatCMS plugin `thix-store`) grants to that
account – only in the launcher, never on the website (`CatalogService`, `StoreApi`, `ReleaseSignature`; the binding interfaces of
MatCloud, store and launcher: **docs/PERSONAL-APPS.md**). The store also rules the **built-in** apps (§12 there): per app who sees it
(Öffentlich | Alle Angemeldeten | Nur freigegeben | Ausgeblendet), grants per account and the systems it is offered on – the launcher asks
`GET /thix-store/api/v1/public` without sign-in (no ticket) and reads `hidden` of the account's catalog signed in; a hidden app is not
offered, an installed one stays (`CatalogService.IsHidden`, `public-rules.json`). UI in **German and English** (MatDesign docs/LANGUAGES.md): the system decides, the setting Sprache/Language (Einstellungen › Allgemein) overrides it at the next start; code, comments and identifiers English. The sister projects are the reference: ThixClip
(`../ThixClip`, structure, setup, update) and MatDesign (`../MatDesign`, MatDesktop and the rules DESK, TRAY, SETUP).

Stack: **.NET 10**, C#, **Avalonia 11.3** with **MatDesktop 0.6.8** (copied from MatDesign). No database: the state of the
apps is read from the system and GitHub; settings are `settings.json`.

## Build / run / test

- `dotnet build MatLauncher.slnx` – expected: 0 warnings, 0 errors.
- `dotnet test tests/MatLauncher.Tests` – versions, the platforms' text rules, the feeds, install / update / remove / start
  against **GitHub in memory** (`SampleGitHub`), **a computer in memory** (`SampleAppSystem`), **MatCloud in memory** (`SampleCloud`:
  sign-in, hand-over, unreachable, removed device, the store ticket) and **the store of thixapps.de in memory** (`SampleStore`: issuers,
  catalog, releases signed with its release key, the downloads; `PersonalAppsTests`, `PersonalCatalogValidationTests`,
  `ReleaseSignatureTests`), settings and policies,
  the self update, and the **UI rendered headless** (`UiTests`; `MATLAUNCHER_SCREENSHOTS=<folder>` keeps the pictures; the
  pictures are one test per theme – `Pictures_of_every_window(theme)`, `Snapshot.Render(folder, onlyTheme)` – because CI stops a single
  test after 4 minutes and the macOS runner draws slowly; a step of the snapshot that never ends fails after 60 s with its line).
  Tests never touch the network, the real apps, registry values, the Keychain, the real hand-over folder, a browser or LaunchAgents (`TestData`,
  `Ui.OpenExternalForTests`; `TestData` trusts `SampleStore.ReleaseKeys` through `ReleaseSignature.KeysForTests`) – also not between and
  after tests: `TestRun` (module initializer) points every seam at a run folder, a computer in memory and no network, and `TestData.Dispose`
  goes back there, never to "null = the real computer" (`TestIsolationTests`; a test that wants the real thing returns with `TestRun.Isolate()`).
  `MATLAUNCHER_LIVE_FEEDS=1` enables `LiveFeedTests` (reads the real feeds of every app, downloads no package; every picture of
  the catalog must be in its repository, every commit feed readable). `gh workflow run desktop.yml --ref <branch> -f verify_linux=true`
  installs and removes every app of the store with its published Linux package on four runners of GitHub (`LinuxStoreTests`, about 3 GB).
  `gh workflow run verify-updates.yml -f apps='[{"repo":"ThixClip"}]'` lets apps of build 1 replace themselves with the published version on Linux.
  `gh workflow run verify-desktops.yml` starts the published apps on a real GNOME and KDE Plasma (`tools/desktops`): second start, tray icon, pictures; with `-f distributions=…` on other distributions, with `-f users=true` for two people on one computer,
  with `-f keyring=true` for the closed keyring of a computer that signed in without a password (after every change of how `LinuxApp.cs` keeps secrets).
- Run: `dotnet run --project src/MatLauncher` (with `MATLAUNCHER_DATA_DIR=<folder>` an instance of its own). A development
  run works on the real computer: Installieren really installs the app. `MATLAUNCHER_STORE_URL=https://localhost:<port>` points the
  personal apps at a local MatCMS (only a loopback address over https is taken – the real MatCloud ticket goes there, so never plain
  http; the default is https://thixapps.de).
- **Snapshots:** `dotnet run --project src/MatLauncher -- --snapshot docs/images` draws every window headless from sample
  data (ThixClip 0.1.9 installed with 0.1.12 waiting and a favourite – in the title bar –, ThixFred 0.1.1 installed, MatNote 1.1.1 offered, pinned clock 20.12.2026 14:32, version 1.0.0,
  ANNA-PC) in light and dark (`--theme light|dark` one of them – two processes draw both at the same time –, `--only store` only the store while working on it): `setup-*`, `main-{apps,apps-hover,list,list-hover,apps-small,apps-small-hover,store,store-sections,store-search,store-search-none,installing,store-tiles,store-category,updating,detail,detail-changes,detail-related,settings,settings-cloud-code,settings-cloud,store-personal,detail-personal-revoked,about,folded}` (`apps-hover`: the pointer on ThixClip's picture – the play mark in its middle, Info and its filled star beside the badge – with ThixFred chosen – Info and its empty star –, the headless `MouseMove`; `list-hover`: the same in the list, the pointer on ThixClip's logo; `apps-small`: the library as small tiles with ten more apps installed for the picture – ThixClip's update dot and favourite star –, `apps-small-hover` the pointer on ThixFred's logo, then the sample is reset; `store` the start page, `store-sections` further down, `store-search` a search with its best hit, `store-category`: the pointer on ThixFred's cover – installed: the play mark – with ThixBar chosen – its link chip, Info and its round install button; the cloud tab against `SampleCloud`; `installing` and `store-tiles`: MatNote's download held at 42 % – `SampleGitHub.HoldDownloads`, a fixed bar instead of a moving one –, in the store's big one and on its tile, MatPaper beside it chosen with its link chip, Info and its install button; `updating`: the library while ThixClip's update downloads, called off again), `dialog-install-options` (MatNote's), `dialog-uninstall`, `dialog-update-before-start` (ThixClip's), `dialog-app-open` (ThixClip open, "Aktualisieren"), `toast`,
  `store-personal` and `detail-personal-revoked`: against `SampleStore`, ThixLab granted and big in the store, ThixBeta installed and taken away; `installing` and `store-tiles`: MatNote's download held at 42 % – `SampleGitHub.HoldDownloads`, a fixed bar instead of a moving one –, in the store's big one and on its tile, MatPaper beside it chosen with its link chip, Info and its install button; `updating`: the library while ThixClip's update downloads, called off again), `dialog-install-options` (MatNote's), `dialog-uninstall`, `dialog-update-before-start` (ThixClip's), `toast`,
  `tray-icon-{windows,macos}[-updates]`. The pictures of the store are the real screenshots of the apps when their
  repositories lie next to this one (`../ThixClip/docs/images` …), else plain sample pictures. A new window or page: add it to
  `Snapshot.cs` and look at the pictures.
- The Windows publish (win-x64) is a **trimmed** single file (`TrimMode=partial`, about 33 MB). No `dynamic`, no built-in
  COM (`Platform/Windows/ShellLink` uses `[GeneratedComInterface]`). `MatLauncher.exe --self-test <report>` checks the
  published program (JSON, installer.json and the install options, feeds, download + SHA-256, install/start/remove in memory, the sign-in at MatCloud and the hand-over with the
  token under DPAPI, the store's catalog, release and cache JSON, the release signature (ECDSA), a ticket of MatCloud and a personal app
  installed and removed in memory, COM, every window, a hang report whose dump another MatLauncher process writes); CI runs it.
- `scripts/package-macos.sh` builds `MatLauncher.app` (Info.plist, icns, ad-hoc signature), the update zip and the dmg.
- `scripts/package-linux.sh` builds `MatLauncher-linux-x64.tar.gz` with its `install.sh` (docs/LINUX.md), `scripts/smoke-linux.sh` installs and starts it on an empty
  desktop. Both, `LinuxApp.cs` and `scripts/ci-retry.sh` (time limits and second attempts for the CI) are the shared parts of `tools/linux`: change them there, then `node tools/linux/copy.mjs . ../ThixClip …` renews the copies.
- **Release signature of the personal apps:** `node tools/release-signing.js new` makes the key pair (the PEM for the GitHub secret
  `THIX_RELEASE_SIGNING_KEY` of the private repositories, the C# line for `ReleaseSignature.Keys`; nothing is written), `sign --app …
  --channel … --version … --platform … --file … --sha256 …` signs a release (the CI of the private repositories takes a copy).
  `ReleaseSignature.Keys` holds the owner's key `T24IS5yx…` (2 December 2026); the launcher installs a personal app only when one of its
  keys signed it. The private key is never in this repository. `ReleaseSignatureTests` hold a fixed vector of the script and check
  every compiled-in key (its id is its thumbprint, x and y 32 bytes each).
- Icons: `cd tools && npm install && node render-icons.js` renders `branding/*.svg` (Playwright's headless shell) into
  `branding/png` and `src/MatLauncher/Assets`.
- **MatCloud contract** (`src/MatLauncher.Core/MatCloud/`: routes, DTOs, `MatCloudClient`, `CloudHandoff`, `Store/` – contract 1.44.0) is a COPY from MatCloud
  (`src/MatCloud.Contract`): never edit it here. Copy it again with `node ../MatCloud/tools/contract-copy.js src/MatLauncher.Core`;
  `UiTests.The_copy_of_the_MatCloud_contract_is_unchanged` holds the files to `matcloud.version`.
- **MatDesktop** (`src/MatLauncher/MatDesktop/`) is a COPY from MatDesign (branch `dev`,
  `src/MatDesktop`): never edit it here. Change it in MatDesign and copy again with
  `node tools/matdesktop-copy.js <path>/MatLauncher/src/MatLauncher`; `UiTests.The_copy_of_MatDesktop_is_unchanged`
  holds the files to `matdesktop.version`. An icon the sprite lacks is added to MatDesign first.
- **Texts: German and English.** Every text a person reads is a pair, German first: `T("Installieren", "Install")` / `F("{0} Apps installiert", "{0} apps installed", n)` in `src/MatLauncher` (global static using of `MatDesktop.MatLanguage`), the same in `src/MatLauncher.Core` (`CoreLanguage`), `{mat:T Einstellungen, Settings}` in AXAML. `App.ApplyLanguage` (in `App.Initialize`, from `AppSettings.Language`; `App.LanguageForTests` first) sets the cultures of the process; `Program.Main` starts with `MatRestart.WaitForPrevious`; the row `MatLanguageRow` in Einstellungen › Allgemein saves the choice and offers "Jetzt neu starten". Data stays as it is: the apps of `docs/catalog.json` (names, taglines, descriptions, captions – German; its categories, collections, spotlights and suggested searches have both languages: `LocalText`), what the store and GitHub deliver (personal apps, commit messages, server messages), log lines, problem and hang reports, the self test's report. `Ui.RepeatsState` knows the steps of both languages ("ThixNote wird installiert", "Installing ThixNote" …). Never change the German text of a pair without the tests (they read German: `GermanTexts` pins the words and de-DE formats; `MATLAUNCHER_TEST_SYSTEM_CULTURE=en-US` plays an English CI runner – run the tests once with it before a push); `LanguageTests` opens every page, view, tab and dialog in English, signed out and in, and fails for a German word. Snapshots: `--language en` draws them in English (German without it); the self test runs in German.
  The macOS menu of the program is MatDesktop's (`UseMatAppMenu()` in `Program.BuildAvaloniaApp`, `MatAppMenu.Install` in `App.Initialize`):
  "Über MatLauncher" opens the About page, "Einstellungen …" (⌘,) the settings page – both bring the main window to the front first –, "MatLauncher beenden" (⌘Q) the end of the tray's "Beenden".

## Map

```
src/MatLauncher.Core   (no UI) models, business layer (static classes), infrastructure, platforms
  MatCloud/             COPY of MatCloud's contract (never edited here, 1.44.0): CloudContract, CloudApps, the sign-in DTOs, DeviceHandoff*, MatCloudClient,
                        CloudHandoff (the hand-over file per app in %LOCALAPPDATA%ThixMatCloudhandoff), Store/ (StoreContract, StoreTicket,
                        RequestStoreTicketAsync: the ticket of MatCloud for the store)
  Models/               StoreModels (StoreCatalog = docs/catalog.json as records: apps, StoreCategory, StoreCollection, StoreSpotlight, LocalText, AppRelevance),
                        ThixApp (catalog entry: feed kind, package patterns, Windows uninstall key or MSI upgrade code, mac bundle,
                        Screenshots = AppScreenshot(file in ScreenshotFolder, caption)), AppChange (a commit),
                        AppVersion (release / nightly / local, build number compare), AppRelease, InstalledApp, AppStatus + AppState,
                        AppQuery (search, AppFilter, AppSort), AppSettings (theme, Language – "de" / "en" / null = the system, at the next start –, AppChannel, updates – AskForUpdateBeforeStart: the question before starting an app whose update waits –, MinimizeToTray = "Anwendung ins Tray minimieren" (TrayBehavior) –, AppsView tiles / list / small tiles, the main window WindowX / WindowY / WindowWidth / WindowHeight / WindowMode – MatDesktop's MatWindowPlacement, only SettingsService.Remember writes it –, Cloud = CloudSettings – only CloudService
                        writes it –, ConnectInstalledApps, FavoriteApps = app ids in the order they were starred – only SettingsService.SetFavorite
                        writes it, Update/Remember keep it), UpdateManifest (+ "installer"), BusinessException; ThixApp.CloudApp = its id at MatCloud;
                        ThixApp.Features = AppFeature (Cloud = it syncs through MatCloud, exactly the apps with a CloudApp; Mcp = AI assistants
                        use it over the Model Context Protocol, no app yet) with AppFeatures (Key for the website, Name, Description = tool tip, Icon);
                        InstallerConfig (SETUP-08: desktopShortcut, autostart, automaticUpdates, minimizeToTray – every Thix app offers the
                        last one –, fileTypes; InstallerSwitch, InstallerFileType, InstallChoices, SetupAction, SetupRequest,
                        AppSetupCommand = how a platform runs an app's package); FeedKind.Store + ThixApp.IsPersonal / LogoSha256 (a personal
                        app: Repository "", no MSI code, no screenshots, its patterns from the store); AppStatus.Access = AppAccess
                        (Public | Granted | NoLongerGranted | Unverified)
  Business/             ManagedApps (the file per installed app that tells it the launcher keeps it up to date – docs/MANAGED-APPS.md; Sync after
                        every detection, Mark after an install, Forget after removing, ForgetAll when the launcher is uninstalled; only the installed launcher
                        writes – Launcher, LauncherForTests –, Read = the app's check), AppCatalog (the catalog in use: Bundled – the embedded docs/catalog.json – or a newer one, Use: an entry that did not change keeps its
                        ThixApp instance, so no page rebuilds its card; an app of the launcher's copy that is gone counts as retired), CatalogFile (reads and checks
                        the file: only repositories of Real-TTX, the manifest and pictures of that repository, plain names, nothing reserved or twice; a wrong
                        entry is left out alone), LiveCatalog (fetches it from GitHub with the ETag, at most every 5 min, keeps it in <data>/catalog.json; an answer that is
                        no catalog or an older one changes nothing; then CatalogService.OnBuiltInAppsChanged → AppService.AppsChanged), StoreFront (how the
                        store arranges the apps: Spotlights, Newest, IsNew = 14 days, InCategory, Special, Collections, Related, UnseenCount / MarkSeen –
                        AppSettings.SeenApps), StoreSearch (ranks: name, keywords, line, category, description, captions; beginnings, compounds, endings,
                        umlauts folded; else words a letter or two off – Meant –, else a part of the words – IsPartial –; IsStrong, Reason, Mark for the UI;
                        AppService.Query uses it for the library too), StoreService (the store's talk with GitHub WITHOUT the API: PictureAsync – raw.githubusercontent.com
                        /<repo>/main/<ScreenshotFolder>/<file>, kept in <data>/store/<app>/, asked again once a day with the ETag, LogoAsync = the logo of an app newer than the launcher, only with the checksum of the catalog, "-dark" first in
                        the dark theme, only PNG, safe names –, ChangesAsync – github.com/<repo>/commits/<main|dev>.atom, first line of the
                        whole message, 6 h in memory –; WebPageUrl = the app's page thixapps.de/apps/<short name> to share – null for a personal app –, CheckWebPageAsync = whether that page is there for everybody: StoreApi.WebPageExistsAsync, 200 Public / 404 NotPublic – the store hides the app from visitors – / else Unknown, kept 1 h), AppService (state per app in memory, Query/Count, RefreshAsync, DetectInstalledAsync, InstallAsync = install or
                        update with download + SHA-256 (a rolling channel puts every build under the same address: its manifest is read again
                        right before – ReleaseToInstallAsync, the last answer when it cannot be read –, and once more after a
                        ChecksumMismatchException when a newer build replaced the package meanwhile; the same build again = damaged), UninstallAsync, LaunchAsync, UpdateAllAsync, InstalledFavorites = the favourites that are
                        installed, in their order – title bar and tray –; one action per app; all checks; every
                        call to the system on a worker thread, the state read by the UI never asks the system – HasDetected after the
                        first detection –; DescribeActivity for the hang report; every install that ends without the app is in the log with the sentence the user
                        is shown – also a refusal before the download; TryPauseActions / ResumeActions / EnsureActionsAllowed: the launcher's own update pauses
                        the actions only while none runs – an install, update, removal or "Alle aktualisieren" – and then refuses new ones with a sentence),
                        CloudService (sign-in in the browser / with a password, CheckAsync in the background, HandOffAsync before the setup of a fresh
                        install: at most 8 s, never throws; ForgetHandoff after removing), SettingsService (Update = what the user chooses,
                        under LockConfiguration – a policy refuses only a value turned ON now (a value from before the policy blocks
                        nothing else), a file error is a BusinessException; Remember = window, menu, tiles / list; Favorites / IsFavorite / SetFavorite(id, bool) – a new star
                        goes to the end, the same value twice changes nothing, an id the launcher does not know (AppService.Find: built in or a
                        personal app of the account) is refused (BusinessException at FavoriteApps); Favorites leaves out an id it does not know
                        now, but settings.json keeps any id of the form of an app id – a personal app's star survives a start before its catalog
                        was read; a file error is a BusinessException too ("Der Favorit konnte nicht gespeichert werden."); a
                        personal view choice, NOT under LockConfiguration; Update and Remember build on the stored settings under the store's
                        lock, so they never drop a star saved meanwhile; Changed
                        tells every window, page and the tray), AccessPolicy (LockConfiguration,
                        DisableAppChanges, DisableUpdates, DisableCloud), AutostartService
                        (HKCU Run / LaunchAgent), InstallService (Windows self-installing exe; a first install over an old ThixLauncher
                        keeps its autostart, desktop shortcut and automatic updates), LegacyLauncher (MatLauncher was ThixLauncher up to
                        0.1.212: AdoptData – setup and start, once, marker "adopted-from-thixlauncher" – copies %LocalAppData%\ThixLauncher /
                        ~/Library/Application Support/ThixLauncher without downloads, updates, logs, when MatLauncher has no settings yet, and
                        CloudService.AdoptLegacyToken protects the device token again – TokenStore.ReadLegacy: the old DPAPI entropy, the old
                        Keychain service –; RemoveOldInstallation – the installed MatLauncher, 5 s after its start – ends a running
                        ThixLauncher, carries its autostart and desktop shortcut over, removes its Run value / LaunchAgent, shortcuts,
                        uninstall entry, program folder or old bundle (only one whose Info.plist still says info.schmoldt.thixlauncher) and,
                        once adopted, its data folder; macOS: running from ThixLauncher.app – the old updater swapped its content –
                        MacAppBundle.StartRename moves it to MatLauncher.app and opens it again; only for the installed program, never a
                        development run or one with its own data folder; tests point it at their folder), UpdateService + MacAppBundle (own OTA;
                        DownloadUpdateAsync: a package replaced since the check – ChecksumMismatchException – once more with the manifest of now;
                        the restart says "--tray", asked for in the window or with the window open a marker "show-window-after-update"
                        in the update folder brings the window back once),
                        InstallerOptions (SETUP-08 of MatDesign for the launcher itself: installer.json – embedded, and as "installer"
                        in its update manifest – offers desktop shortcut, autostart, automatic updates, the tray, no file types; the command line
                        --quiet / --update / --configure [--desktop-shortcut=yes|no --autostart=yes|no --automatic-updates=yes|no
                        --minimize-to-tray=yes|no --file-types=…] [--start], a wrong value = exit code 2; Current/Apply), AppInstallOptions (SETUP-08 for the
                        apps: the block "installer" of their manifests → what to ask (ForThisSystem) and the setup's arguments
                        (SetupFor: first install "--quiet" + every offered option [+ "--start" with autostart], macOS "--configure …";
                        builds without the block keep WindowsQuietInstallArguments; an update is "--quiet" alone); AppService.InstallOptionsOf),
                        CatalogService (the personal apps of the signed-in account, docs/PERSONAL-APPS.md §7: a ticket of MatCloud –
                        CloudService.StoreTicketAsync, in memory, reused until 60 s before it ends – goes to the store only when its list of
                        issuers names SHA-256(issuer) (TrustedTicketAsync; else IssuerUntrusted and nothing is sent), the catalog checked
                        entry by entry (PersonalAppRules: the rules of §6, the reserved values of the launcher, the collision with a
                        built-in app; StorePlatform = the platform named to the store – win-arm64 asks for win-x64, no other system
                        gets personal apps; 400 bad_platform has its own sentence), knownLogos only of the cache's own "apps" while
                        signed in as its account, the list of issuers held 1 h but asked again on a manual refresh and after
                        IssuerUntrusted, kept in <data>/personal-apps.json + personal-apps/<id>.png (written atomically, no ticket, no
                        address; "apps" of the cache's account – serverUrl + deviceId + accountKey – and "retained" installed ones),
                        KnownApps = both without collisions, Status (PersonalCatalogState Off | Loading | Ready | NotSupported |
                        IssuerUntrusted | Unavailable + the sentence of Einstellungen › Cloud), AccessOf / IsVisible (the table of §7.5),
                        RefreshAsync (worker, single flight, automatic at most every 5 min, never throws), MarkNoLongerGranted (the store
                        said app_not_available), ForgetUninstalled (after each detection), LoadCacheAsync (at start); it never calls
                        AppService); IsHidden / HidesAny (the built-in apps the store does not offer here, §12: "hidden" of the account's
                        catalog while signed in as the cache's account, else GET /public – asked when not signed in or the catalog did not
                        come –, kept in personal-apps.json and public-rules.json); AppService merges: Apps = AppCatalog.Apps + KnownApps
                        filtered by IsVisible (installed always; a built-in one unless hidden – its first install is refused), Find (also hidden known ones),
                        AppsChanged (the list or an app in it changed); a personal app is asked at the store only while Granted (never
                        "Update verfügbar" otherwise), installed only Granted and always with a fresh "/release" (download: true) right
                        before the download – StoreApi.DownloadAsync, once more after a 403/404 –; removing and starting work always
  Infrastructure/       ReleaseFeed (manifest of a rolling channel, GitHub release list, download with checksum – another status throws
                        DownloadException, a wrong checksum ChecksumMismatchException –; FeedKind.Store through StoreApi with the ticket the business layer gives: file name against the
                        app's pattern without IgnoreCase, the release signature, the address; HandlerForTests),
                        StoreApi (thixapps.de /thix-store/api/v1/{issuers,catalog,release}, and WebPageUrl / WebPageExistsAsync for an app's page on the website: its own client, no redirect, no decompression,
                        no Authorization; JSON with JsonDocument / Utf8JsonWriter; the release's "installer" block by hand and checked –
                        ReadInstaller, a bad one makes the answer invalid –; StoreAnswerException = status + code only from a JSON
                        "error"; a package pattern that runs out of its 1 s does not match; DownloadAsync from the signed address: two GitHub hosts only, never more than "size" bytes; HandlerForTests),
                        ReleaseSignature (the statement of §4.7, ES256 / P1363, Keys compiled in – empty until the owner made the key –,
                        KeysForTests), SampleStore (the store in memory – also the website's pages /apps/<short name>: 404 for an app in PublicHidden, WebPageCalls –: the ticket checked like the plugin, Apps / Grants / Revoke /
                        Releases, ThixLab with a logo and ThixBeta, the cases RedirectTo, PlainText429, Bare404, NotConfigured,
                        TamperedSha, UnsignedRelease, ForeignUrlHost, OversizedDownload, ExpireNextDownloads, RefuseNextTickets,
                        RawInstallers, UnknownPlatform, KnownLogosSeen and its counters), SamplePicture (also Logo: a square sample logo),
                        SampleGitHub (GitHub in memory: tests, self test, snapshots; the store's pictures – Pictures, else SamplePicture
                        PNGs, with ETag/304 – and commit feeds – Commits –; apps of one repository – ThixOffice – told apart
                        by the manifest's and the package's file name; a test may give its own apps; Installers = the "installer" block per
                        app, the sample MatNote has one; HoldDownloads holds every package download at 42 % until released; BeforeAnswer runs before each answer – a test publishes a
                        new build right when its package is asked for), SampleCloud (MatCloud in memory;
                        a really signed store ticket, TrustedEntry for the store, TicketsSupported, TicketFailure (429, 502 …), UntrustedIssuer, AccountId, a new device
                        id at every sign-in), TokenStore (DPAPI / Keychain),
                        SettingsStore, AppPaths, AppInfo, AppClock, Log (+ Recent: the newest lines in memory), ProblemReports (crash and hang
                        reports; a hang dump is read from a snapshot of the process – PssCaptureSnapshot, the launcher stands still for
                        milliseconds – by ANOTHER process: MatLauncher itself with "--write-dump <pid> <file.dmp>" (WriteDumpOf), stopped
                        after DumpDeadline = 2 min: the DAC that MiniDumpWriteDump runs can loop forever on a snapshot, never in the launcher; at most one per run,
                        the newest KeptDumps = 3 stay; tests use the MatLauncher.exe next to them – TestData.DumpWriter)
  Platform/             IAppSystem + AppSystem (the current one; UseForTests; ActivityOf = closed, in the tray or in use: Windows/AppWindows looks for a visible
                        window, macOS asks lsappinfo whether the app is in the Dock), WindowsAppSystem (uninstall entry, MSI products by their upgrade code, the app's setup with
                        the AppSetupCommand – quiet: stderr is read, exit code 2 = the setup refused the options –, its uninstaller),
                        MacAppSystem (bundle in /Applications or ~/Applications, ditto / hdiutil, quit, swap, then "--configure …"),
                        LinuxAppSystem (docs/LINUX.md: ~/.local/opt/<program> with linux-app.json, the package's own install.sh, then "--configure …"; an open app is
                        never ended – NeverEndsApps –, an app without "linux" in the catalog is not offered – Offers),
                        SampleAppSystem (a computer in memory; Setups records every AppSetupCommand, RefuseOptions; MachineWide /
                        BundleIdentifiers play the rule for personal apps), InstallInfo (DisplayIcon path, bundle version; the rules for
                        personal apps as pure functions the three systems share and tests check: UninstallHives, UsesWindowsInstaller,
                        IsOwnBundle, CheckBundles), CommandLine,
                        Windows/ShellLink. A personal app is detected only under HKCU (never HKLM, never Windows Installer) and on macOS only
                        with its own CFBundleIdentifier; a first install on macOS never replaces a bundle of the same name that is another
                        app, and the package must hold the app's own bundle
src/MatLauncher        (Avalonia app)
  Program / App         start-up: the writer of a hang dump (--write-dump, before anything else), ProblemReports, self test, snapshot, the priority
                        (ProcessPriority.EnsureNormal: Idle / below normal – a start from the Task Scheduler, inherited by the restart after an
                        update and by every app started from here – is raised to Normal, a line in the log; starved below normal, MatLauncher did
                        not answer for tens of seconds while builds or tests ran, 14.12.2026), setup mode (InstallerOptions.Parse: Windows --update, --quiet, --uninstall;
                        both --configure; wrong options = exit code 2), single
                        instance (MatSingleInstance), tray, AppCoordinator, UpdateCoordinator; ShowMainWindow, Notify, ExitApplication
  AppCoordinator        at start the cache of the personal apps, then the detection; reads the apps at start (at the sign-in at once, without a
                        network again after 15 s, then less and less often: AppService.IsOffline) / every 6 h / after a channel
                        change (the catalog of the personal apps first); after a sign-in or sign-out the catalog at once
                        (RefreshPersonalAppsAsync, also "Jetzt abrufen"); automatic app updates; announces new updates once
  UpdateCoordinator     the launcher's own updates (check, full auto update); between the download and the start it waits until no app is
                        being changed and no dialog is open (PauseAppActionsAsync: DialogHost.IsAnyOpen + AppService.TryPauseActions on the UI
                        thread) – ending the launcher would cut an app's install off without a word
  AppActions            the actions of an app for every page and the tray: main button (Aktualisieren / Öffnen / Installieren),
                        second button, Start (the installed version – also while an update waits; null while busy / not installed / no program
                        file: the click on a picture, a double click, Space), FavoriteTip ("Zu Favoriten hinzufügen" / "Aus Favoriten entfernen"),
                        may it be removed, RunAsync (asks the install options before a first install, asks before removing), StartAsync = EVERY
                        start (tiles, rows, menu, Space, title bar favourites, tray; RunAsync's Open): while an update waits it asks first
                        (AsksForUpdateBeforeStart: an update, not busy, no DisableAppChanges, the setting on; UpdateBeforeStartDialog) – updated
                        first, the new version starts (updated meanwhile: it just starts); a failed update starts nothing; "Nicht mehr fragen" that
                        cannot be saved does not stop the start; askForUpdate false only for the "Öffnen" beside "Aktualisieren" (the choice
                        is made there); from the tray on the window while it is shown, else a window of its own and a notification when done
  TrayBehavior          "Anwendung ins Tray minimieren" (AppSettings.MinimizeToTray, installer.json, Einstellungen › Allgemein): on – the tray
                        icon, the X / Esc hide the window, a start in the background stays hidden, macOS: in the Dock only while the window is
                        open (NSApplication activation policy, objc) –; off – no tray icon, closing ends MatLauncher (MainWindow.ExitRequested →
                        App.ExitApplication), every start shows the window, an ordinary Dock app; ApplyTrayIcon on SettingsService.Changed
  MainWindow            starts where it was (MatWindow.RestorePlacement: off the screens connected now centred in its default size, maximised or full screen again
                        on the screen where it was – else the primary one – with normal bounds that fit; PlacementChanged → SettingsService.Remember);
                        MatTitleBar (logo, word mark, then after a hairline "Favoriten" with the INSTALLED FAVOURITES to start – in the order
                        they were starred, AppService.InstalledFavorites; the whole strip gone when there is none; ghost buttons with the logo,
                        tool tip "<Name> starten", the start on a worker; FavoriteButtons / ShowsFavorites for tests), MatNav (Bibliothek, Store, Updates (n) = the
                        library filtered, Einstellungen; foot: the cloud state → Einstellungen › Cloud, version = About, fold), page host; an app's page goes back to where it was
                        opened (store or library); keyboard (OnPreviewKeyDown)
  Pages/                AppsPage = the LIBRARY, the start page (the installed apps; title with the compact toolbar beside it – search /
                        filter "Alle installierten" | "Mit Update" / sort / "Nach Updates suchen" / "Alle aktualisieren (n)" while updates
                        wait (AppService.UpdateAllAsync, one run at a time, IsUpdatingAll/CanUpdateAll; also Ctrl/Cmd+U and the tray) /
                        big tiles ("grid") / small tiles ("grid-small") / list, under the title when narrow – and the state line; on "Updates" a waiting update of MatLauncher
                        itself (button → Einstellungen › Updates); the apps as poster tiles – the logo big on the band – (default), as small
                        tiles – AppsView.SmallTiles, container theme AppIcon: icon and name like a phone's home screen, a dot for an update, a
                        star for a favourite, no buttons – or card rows, remembered via
                        SettingsService.Remember; the last tile AddAppsCard "Apps hinzufügen" opens the store; a click on an app's picture
                        (a row's or small tile's logo), a double click anywhere on it or Space STARTS it, a click on its texts only chooses it, Info or Enter
                        opens its page; the right click on a card – or the context key / Shift+F10 on the chosen one (OnListContextRequested) –
                        opens its menu (AppCard.FillMenu: Starten, Aktualisieren, Details, the favourite, Teilen …, Deinstallieren); actions of the chosen app below), StorePage (StoreView Home | Category | Collection | All | Search; above all the bar of the categories. Home: the banner – the spotlights of the
                        catalog on AppColors.Banner, turning every 9 s in the running app only, never under the pointer or the focus –, then sections built
                        from StoreFront and rebuilt only when the catalog or the list changes: shelves (AppShelf) for the personal apps and the newest,
                        the collections (CollectionCard), every category as rows (StoreRow, at most 6, no special ones), "Für besondere Fälle". A category, a
                        collection or every app (sort, filter): poster tiles with their cover; a click on a tile or its Info opens its page, the picture of an
                        installed app starts it, the round install button installs. Search: the best hit big, "Passt auch", "Kommt in der Beschreibung vor";
                        nothing found: the suggested searches. Esc: out of the search, to Home, to the library; typing anywhere starts the search – MainWindow.OnTextTyped –);
                        StoreStyles.axaml: the look of these parts; both pages reconcile their cards with AppService.Apps on AppsChanged – new cards, gone
                        cards, a card rebuilt when its ThixApp is another instance – and so do the big one and the title bar),
                        TileStyles.axaml (the tile theme AppTile 264 x 280 with its own template: under the pointer the card rises 2 px –
                        Panel#Lift, the hit area stays – over a soft shadow – Panel#Shadow: the overlay token blurred wide and faint, only under the pointer, its panel 40 px
                        past the tile because a visual draws only inside its bounds; ClipToBounds False on the item –, an opaque base of
                        Mat.Surface under the frame so a tint never shows the shadow through; the band takes the tile's state – Surface2,
                        Surface3 under the pointer, AccentSoft chosen – and the chosen tile a second accent line (tile-ring), the focus ring
                        2 px; the hover zoom of logo and cover; a light cover in the dark theme dimmed (AppPicture class light-in-dark); the
                        progress capsule (track BorderStrong); the start: Panel.start-area.can-start:pointerover darkens a cover (start-scrim,
                        fading like the cover) – the logo keeps its colours – and fades and grows in the play mark (Panel.start-mark: a
                        blurred halo of Mat.Overlay at 0.5 under the round Border.start-dot, a raised chip like Info and the star: Mat.Surface
                        with the accent glyph and a 1 px Mat.Border hairline, Surface3 under the pointer) in the picture's middle; Info and
                        the star (Button.tile-chip, round 30 px, raised: the card's colour with a BorderStrong hairline, Surface3 under the
                        pointer; in the dark theme in the library a light wash of Mat.Border over the band, BorderStrong under the pointer –
                        AppCard sets the class dark, no surface token is lighter than the band there; on a store cover the card's colour):
                        not there at all – IsVisible – until the pointer is over the card or it is chosen or holds the focus, the star of a
                        favourite (class on) always, filled in the accent – in the library (class library on the band or row) at rest the bare
                        glyph, its chip back under the pointer, chosen or focused; the store's install button (tile-install) the same way, pressed
                        it gives way; motion 120 – 180 ms; included by both. Keyboard on the tiles (both pages' OnListKeyDown): Enter
                        opens the chosen app's page, Space its default action (AppCard.RunDefaultAction: start, or install in the store) –
                        on "Apps hinzufügen" both open the store; Tab / Shift+Tab go from the chosen card through its visible buttons –
                        a store tile's link chip, Info, the star, the install button or the row's action: AppCard.TabWithin / MoveFocus, the list itself is one Tab
                        stop; the star raises FavoriteRequested and the page calls SettingsService.SetFavorite, a refusal in its InfoBar), AppDetailPage (like a store page: header card – the name, then on its line the feature chips and, for a personal app,
                        the chip "Persönlich" – with the actions – Deinstallieren after a gap – and, top right, the star of an installed app ("Zu Favoriten" / "Favorit" in
                        the accent's tint), the overview lists the features with their meaning, the gallery: one picture big with its caption, the others as thumbnails;
                        its category as a chip, the rows "Passt gut dazu" at its foot – StoreFront.Related; "Zurück" goes through the apps on the way, MainWindow._detailPath –;
                        tabs Übersicht | Änderungen (StoreService.ChangesAsync, a row opens the commit) | Details; a personal app: the chip
                        "Persönlich", no Änderungen, no project link, Quelle "Persönliche App über thixapps.de", the InfoBar of its access;
                        goes back when its app goes, rebuilds when its value changes), SettingsPage (tabs Allgemein | Apps | Cloud | Updates | Erweitert;
                        Cloud like ThixClip: the address starts with CloudService.DefaultServerUrl = https://matcloud.info, the one used before stays; the code in a card or user name and password; connected: the account, Abmelden, "Neue Apps gleich verbinden";
                        the card "Persönliche Apps" with CatalogService.Status and "Jetzt abrufen"), AboutPage
  Controls/             ONE code base per control: AppColors + BannerBrushes (the app's own colour from the catalog: the banner, a collection, the wash behind a logo;
                        white on it in both themes – the only colours that are no tokens), StoreRow (an app as a compact row, a search result with Explain),
                        AppShelf, CollectionCard, ColumnsPanel (as many equal columns as fit), AppCard (one app as tile, small tile or row, same parts; a library card has a right-click menu
                        (FillMenu, MenuTexts / ClickMenuItem for tests); the small tile: the logo 60 px with the state's dot (HasAttentionDot:
                        an update waits, no longer granted) and a favourite's star (HasFavoriteMark) at its corners, the name under it, the
                        rest in the name's tool tip; AppCardMode Library | Store; the tile a
                        poster: the band fills it; the picture part (PictureArea) has a fixed height (ArtHeight 206) – the logo big a little
                        below its middle (library, LibraryLogoMargin; above it while busy, clear of the progress), or the cover at the top, whole in its width like the store's big picture, fading
                        (FadePanel) into the band (store) – and STARTS an installed app with a click (AppActions.Start, also while an update
                        waits; CanStart; while busy the click only chooses; a double click there starts once; tool tip "<Name> starten (Klick
                        oder Leertaste)", the hand cursor only then; an installed app whose program file is missing: the reason as the tool tip); its top row: the state badge left (StateBadge.OnPicture: a solid pill with a dot, "Update auf
                        0.1.12", "Wird installiert" without "…", ends in "…" rather than run under the buttons), on a store tile the link chip (ShareButton, HasShareButton: a ShareFlyout at the chip, the tile chosen first), then Info and the star right
                        (InfoButton → DetailsRequested, FavoriteButton → FavoriteRequested – the page saves it –, ShowFavorite; HasFavoriteButton only for installed
                        apps, IsFavorite); its foot row on one centre line the logo in a ring (store), the round install button of a store
                        app not installed yet (HasInstallButton, InstallButton = AppActions.Primary "Installieren: MatNote", tool tip "…
                        (Leertaste)" plus the setup's hint) and, while busy, the progress on a capsule (HasProgress); under it the name – the app's feature chips at the right of its line (Features, clear of the picture's corners; the name is cut,
                        never pushes them off) – and the line, so every name stands on one line: the tagline in up to two lines (cut at a word), while busy what the
                        badge does not say (Ui.BusyLine: "Herunterladen · 42 %", a step of its own, else the versions – never "MatNote wird
                        installiert" again); the badge only where it says something (ShowsBadge: no "Installiert" in the library, no "Nicht
                        installiert" in the store – there the install button says it; the rows, the big one and the app's page name every
                        state). The row: the logo (a click starts, the play mark on it under the pointer), the texts with the version (the feature chips
                        beside the name), the
                        action button only where its action is not Open (HasActionButton: Aktualisieren, Installieren, a disabled "Öffnen"
                        with its reason; no room taken otherwise), then the badge and Info and the star in a slot of fixed width (nothing
                        moves when they show) at the row's right edge: badges and stars of all rows end on one line. ActionRequested (Open from the picture / double click /
                        Space, Install, the row's action), DetailsRequested (Info); RunDefaultAction (Space); the version is the texts' tool
                        tip, state and version (and "Favorit") the card's AutomationProperties.HelpText), AddAppsCard (the same poster with a
                        round plus where the logo stands; the line short, the whole sentence its tool tip), FadePanel (its children fade out
                        at its foot: an opacity mask), AppPicture (a picture of the store: loads when shown and on a theme change, the logo
                        stands in; class light-in-dark when the dark theme has only the light picture),
                        ShareFlyout ("Teilen": the link to the app's page on thixapps.de, "Link kopieren" – the clipboard of its window –, "Im Browser öffnen"; when it opens it asks CheckWebPageAsync and offers nothing for a page hidden from visitors; from the app page's ShareButton, the store's HeroShare, a store tile's round link chip – AppCard.ShareButton beside Info, like it shown under the pointer, chosen or focused, Tab reaches it – and the library card's menu "Teilen …"),
                        AppLogo (a personal app: its PNG of the store decoded in the background – Ui.PersonalLogoAsync, kept by id + SHA-256,
                        never a missing one –; an icon the sprite lacks is "apps"), StateBadge ("Nicht mehr freigegeben", also in the
                        library), FeatureChips (an app's features: icon + word in Mat.AccentText on Mat.AccentSoft, the meaning as tool tip; on a
                        tile's band (IsOnBand) Mat.Surface with Mat.Border – the band takes the tile's state –, a tile with several features shows icons
                        only (IsCompact) so the name keeps its line; hidden without features), ActionBar, IconLabel, InfoBar, FormErrors
  Tray/                 TrayIcon (TRAY-01 order; own items: start each installed FAVOURITE in its order – StartItems(), none: no such part –,
                        Nach Updates suchen, Alle Apps aktualisieren; the tool tip counts the installed apps; amber dot while updates wait)
  Setup/                MatLauncherSetup (MatSetupWindow: install, update, uninstall; the Options switches from installer.json)
  Dialogs/              AppOpenDialog ("Aktualisieren" meets an open app: Nach dem Schließen aktualisieren – the default –, Beenden und aktualisieren –
                        not for leaveAloneWhileRunning –, Abbrechen), ConfirmDialog, InstallOptionsDialog (SETUP-08: a switch per offered option, the app's defaults – "Anwendung ins Tray minimieren"
                        after the autostart, TrayTitle / TrayDescription shared with the setup and Einstellungen; Installieren /
                        Abbrechen), UpdateBeforeStartDialog (logo, both versions, "Aktualisieren und starten" / "Ohne Update starten" /
                        "Abbrechen" = Esc in one row, "Nicht mehr fragen" – hidden under LockConfiguration, on again in Einstellungen › Apps; one
                        question per app: a second start of it brings the open one to the front),
                        ProblemReportDialog; DialogHost (every dialog: modal on a visible owner, else – the tray – a window of its own, centred, on top;
                        IsAnyOpen)
  SelfTest, Snapshot, Ui (ShowOutcome: the result of an action on an app in its page's InfoBar, scrolled into view – and as a notification
                        when that page is no longer on the screen, AppActions.OutcomeTitle; the store's InfoBar stands above its scrolling part)
  UiWatchdog            knocks on the UI thread every second (HangDetector: a hang = the oldest knock not run for 8 s, so a late
                        watchdog is no hang; a check more than 5 s after the one before (MaxWatchdogGap) means the watchdog itself was
                        held with the whole process – WatchdogHeld: the knocks of that time are forgotten, no report, a line in the log
                        (a dump of 13.12.2026: idle in GetMessage, the knock ran 58 s late, the watchdog came back at 55 s); writing a
                        report is no hold, BusyUntil; sleep neither; a hang while the Windows session is disconnected or locked, or up
                        to 30 s after it came back, gets no report either – SessionPresence (WTSQuerySessionInformation, WTSSessionInfoEx:
                        not WTSActive or locked; asked every second), Excuses, a line in the log: on pc-terminal, used over remote
                        desktop, every hang report of 13. – 15.12.2026 lay in a time the session was disconnected); the report says what the UI thread did (UiThreadProbe: CPU time over the hang, whether it
                        takes a WM_NULL – waiting in a message loop or not –, IsHungAppWindow), what ran (AppService.DescribeActivity),
                        the newest log lines, and the length of the hang without the pause of the dump
tests/MatLauncher.Tests
tools/catalog.mjs         fills in docs/catalog.json (addresses, logo checksums, features, time), --check for CI
tools/release-signing.js  the release key of the personal apps: new | public | sign (Node's crypto, no packages)
tools/desktops/           verify-desktops.yml: plan.mjs = its jobs from the catalog, desktop.sh = a GNOME or KDE Plasma without a screen and the apps on it, distribution.sh = the apps in
                          the container of another distribution, users.sh = two people with an account of their own on one computer,
                          keyring.sh = the shared LinuxApp.cs (called by the program in keyring/) with the closed keyring of GNOME or KDE and its question for the password, and
                          with one that does not run yet, gives no answer, comes later, is started anew or is not there
docs/CATALOG.md           the catalog of the store: adding an app, the fields, what the launcher checks
docs/MANAGED-APPS.md      the binding interface of the apps the launcher keeps up to date (no update into an open app, the managed file)
docs/PERSONAL-APPS.md     the binding interfaces of the personal apps (MatCloud ticket, thix-store 2.0, launcher)
```

## Conventions

- **Microsoft C# coding conventions**, file-scoped namespaces, `_camelCase` fields, human-readable names, early returns.
- **Business layer = static classes.** UI never touches `SettingsStore`, `ReleaseFeed`, the registry, files of other apps
  or processes; pages ask `AppService`. Validation **and permission checks** (AccessPolicy, state, checksum) live in the
  business layer. Errors are `BusinessException(message, field)`; the UI shows them at the `MatFormField` with that
  `FormErrors.Field` or in the page's `InfoBar`. `FeedException` / `AppSystemException` become `BusinessException` there.
- **Every package is checked** (SHA-256 from the manifest or GitHub's digest); a package without one is refused. File names
  from feeds pass `ReleaseFeed.IsSafeFileName`. Never log tokens; GitHub is used without one. A personal app is installed only
  with a valid release signature (`ReleaseSignature`) – the store is no trust anchor for code; the ticket of MatCloud is never logged,
  never written to disk and never sent after a redirect.
- **The apps own their installation**: on Windows the launcher runs the app's setup and uninstaller (per user, entry under
  HKCU\...\Uninstall\<app>) and never writes that entry itself; on macOS the bundle is the installation.
- **UI rules:** toolbar above lists (search, filter, sort), actions below, left-aligned, positive to negative, delete after
  a gap; buttons in one row; icons where they help (MatDesktop's sprite only); tabs for areas of one item; hide what does
  not apply (Deinstallieren only for installed apps, the second button only while an update waits); cards keep their
  distance; the about page opens from the version bottom left. Colours only from MatDesktop's theme (`{DynamicResource
  Mat.*}`, `control.Use(...)`), never a literal. Version text `Version x · channel` (SETUP-07). Icon-only buttons get
  `AutomationProperties.Name` and a tooltip. Several instances of a control on one page must work (no static state).
- **Avalonia:** a property bound with `control.Use(...)` is not overridden by setting it: rebuild the child instead (AppLogo).
  `ListBox` handles Enter itself: listen with `handledEventsToo`.
- **The UI thread never waits for the system:** registry, Windows Installer, files of other apps, processes, downloads and
  setups run on a worker (`Task.Run` in the business layer, so whoever calls it is safe); no lock is held across such a call.
  Windows Installer can wait while another installation runs, and creating, closing or starting a freshly downloaded program can
  wait for the virus scanner. `UiThreadTests` hold it with a system whose detection waits.
- **Platforms:** one code base; differences behind `OperatingSystem.IsWindows()/IsMacOS()` in one class each. macOS cannot
  be checked from the Windows machine: CI builds and tests it, the owner tries it on a Mac.
- Edit text files with the editor tools or Node/`[IO.File]` with UTF-8: Windows PowerShell 5.1 `Get-Content`/`Set-Content`
  double-encode umlauts.

## Versioning, branches, CI

- `Directory.Build.props` holds major/minor. CI sets `Channel`, `BuildNumber` (GitHub run number of the workflow),
  `BuildDate`: release `0.1.42-20261116` (main), nightly `nightly-43-20261116` (dev), local `local-20261116` (everything else).
- Branches: `main` = release, `dev` = nightly. **Commits are authored by Matthias Schmoldt only – no co-author trailers, no
  other names, no "generated with" lines.**
- `.github/workflows/catalog.yml`: a push that changes only `docs/catalog.json` or a logo is checked here and builds no launcher (`desktop.yml` ignores these paths).
- Every step that runs tests has `timeout-minutes` and `--blame-hang-timeout` (`WorkflowTests`): a test that hangs is named and ends the job.
- `.github/workflows/desktop.yml` (every branch): Windows (test, publish win-x64 single file = `MatLauncherSetup.exe`, self
  test), macOS (test, publish osx-arm64 + osx-x64, `package-macos.sh` → dmg/zip), Linux (test, publish linux-x64, `package-linux.sh` → tar.gz,
  `smoke-linux.sh`), publish (manifest
  `matlauncher-update.json` and the same as `thixlauncher-update.json` – the bridge for installed ThixLaunchers, which ask that name
  and install MatLauncherSetup.exe / MatLauncher-macOS-*.zip from it; keep it as long as old installations may exist –, rolling releases
  `release-channel` / `nightly-channel`, versioned release `v<version>` on main).
