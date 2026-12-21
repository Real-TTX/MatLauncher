// Brings docs/MANAGED-APPS.md into an app's repository: an app MatLauncher installed does not update itself.
//   node tools/managed-rollout.mjs <repository folder> [<repository folder> …]
// Per folder (a checkout of the app's dev branch – this script never commits, never switches a branch):
//   1. src/*.Core/Business/LauncherLink.cs – a copy of tools/app-side/LauncherLink.cs in the namespace of its UpdateService
//   2. UpdateService.CanUpdate stands down while LauncherLink.IsManaged
//   3. every Pages/SettingsPage.axaml with the InfoBar "UpdateMessage": the card "Updates kommen über den MatLauncher" with "Im MatLauncher öffnen",
//      and in its code-behind the card's visibility and the click
// Runs again without harm (each step looks whether it was done). What does not fit the usual shape is reported, nothing is guessed.
import fs from 'fs';
import path from 'path';
import { fileURLToPath } from 'url';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const LINK = fs.readFileSync(path.join(HERE, 'app-side', 'LauncherLink.cs'), 'utf8').replace(/\r\n/g, '\n');
const CAN_UPDATE = 'public static bool CanUpdate => !AppInfo.IsLocalBuild && !AccessPolicy.AreUpdatesDisabled &&';
const CAN_UPDATE_NEW = 'public static bool CanUpdate => !AppInfo.IsLocalBuild && !AccessPolicy.AreUpdatesDisabled && !LauncherLink.IsManaged &&';
const BAR = '<controls:InfoBar x:Name="UpdateMessage" />';
// where the page sets its update controls from CanUpdate: the card's visibility goes right after the first of these that stands once
const ENABLES = [
  'CheckUpdatesSwitch.IsEnabled = AutoInstallSwitch.IsEnabled = UpdateService.CanUpdate && !locked;',
  'CheckUpdatesSwitch.IsEnabled = UpdateService.CanUpdate && !locked;',
  'CheckUpdateButton.IsVisible = UpdateService.CanUpdate;',
];
const RELEASE_CLICK = 'private void OnReleasePageClick(';

const read = (file) => { const text = fs.readFileSync(file, 'utf8'); return { text: text.replace(/\r\n/g, '\n'), crlf: text.includes('\r\n'), bom: text.startsWith('\uFEFF') }; };
const write = (file, { text, crlf }) => fs.writeFileSync(file, crlf ? text.replace(/\n/g, '\r\n') : text);
const walk = (dir, out = []) => {
  for (const entry of fs.readdirSync(dir, { withFileTypes: true })) {
    if (['bin', 'obj', 'node_modules', '.git'].includes(entry.name)) continue;
    const full = path.join(dir, entry.name);
    entry.isDirectory() ? walk(full, out) : out.push(full);
  }
  return out;
};

let failed = false;
for (const repo of process.argv.slice(2)) {
  const report = [];
  const problem = (text) => { report.push('!! ' + text); failed = true; };
  const files = walk(path.join(repo, 'src'));
  const services = files.filter((f) => /[\\/][^\\/]+\.Core[\\/]Business[\\/]UpdateService\.cs$/.test(f));
  if (services.length === 0) problem('no src/*.Core/Business/UpdateService.cs');
  for (const service of services) {
    const file = read(service);
    const namespace = file.text.match(/^namespace ([\w.]+);/m)?.[1];
    if (!namespace) { problem(`${service}: no file-scoped namespace`); continue; }
    const link = path.join(path.dirname(service), 'LauncherLink.cs');
    const copy = LINK.replace('namespace MatLauncher.AppSide;', `namespace ${namespace};`);
    if (!fs.existsSync(link) || read(link).text !== copy) { write(link, { text: copy, crlf: file.crlf }); report.push(`LauncherLink.cs → ${namespace}`); }
    if (file.text.includes(CAN_UPDATE_NEW)) report.push('CanUpdate: done before');
    else if (file.text.split(CAN_UPDATE).length === 2) { file.text = file.text.replace(CAN_UPDATE, CAN_UPDATE_NEW); write(service, file); report.push('CanUpdate: stands down while managed'); }
    else problem(`${service}: CanUpdate is not of the usual shape`);
  }

  const pages = files.filter((f) => /[\\/]Pages[\\/]SettingsPage\.axaml$/.test(f));
  if (pages.length === 0) problem('no Pages/SettingsPage.axaml');
  for (const page of pages) {
    const xaml = read(page);
    const code = read(page + '.cs');
    if (!xaml.text.includes('x:Name="LauncherManagedCard"')) {
      const at = xaml.text.split(BAR);
      if (at.length !== 2) { problem(`${page}: no single ${BAR}`); continue; }
      const indent = xaml.text.slice(0, xaml.text.indexOf(BAR)).match(/[ \t]*$/)[0];
      // a page without {mat:T} speaks German only (KommasKorrektus): its card too
      const bilingual = xaml.text.includes('{mat:T ');
      const t = (de, en) => bilingual ? `{mat:T '${de}', '${en}'}` : de;
      const card = [
        `<!-- an app MatLauncher installed: its updates come from there (MatLauncher docs/MANAGED-APPS.md, LauncherLink) -->`,
        `<Border x:Name="LauncherManagedCard" Theme="{StaticResource MatCard}" MaxWidth="560" HorizontalAlignment="Left" Margin="0,0,0,14" IsVisible="False">`,
        `  <StackPanel Spacing="10">`,
        `    <TextBlock FontWeight="SemiBold" Text="${t('Updates kommen über den MatLauncher', 'Updates come through MatLauncher')}" />`,
        `    <TextBlock TextWrapping="Wrap" Theme="{StaticResource MatText.Muted}"`,
        `               Text="${t('Der MatLauncher hat diese App installiert und hält sie aktuell. Er spielt ein Update ein, sobald die App geschlossen ist.', 'MatLauncher installed this app and keeps it up to date. It installs an update as soon as the app is closed.')}" />`,
        `    <Button x:Name="ShowInLauncherButton" Click="OnShowInLauncherClick" HorizontalAlignment="Left">`,
        `      <controls:IconLabel Icon="external" Text="${t('Im MatLauncher öffnen', 'Open in MatLauncher')}" />`,
        `    </Button>`,
        `  </StackPanel>`,
        `</Border>`,
      ].map((line) => indent + line).join('\n').trimStart();
      xaml.text = at[0] + card + '\n' + indent + BAR + at[1];
      write(page, xaml);
      report.push(`${path.basename(path.dirname(path.dirname(page)))}: card on the Updates tab`);
    }

    if (!code.text.includes('LauncherManagedCard.IsVisible')) {
      const enable = ENABLES.find((line) => code.text.split(line).length === 2);
      if (!enable) { problem(`${page}.cs: none of the usual lines that set the update controls`); continue; }
      const indent = code.text.slice(0, code.text.indexOf(enable)).match(/[ \t]*$/)[0];
      code.text = code.text.replace(enable, `${enable}\n${indent}LauncherManagedCard.IsVisible = LauncherLink.IsManaged;`);
    }

    if (!code.text.includes('OnShowInLauncherClick')) {
      const at = code.text.indexOf(RELEASE_CLICK);
      if (at < 0) { problem(`${page}.cs: no ${RELEASE_CLICK}`); continue; }
      const lineStart = code.text.lastIndexOf('\n', at) + 1;
      const indent = code.text.slice(lineStart, at).match(/^[ \t]*/)[0];
      code.text = code.text.slice(0, lineStart)
        + `${indent}/// <summary>An app MatLauncher keeps up to date: its page in the launcher (MatLauncher docs/MANAGED-APPS.md).</summary>\n`
        + `${indent}private void OnShowInLauncherClick(object? sender, RoutedEventArgs e) => LauncherLink.ShowInLauncher();\n\n`
        + code.text.slice(lineStart);
    }

    write(page + '.cs', code);
  }

  console.log(`${path.basename(repo)}:\n  ${report.join('\n  ') || 'nothing to do'}`);
}

process.exitCode = failed ? 1 : 0;
