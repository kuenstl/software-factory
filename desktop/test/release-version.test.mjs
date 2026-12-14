// REQ-017 AC11, AC12: a release tag gives the installers its version and the updater's settings.
// Run with `npm test`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { releaseConfig, releaseVersion, updateEndpoint } from '../scripts/release-version.mjs';

test('releaseVersion_WhenTagIsVAndThreeNumbers_ShouldGiveTheNumbers', () => {
  for (const [tag, version] of [
    ['v0.1.0', '0.1.0'],
    ['v1.2.3', '1.2.3'],
    ['v10.20.30', '10.20.30'],
    [' v2.0.0\n', '2.0.0'],
  ]) {
    assert.equal(releaseVersion(tag), version, tag);
  }
});

test('releaseVersion_WhenTagIsNoReleaseTag_ShouldThrowWithTheReason', () => {
  for (const tag of ['', undefined, '1.2.3', 'v1.2', 'v1.2.3.4', 'v01.2.3', 'v1.2.3-beta.1', 'release-1.2.3', 'main']) {
    assert.throws(() => releaseVersion(tag), /is not a release tag/, String(tag));
  }
});

test('releaseConfig_WhenTheKeyAndRepositoryAreSet_ShouldSignTheInstallersAndPointTheUpdaterAtTheLatestRelease', () => {
  assert.deepEqual(releaseConfig('v1.2.3', { pubkey: ' RWQkey\n', repository: 'acme/factory' }), {
    version: '1.2.3',
    bundle: { createUpdaterArtifacts: true },
    plugins: {
      updater: {
        pubkey: 'RWQkey',
        endpoints: ['https://github.com/acme/factory/releases/latest/download/latest.json'],
        windows: { installMode: 'passive' },
      },
    },
  });
});

test('releaseConfig_WhenTheKeyIsMissing_ShouldThrowWithWhatToSet', () => {
  for (const pubkey of [undefined, '', '  ']) {
    assert.throws(() => releaseConfig('v1.2.3', { pubkey, repository: 'acme/factory' }), /TAURI_UPDATER_PUBKEY/);
  }
});

test('updateEndpoint_WhenNoRepository_ShouldThrow', () => {
  for (const repository of [undefined, '', 'factory', 'https://github.com/acme/factory', 'a/b/c']) {
    assert.throws(() => updateEndpoint(repository), /is not a GitHub repository/, String(repository));
  }
});
