// REQ-017 AC13: the release's update manifest, which the installed app reads. Run with `npm test`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { assetName, updateManifest, updaterTarget } from '../scripts/update-manifest.mjs';

const files = {
  'Software.Factory_0.3.0_x64-setup.exe': '',
  'Software.Factory_0.3.0_x64-setup.exe.sig': 'c2lnLXdpbmRvd3M=\n',
  'Software.Factory_0.3.0_amd64.AppImage': '',
  'Software.Factory_0.3.0_amd64.AppImage.sig': 'c2lnLWFwcGltYWdl',
  'Software.Factory_0.3.0_amd64.deb': '',
  'Software.Factory_0.3.0_amd64.deb.sig': 'c2lnLWRlYg==',
};

test('assetName_WhenTheNameHasSpaces_ShouldGiveDotsAsGitHubDoes', () => {
  assert.equal(assetName('Software Factory_0.3.0_x64-setup.exe'), 'Software.Factory_0.3.0_x64-setup.exe');
  assert.equal(assetName('Software.Factory_0.3.0_amd64.deb'), 'Software.Factory_0.3.0_amd64.deb');
});

test('updaterTarget_WhenAnInstaller_ShouldGiveTheTargetTheUpdaterLooksFor', () => {
  assert.equal(updaterTarget('Software.Factory_0.3.0_x64-setup.exe'), 'windows-x86_64-nsis');
  assert.equal(updaterTarget('Software.Factory_0.3.0_amd64.AppImage'), 'linux-x86_64-appimage');
  assert.equal(updaterTarget('Software.Factory_0.3.0_amd64.deb'), 'linux-x86_64-deb');
  for (const other of ['Software.Factory_0.3.0_x64-setup.exe.sig', 'latest.json', 'notes.md']) {
    assert.equal(updaterTarget(other), null, other);
  }
});

test('updateManifest_WhenEveryInstallerIsSigned_ShouldListEachTargetWithItsAddressAndSignature', () => {
  const manifest = updateManifest({ tag: 'v0.3.0', repository: 'acme/factory', files, notes: 'Faster runs', date: '2026-12-14T10:00:00.000Z' });
  assert.deepEqual(manifest, {
    version: '0.3.0',
    notes: 'Faster runs',
    pub_date: '2026-12-14T10:00:00.000Z',
    platforms: {
      'linux-x86_64-appimage': {
        signature: 'c2lnLWFwcGltYWdl',
        url: 'https://github.com/acme/factory/releases/download/v0.3.0/Software.Factory_0.3.0_amd64.AppImage',
      },
      'linux-x86_64-deb': {
        signature: 'c2lnLWRlYg==',
        url: 'https://github.com/acme/factory/releases/download/v0.3.0/Software.Factory_0.3.0_amd64.deb',
      },
      'windows-x86_64-nsis': {
        signature: 'c2lnLXdpbmRvd3M=',
        url: 'https://github.com/acme/factory/releases/download/v0.3.0/Software.Factory_0.3.0_x64-setup.exe',
      },
    },
  });
});

test('updateManifest_WhenAnInstallerHasNoSignature_ShouldThrow', () => {
  const unsigned = { ...files };
  delete unsigned['Software.Factory_0.3.0_amd64.deb.sig'];
  assert.throws(() => updateManifest({ tag: 'v0.3.0', repository: 'acme/factory', files: unsigned }), /has no signature/);
});

test('updateManifest_WhenNoInstallersOrNoReleaseTag_ShouldThrow', () => {
  assert.throws(() => updateManifest({ tag: 'v0.3.0', repository: 'acme/factory', files: { 'notes.md': '' } }), /No installers/);
  assert.throws(() => updateManifest({ tag: 'main', repository: 'acme/factory', files }), /is not a release tag/);
});
