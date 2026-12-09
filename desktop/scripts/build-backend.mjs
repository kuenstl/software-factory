// Publishes the backend for the desktop app (REQ-017 AC1, ADR-0038): one self-contained file as
// Tauri's sidecar, src-tauri/binaries/factory-backend-<target triple>[.exe], and its files as
// resources in src-tauri/resources/backend (appsettings.json, wwwroot/ui, factory, demo-repo).
// Usage: node scripts/build-backend.mjs [--target <rust target triple>]
import { execFileSync } from 'node:child_process';
import { chmodSync, cpSync, existsSync, mkdirSync, rmSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const desktop = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const repository = resolve(desktop, '..');
const tauri = join(desktop, 'src-tauri');

const runtimes = {
  'x86_64-pc-windows-msvc': 'win-x64',
  'aarch64-pc-windows-msvc': 'win-arm64',
  'x86_64-unknown-linux-gnu': 'linux-x64',
  'aarch64-unknown-linux-gnu': 'linux-arm64',
  'x86_64-apple-darwin': 'osx-x64',
  'aarch64-apple-darwin': 'osx-arm64',
};

const targetFlag = process.argv.indexOf('--target');
const triple =
  targetFlag > 0
    ? process.argv[targetFlag + 1]
    : /^host: (\S+)$/m.exec(execFileSync('rustc', ['-vV'], { encoding: 'utf8' }))[1];
const runtime = runtimes[triple];
if (!runtime) {
  throw new Error(`No .NET runtime identifier for the target ${triple}.`);
}
const windows = runtime.startsWith('win');

const published = join(tauri, 'target', 'backend-publish', runtime);
rmSync(published, { recursive: true, force: true });
execFileSync(
  'dotnet',
  [
    'publish', join(repository, 'src', 'Factory.Web'),
    '-c', 'Release', '-r', runtime, '--self-contained',
    '-p:PublishSingleFile=true', '-p:IncludeNativeLibrariesForSelfExtract=true', '-p:BuildUi=true',
    '-o', published,
  ],
  { stdio: 'inherit' },
);

const binaries = join(tauri, 'binaries');
mkdirSync(binaries, { recursive: true });
const suffix = windows ? '.exe' : '';
const sidecar = join(binaries, `factory-backend-${triple}${suffix}`);
cpSync(join(published, `Factory.Web${suffix}`), sidecar);
if (!windows) {
  chmodSync(sidecar, 0o755);
}

const resources = join(tauri, 'resources', 'backend');
rmSync(resources, { recursive: true, force: true });
mkdirSync(resources, { recursive: true });
cpSync(join(published, 'appsettings.json'), join(resources, 'appsettings.json'));
const ui = join(published, 'wwwroot', 'ui');
if (!existsSync(join(ui, 'index.html'))) {
  throw new Error(`The published backend has no web UI in ${ui}.`);
}
cpSync(ui, join(resources, 'wwwroot', 'ui'), { recursive: true });
cpSync(join(repository, 'factory'), join(resources, 'factory'), { recursive: true });
const skipped = /[\\/](bin|obj|\.git)([\\/]|$)/;
cpSync(join(repository, 'samples', 'demo-repo'), join(resources, 'demo-repo'), {
  recursive: true,
  filter: (source) => !skipped.test(source.slice(repository.length)),
});
console.log(`Sidecar ${sidecar}\nResources ${resources}`);
