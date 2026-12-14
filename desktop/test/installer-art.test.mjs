// REQ-017 AC1: the Windows installer's look. tauri.conf.json names the icon, the bitmaps and the
// hooks; makensis accepts only uncompressed BMP files, and MUI2 shows them at these sizes.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { existsSync, readFileSync } from 'node:fs';
import { join } from 'node:path';

const tauri = join(import.meta.dirname, '..', 'src-tauri');
const nsis = JSON.parse(readFileSync(join(tauri, 'tauri.conf.json'), 'utf8')).bundle.windows.nsis;

function bitmap(path) {
  const b = readFileSync(join(tauri, path));
  return { magic: b.toString('ascii', 0, 2), width: b.readInt32LE(18), height: b.readInt32LE(22), bits: b.readUInt16LE(28), compression: b.readUInt32LE(30) };
}

test('nsisConfig_WhenBuilt_ShouldNameFilesThatExist', () => {
  for (const key of ['installerIcon', 'sidebarImage', 'headerImage', 'installerHooks']) {
    assert.ok(nsis[key], `${key} is set`);
    assert.ok(existsSync(join(tauri, nsis[key])), `${nsis[key]} exists`);
  }
});

test('sidebarImage_WhenRead_ShouldBeAnUncompressed164By314Bitmap', () => {
  assert.deepEqual(bitmap(nsis.sidebarImage), { magic: 'BM', width: 164, height: 314, bits: 24, compression: 0 });
});

test('headerImage_WhenRead_ShouldBeAnUncompressed150By57Bitmap', () => {
  assert.deepEqual(bitmap(nsis.headerImage), { magic: 'BM', width: 150, height: 57, bits: 24, compression: 0 });
});
