#!/usr/bin/env node
// The update manifest of a release (REQ-017 AC12, ADR-42kt): `latest.json`, which the installed
// app reads from the repository's latest release to learn of a new version.
//
//   node scripts/update-manifest.mjs <installers folder> <tag> <owner/repo> [notes file] > latest.json
//
// The release job runs it on the installers the desktop job built and signed. It first gives
// every installer and signature the name GitHub gives an asset (a space becomes a dot), so the
// names it writes are the names the release serves, then lists, per updater target, the
// installer's download address and the signature (`<installer>.sig`, the minisign signature the
// Tauri CLI wrote with TAURI_SIGNING_PRIVATE_KEY). An installer without its signature fails:
// the app would refuse it. The notes, the release's own text, are what the app's update window shows.
import { readdirSync, readFileSync, renameSync, statSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { releaseVersion } from './release-version.mjs';

/** The name GitHub gives an uploaded file: spaces become dots. */
export function assetName(name) {
  return name.replaceAll(' ', '.');
}

/**
 * The updater target each installer serves, as tauri-plugin-updater looks it up
 * (`{os}-{arch}-{installer}`): the NSIS setup on Windows, the AppImage and the .deb on Linux.
 */
export function updaterTarget(name) {
  if (/_x64-setup\.exe$/.test(name)) return 'windows-x86_64-nsis';
  if (/_amd64\.AppImage$/.test(name)) return 'linux-x86_64-appimage';
  if (/_amd64\.deb$/.test(name)) return 'linux-x86_64-deb';
  return null;
}

/**
 * The manifest from the release's files: `files` maps a file name to its contents (only the
 * signatures are read). Every installer needs its `.sig`, and at least one installer is needed.
 */
export function updateManifest({ tag, repository, files, notes, date }) {
  const version = releaseVersion(tag);
  const platforms = {};
  for (const name of Object.keys(files).sort((a, b) => a.localeCompare(b))) {
    const target = updaterTarget(name);
    if (!target) continue;
    const signature = files[`${name}.sig`];
    if (signature === undefined) {
      throw new Error(`${name} has no signature (${name}.sig): was TAURI_SIGNING_PRIVATE_KEY set for the build?`);
    }
    platforms[target] = {
      signature: String(signature).trim(),
      url: `https://github.com/${repository}/releases/download/${tag}/${encodeURIComponent(name)}`,
    };
  }
  if (Object.keys(platforms).length === 0) {
    throw new Error('No installers for the update manifest');
  }
  return { version, notes: notes ?? `Software Factory ${version}`, pub_date: date ?? new Date().toISOString(), platforms };
}

/** Every file under `folder`, renamed in place to its asset name. */
function renameToAssetNames(folder) {
  const files = {};
  const walk = (dir) => {
    for (const entry of readdirSync(dir)) {
      const full = path.join(dir, entry);
      if (statSync(full).isDirectory()) {
        walk(full);
        continue;
      }
      const renamed = path.join(dir, assetName(entry));
      if (renamed !== full) renameSync(full, renamed);
      files[assetName(entry)] = renamed;
    }
  };
  walk(folder);
  return files;
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  try {
    const [folder, tag, repository, notesFile] = process.argv.slice(2);
    const notes = notesFile ? readFileSync(notesFile, 'utf8') : undefined;
    const paths = renameToAssetNames(folder);
    const files = Object.fromEntries(
      Object.entries(paths).map(([name, full]) => [name, name.endsWith('.sig') ? readFileSync(full, 'utf8') : '']),
    );
    console.log(JSON.stringify(updateManifest({ tag, repository, files, notes }), null, 2));
  } catch (error) {
    console.error(error.message);
    process.exit(1);
  }
}
