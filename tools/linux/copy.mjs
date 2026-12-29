// Copies the shared Linux parts of this folder into apps (docs/LINUX.md):
//   node tools/linux/copy.mjs ../ThixClip ../MatPaperDesktop …     renews the copies an app already has, "." is MatLauncher itself
//   node tools/linux/copy.mjs --check ../ThixClip …                only says what differs (exit code 1)
// A new app gets its files by hand once: the scripts and the classes it needs, with its own namespace and the first line as it is.
import { existsSync, readFileSync, readdirSync, writeFileSync } from 'node:fs';
import { basename, dirname, join, relative, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const kit = dirname(fileURLToPath(import.meta.url));
const isCheck = process.argv.includes('--check');
const apps = process.argv.slice(2).filter(argument => !argument.startsWith('--')).map(folder => resolve(folder));
const scripts = { 'linux-install.sh': 'install.sh', 'package-linux.sh': 'package-linux.sh', 'smoke-linux.sh': 'smoke-linux.sh', 'ci-retry.sh': 'ci-retry.sh' };
const skipped = new Set(['bin', 'obj', '.git', 'node_modules', 'external', 'MatDesktop']);

if (apps.length === 0) {
  console.error('node tools/linux/copy.mjs [--check] <folder of an app> …');
  process.exit(2);
}

const lines = text => text.replace(/\r\n/g, '\n');
const classes = folder => readdirSync(folder, { withFileTypes: true }).flatMap(entry =>
  entry.isDirectory()
    ? skipped.has(entry.name) ? [] : classes(join(folder, entry.name))
    : /^Linux(App|Shares|WebView|Disks|Desk|Shortcut|Clipboard|Files)\.cs$/.test(entry.name) ? [join(folder, entry.name)] : []);

let different = 0;
for (const app of apps) {
  const wanted = [];
  for (const file of existsSync(join(app, 'src')) ? classes(join(app, 'src')) : []) {
    const old = readFileSync(file, 'utf8');
    if (!old.split('\n', 1)[0].includes('a copy from MatLauncher tools/linux/')) continue; // a class of the app's own
    const text = lines(readFileSync(join(kit, basename(file)), 'utf8')).replace('namespace MatLauncher.AppSide;', old.match(/^namespace [\w.]+;/m)[0]);
    wanted.push([file, old, old.includes('\r\n') ? text.replace(/\n/g, '\r\n') : text]);
  }

  for (const [name, source] of Object.entries(scripts)) {
    const file = join(app, 'scripts', name);
    if (existsSync(file)) wanted.push([file, readFileSync(file, 'utf8'), lines(readFileSync(join(kit, source), 'utf8'))]);
  }

  if (wanted.length === 0) console.log(`${basename(app)}: no copies here`);
  for (const [file, old, text] of wanted.filter(([, before, after]) => lines(before) !== lines(after))) {
    different++;
    if (!isCheck) writeFileSync(file, text);
    console.log(`${basename(app)}: ${relative(app, file).replaceAll('\\', '/')} ${isCheck ? 'differs' : 'renewed'}`);
  }
}

console.log(different === 0 ? 'every copy is up to date' : `${different} ${isCheck ? 'differ' : 'renewed'}`);
process.exit(isCheck && different > 0 ? 1 : 0);
