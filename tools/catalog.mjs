// The catalog of the store: docs/catalog.json is the one source of the apps – the launcher reads it live from the main branch (and
// carries a copy for the first start without a connection), the website thixapps.de reads the same file. A new app, another text, another
// order: edit the file, run this, commit, push to main. No release of MatLauncher is needed (docs/CATALOG.md).
//
//   node tools/catalog.mjs            fills in what follows from the rest (addresses, logo checksum, features, time) and sorts the apps
//   node tools/catalog.mjs --check    changes nothing; fails when something is missing or not filled in (CI)
//
// Both ask GitHub for the pictures: one that is gone is a problem, "dark" is only there when the app's repository has the dark picture.
import { createHash } from 'node:crypto';
import { execFileSync } from 'node:child_process';
import { existsSync, readFileSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = join(dirname(fileURLToPath(import.meta.url)), '..');
const file = join(root, 'docs', 'catalog.json');
const logos = 'src/MatLauncher/Assets/apps';
const launcher = 'Real-TTX/MatLauncher';
const check = process.argv.includes('--check');

const features = {
  cloud: { name: 'Cloud', description: 'Synchronisiert über MatCloud auf allen Geräten' },
  mcp: { name: 'MCP', description: 'KI-Assistenten können die App über das Model Context Protocol nutzen' },
};
const order = ['id', 'shortName', 'name', 'tagline', 'description', 'category', 'relevance', 'keywords', 'accent', 'added', 'retired', 'symbol',
  'repository', 'manifest', 'icon', 'iconSha256', 'project', 'windows', 'mac', 'linux', 'leaveAloneWhileRunning', 'worksInTray', 'trayArgument', 'cloud', 'cloudApp', 'features', 'screenshots'];

const text = readFileSync(file, 'utf8').replace(/\r\n/g, '\n');
const catalog = JSON.parse(text);
const problems = [];
const problem = (app, message) => problems.push(`${app}: ${message}`);

// which pictures there are (HEAD, all at the same time; GitHub answers 404 for one that is gone)
const darkOf = (url) => url.replace(/-light\.png$/, '-dark.png');
const pictures = new Map(catalog.apps.flatMap((app) => app.screenshots ?? []).flatMap((picture) => [picture.url, darkOf(picture.url)]).map((url) => [url, false]));
await Promise.all([...pictures.keys()].map(async (url) => {
  let answer;
  for (let attempt = 0; attempt < 3 && !(answer?.ok || answer?.status === 404); attempt++) {
    answer = await fetch(url, { method: 'HEAD', signal: AbortSignal.timeout(15000) }).catch((error) => ({ status: error.message }));
  }

  if (!answer.ok && answer.status !== 404) {
    console.error(`GitHub does not say whether ${url} exists: ${answer.status}`);
    process.exit(1);
  }

  pictures.set(url, answer.ok);
}));

const categories = new Set(catalog.categories.map((category) => category.id));
const ids = new Set(catalog.apps.map((app) => app.id));
for (const app of catalog.apps) {
  const logo = join(root, logos, `${app.id}.png`);
  if (existsSync(logo)) {
    app.iconSha256 = createHash('sha256').update(readFileSync(logo)).digest('hex');
  } else {
    problem(app.id, `the logo ${logos}/${app.id}.png is missing (a square PNG, 256 x 256)`);
  }

  app.icon = `https://raw.githubusercontent.com/${launcher}/main/${logos}/${app.id}.png`;
  app.manifest ??= `https://github.com/${app.repository}/releases/download/release-channel/${app.id}-update.json`;
  app.project = `https://github.com/${app.repository}`;
  app.added ??= new Date().toISOString().slice(0, 10);
  app.relevance ??= 'normal';
  app.cloud = Boolean(app.cloudApp);
  const own = new Set((app.features ?? []).map((feature) => feature.id).filter((id) => id !== 'cloud'));
  app.features = Object.keys(features).filter((id) => (id === 'cloud' ? app.cloud : own.has(id))).map((id) => ({ id, ...features[id] }));
  for (const picture of app.screenshots ?? []) {
    const dark = darkOf(picture.url);
    if (!pictures.get(picture.url)) problem(app.id, `the picture ${picture.url} does not exist`);
    if (dark !== picture.url && pictures.get(dark)) {
      picture.dark = dark;
    } else {
      delete picture.dark;
    }
  }

  if (!categories.has(app.category)) problem(app.id, `"category" is none of ${[...categories].join(', ')}`);
  if (!['top', 'normal', 'special'].includes(app.relevance)) problem(app.id, '"relevance" is top, normal or special');
  if (!app.keywords?.length) problem(app.id, '"keywords" is empty: the words people search it by');
  if (!/^#[0-9a-f]{6}$/.test(app.accent ?? '')) problem(app.id, '"accent" is the main colour of its logo, #rrggbb in lower case');
  for (const key of Object.keys(app)) if (!order.includes(key)) problem(app.id, `"${key}" is unknown`);
}

for (const [kind, entries] of [['collections', catalog.collections.flatMap((each) => each.apps)], ['spotlights', catalog.spotlights.map((each) => each.app)]]) {
  for (const id of entries) if (!ids.has(id)) problem(kind, `the app ${id} does not exist`);
}

catalog.apps = catalog.apps
  .map((app) => Object.fromEntries(order.filter((key) => app[key] !== undefined).map((key) => [key, app[key]])))
  .sort((a, b) => a.name.toLowerCase() < b.name.toLowerCase() ? -1 : 1);

// the time of the catalog: a launcher takes the newer one of the file on GitHub and the copy it carries, so a change needs a new time
const untimed = (each) => JSON.stringify({ ...each, updatedAt: '' });
let before = null;
try {
  before = JSON.parse(execFileSync('git', ['show', 'HEAD:docs/catalog.json'], { cwd: root, encoding: 'utf8', maxBuffer: 1 << 26, stdio: ['ignore', 'pipe', 'ignore'] }));
} catch {
  // no git or a new file: the time below
}

if (!catalog.updatedAt || (before?.updatedAt === catalog.updatedAt && untimed(before) !== untimed(catalog))) {
  catalog.updatedAt = new Date().toISOString().replace(/\.\d+Z$/, 'Z');
}

const result = JSON.stringify(catalog, null, 2) + '\n';
if (check && result !== text) problem('docs/catalog.json', 'not filled in: run node tools/catalog.mjs');
if (problems.length) {
  console.error(problems.join('\n'));
  process.exit(1);
}

if (!check && result !== text) writeFileSync(file, result);
console.log(`${catalog.apps.length} apps, ${catalog.categories.length} categories, as of ${catalog.updatedAt}${check ? '' : result === text ? ' (unchanged)' : ' (written)'}`);
