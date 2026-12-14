// REQ-017 AC11: a release tag gives the installers its version. Run with `npm test`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { releaseVersion } from '../scripts/release-version.mjs';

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
