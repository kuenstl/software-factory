#!/usr/bin/env node
// The configuration a release tag gives the installers (REQ-017 AC11, AC12; ADR-w4gg, ADR-42kt).
//
//   TAURI_UPDATER_PUBKEY=<public key> GITHUB_REPOSITORY=owner/repo \
//     node scripts/release-version.mjs v1.2.3 [file]
//
// Prints the version (`1.2.3`) and, with a file, writes the configuration `tauri build --config
// <file>` merges over tauri.conf.json: the tag's version, and the updater's settings, so that the
// release signs its installers (`createUpdaterArtifacts`) and the installed app asks the
// repository's latest release for updates with that public key. A tag that is not `v` and three
// numbers fails; so does a release without the public key or the repository, as its apps could
// never update.
import { writeFileSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

/** The version of a release tag: `v1.2.3` gives `1.2.3`; anything else throws with the reason. */
export function releaseVersion(tag) {
  const match = /^v(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)$/.exec(String(tag ?? '').trim());
  if (!match) {
    throw new Error(`"${tag}" is not a release tag: use v and three numbers, such as v1.2.3`);
  }
  return `${match[1]}.${match[2]}.${match[3]}`;
}

/** Where the installed app asks for updates: the manifest of the repository's latest release. */
export function updateEndpoint(repository) {
  if (!/^[\w.-]+\/[\w.-]+$/.test(String(repository ?? ''))) {
    throw new Error(`"${repository}" is not a GitHub repository (owner/name); set GITHUB_REPOSITORY`);
  }
  return `https://github.com/${repository}/releases/latest/download/latest.json`;
}

/**
 * The configuration of a release build: its version, signed installers, and the updater with its
 * public key and endpoint. Windows installs an update with a progress window only ("passive").
 */
export function releaseConfig(tag, { pubkey, repository } = {}) {
  const version = releaseVersion(tag);
  const key = String(pubkey ?? '').trim();
  if (!key) {
    throw new Error(
      'No updater public key: set the repository variable TAURI_UPDATER_PUBKEY and the secret ' +
        'TAURI_SIGNING_PRIVATE_KEY (docs/desktop-and-server.md, "Updates")',
    );
  }
  return {
    version,
    bundle: { createUpdaterArtifacts: true },
    plugins: {
      updater: {
        pubkey: key,
        endpoints: [updateEndpoint(repository)],
        windows: { installMode: 'passive' },
      },
    },
  };
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  try {
    const version = releaseVersion(process.argv[2]);
    if (process.argv[3]) {
      const config = releaseConfig(process.argv[2], {
        pubkey: process.env.TAURI_UPDATER_PUBKEY,
        repository: process.env.GITHUB_REPOSITORY,
      });
      writeFileSync(process.argv[3], `${JSON.stringify(config, null, 2)}\n`);
    }
    console.log(version);
  } catch (error) {
    console.error(error.message);
    process.exit(1);
  }
}
