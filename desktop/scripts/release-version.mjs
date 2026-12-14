#!/usr/bin/env node
// The version a release tag gives the installers (REQ-017 AC11, ADR-w4gg).
//
//   node scripts/release-version.mjs v1.2.3 [file]
//
// Prints the version (`1.2.3`) and, with a file, writes `{"version":"1.2.3"}` to it, the
// configuration `tauri build --config <file>` merges over tauri.conf.json, so the installers
// carry the tag's version. A tag that is not `v` and three numbers fails.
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

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  try {
    const version = releaseVersion(process.argv[2]);
    if (process.argv[3]) writeFileSync(process.argv[3], `${JSON.stringify({ version })}\n`);
    console.log(version);
  } catch (error) {
    console.error(error.message);
    process.exit(1);
  }
}
