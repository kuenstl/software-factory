// REQ-017 AC1: the Windows installer's look. tauri.conf.json names the icon, the bitmaps, the hooks
// and the template (ADR-4dkg); makensis accepts only uncompressed BMP files, and MUI2 shows them at these sizes.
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
  for (const key of ['installerIcon', 'sidebarImage', 'headerImage', 'installerHooks', 'template']) {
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

// The template is Tauri's with the pages cut to welcome, files and finish; the hooks define what it
// calls. makensis compiles both in CI's desktop job on Windows (and was run under Wine, ADR-4dkg).
test('template_WhenRead_ShouldHaveNoFolderStartMenuOrReinstallPageAndCallTheHooks', () => {
  const template = readFileSync(join(tauri, nsis.template), 'utf8');
  const hooks = readFileSync(join(tauri, nsis.installerHooks), 'utf8');
  assert.doesNotMatch(template, /^!insertmacro MUI_PAGE_DIRECTORY/m);
  assert.doesNotMatch(template, /^Page custom PageReinstall/m);
  assert.doesNotMatch(template, /^!define MUI_FINISHPAGE_NOAUTOCLOSE/m);
  assert.match(template, /!define MUI_PAGE_CUSTOMFUNCTION_PRE Skip\n!insertmacro MUI_PAGE_STARTMENU/);
  for (const name of ['FactoryWelcomeShow', 'FactoryInstFilesShow', 'FactoryFinishShow', 'un.FactoryConfirmShow', 'un.FactoryInstFilesShow']) {
    assert.match(template, new RegExp(`MUI_PAGE_CUSTOMFUNCTION_SHOW ${name.replace('.', '\\.')}\\n`), name);
  }
  for (const macro of ['FACTORY_WELCOME_TEXTS', 'FACTORY_WELCOME_FUNCTIONS', 'FACTORY_FINISH_TEXTS', 'FACTORY_FINISH_FUNCTIONS']) {
    assert.match(template, new RegExp(`!insertmacro ${macro}\\n`), macro);
    assert.match(hooks, new RegExp(`!macro ${macro}\\n`), macro);
  }
});

// The backend runs detached and holds its files; the installer closes it before replacing them.
test('hooks_WhenInstallingOrUninstalling_ShouldCloseTheAppAndTheBackendFirst', () => {
  const hooks = readFileSync(join(tauri, nsis.installerHooks), 'utf8');
  for (const hook of ['NSIS_HOOK_PREINSTALL', 'NSIS_HOOK_PREUNINSTALL']) {
    const body = new RegExp(`!macro ${hook}\\n([\\s\\S]*?)!macroend`).exec(hooks)?.[1] ?? '';
    assert.match(body, /CheckIfAppIsRunning "\$INSTDIR\\\$\{MAINBINARYNAME\}\.exe"/, hook);
    assert.match(body, /CheckIfAppIsRunning "\$INSTDIR\\factory-backend\.exe"/, hook);
  }
});
