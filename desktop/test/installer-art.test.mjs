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

function macro(hooks, name) {
  return new RegExp(`!macro ${name}\\n([\\s\\S]*?)!macroend`).exec(hooks)?.[1] ?? '';
}

// The earlier backend's folder is moved aside, not emptied, before the new files are written, and
// removed only once they all are; an install that fails puts it back (ADR-f6rb).
test('hooks_WhenInstalling_ShouldKeepTheEarlierBackendUntilTheNewOneIsWritten', () => {
  const hooks = readFileSync(join(tauri, nsis.installerHooks), 'utf8');
  const pre = macro(hooks, 'NSIS_HOOK_PREINSTALL');
  assert.match(pre, /RMDir \/r "\$INSTDIR\\backend\.old"\n[\s\S]*Rename "\$INSTDIR\\backend" "\$INSTDIR\\backend\.old"/);
  assert.ok(pre.indexOf('CheckIfAppIsRunning') < pre.indexOf('Rename'), 'the backend is closed before its folder moves');
  assert.match(macro(hooks, 'NSIS_HOOK_POSTINSTALL'), /RMDir \/r "\$INSTDIR\\backend\.old"/);
  const failed = /Function \.onInstFailed\n([\s\S]*?)FunctionEnd/.exec(hooks)?.[1] ?? '';
  assert.match(failed, /\$FactoryBackendMoved = 1[\s\S]*Rename "\$INSTDIR\\backend\.old" "\$INSTDIR\\backend"/);
  assert.match(macro(hooks, 'NSIS_HOOK_PREUNINSTALL'), /RMDir \/r "\$INSTDIR\\backend\.old"/);
});

// "Delete the application data" removes the factory's own folder (StateDirectory.cs, paths.rs), not in an update.
test('hooks_WhenUninstallingWithTheAppData_ShouldRemoveTheFactorysFolder', () => {
  const hooks = readFileSync(join(tauri, nsis.installerHooks), 'utf8');
  const state = readFileSync(join(tauri, '..', '..', 'src', 'Factory.Web', 'Hosting', 'Desktop', 'StateDirectory.cs'), 'utf8');
  const folder = /SpecialFolder\.LocalApplicationData\), "([^"]+)"\)/.exec(state)?.[1];
  assert.equal(folder, 'SoftwareFactory');
  const post = macro(hooks, 'NSIS_HOOK_POSTUNINSTALL');
  assert.match(post, /\$DeleteAppDataCheckboxState = 1\n\s*\$\{AndIf\} \$UpdateMode <> 1/);
  assert.match(post, new RegExp(`RMDir /r "\\$LOCALAPPDATA\\\\${folder}"`));
});

// Without the reinstall page, an older setup run by hand asks before it replaces a newer version.
test('template_WhenAnOlderSetupRunsByHand_ShouldAskBeforeReplacingANewerVersion', () => {
  const template = readFileSync(join(tauri, nsis.template), 'utf8');
  const init = /Function \.onInit\n([\s\S]*?)FunctionEnd/.exec(template)?.[1] ?? '';
  assert.match(init, /\$\{IfNot\} \$\{Silent\}\n\s*\$\{AndIf\} \$PassiveMode <> 1\n\s*\$\{AndIf\} \$UpdateMode <> 1/);
  assert.match(init, /MessageBox MB_YESNO\|MB_ICONEXCLAMATION\|MB_DEFBUTTON2 .* IDYES factory_downgrade_confirmed\n\s*Abort\n/);
});
