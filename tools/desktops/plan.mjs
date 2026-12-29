// plan.mjs: the jobs of .github/workflows/verify-desktops.yml, one line for $GITHUB_OUTPUT. Every app of the catalog with a Linux package and the launcher itself, or
// the programs named in APPS (separated by spaces), eight per job, on each desktop of DESKTOPS at each scale of SCALES; all of them in one job per image of DISTRIBUTIONS.
// An app is "<program>=<repository>".
import { readFileSync } from 'node:fs';

const words = name => (process.env[name] ?? '').split(/[\s,]+/).filter(Boolean);
const program = app => app.split('=')[0].toLowerCase();

const catalog = JSON.parse(readFileSync(new URL('../../docs/catalog.json', import.meta.url), 'utf8'));
const all = ['MatLauncher=Real-TTX/MatLauncher', ...catalog.apps.filter(app => app.linux && !app.retired).map(app => `${app.linux.executable}=${app.repository}`)];
const named = words('APPS').map(name => name.toLowerCase());
const unknown = named.filter(name => !all.some(app => program(app) === name));
if (unknown.length) {
  console.error(`No app of the catalog has a Linux package of this name: ${unknown.join(', ')}`);
  process.exit(1);
}

const chosen = named.length ? all.filter(app => named.includes(program(app))) : all;
const jobs = [];
for (const scale of words('SCALES')) {
  for (const desktop of words('DESKTOPS').filter(name => name !== 'none')) {
    for (let start = 0; start < chosen.length; start += 8) {
      jobs.push({ desktop, scale, part: start / 8 + 1, apps: chosen.slice(start, start + 8).join(' ') });
    }
  }
}

console.log(`jobs=${JSON.stringify(jobs)}`);
console.log(`distributions=${JSON.stringify(words('DISTRIBUTIONS').map(image => ({ image, apps: chosen.join(' ') })))}`);
