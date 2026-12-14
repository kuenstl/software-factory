// REQ-017 AC13: the update window shows the release notes' Markdown, never as HTML. Run with `npm test`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import '../dist/release-notes.js';

const read = globalThis.readReleaseNotes;

test('readReleaseNotes_WhenGitHubGeneratedNotes_ShouldGiveHeadingListAndShortLinks', () => {
  const notes = [
    "<!-- Release notes generated using configuration in .github/release.yml -->",
    '',
    "## What's Changed",
    '* Update the desktop app by @kuenstl in https://github.com/kuenstl/software-factory/pull/177',
    '* Add a theme switch by @kuenstl in https://github.com/kuenstl/software-factory/pull/175',
    '',
    '',
    '**Full Changelog**: https://github.com/kuenstl/software-factory/compare/v0.2.1...v0.3.0',
  ].join('\r\n');
  assert.deepEqual(read(notes), [
    { heading: true, level: 2, parts: [{ text: "What's Changed" }] },
    {
      list: [
        [{ text: 'Update the desktop app by @kuenstl in ' }, { link: '#177', href: 'https://github.com/kuenstl/software-factory/pull/177' }],
        [{ text: 'Add a theme switch by @kuenstl in ' }, { link: '#175', href: 'https://github.com/kuenstl/software-factory/pull/175' }],
      ],
    },
    {
      paragraph: [
        { bold: 'Full Changelog' },
        { text: ': ' },
        { link: 'v0.2.1...v0.3.0', href: 'https://github.com/kuenstl/software-factory/compare/v0.2.1...v0.3.0' },
      ],
    },
  ]);
});

test('readReleaseNotes_WhenInlineCodeLinksAndWrappedLines_ShouldReadThem', () => {
  assert.deepEqual(read('Run `npm ci` first,\nsee [the guide](https://example.com/guide).'), [
    {
      paragraph: [
        { text: 'Run ' },
        { code: 'npm ci' },
        { text: ' first,' },
        { text: ' ' },
        { text: 'see ' },
        { link: 'the guide', href: 'https://example.com/guide' },
        { text: '.' },
      ],
    },
  ]);
});

test('readReleaseNotes_WhenHtmlOrAnUnsafeLink_ShouldKeepItAsText', () => {
  assert.deepEqual(read('<img src=x onerror=alert(1)> [click](javascript:alert(1))'), [
    { paragraph: [{ text: '<img src=x onerror=alert(1)> ' }, { text: 'click' }, { text: ')' }] },
  ]);
  assert.deepEqual(read('[plain](http://example.com)'), [{ paragraph: [{ text: 'plain' }] }]);
});

test('readReleaseNotes_WhenEmptyOrDeepHeadings_ShouldGiveNothingOrLevelThree', () => {
  assert.deepEqual(read(''), []);
  assert.deepEqual(read(undefined), []);
  assert.deepEqual(read('#### Deep'), [{ heading: true, level: 3, parts: [{ text: 'Deep' }] }]);
});

test('readReleaseNotes_WhenAUrlEndsASentence_ShouldLeaveThePunctuationOut', () => {
  assert.deepEqual(read('See https://example.com/a.'), [
    { paragraph: [{ text: 'See ' }, { link: 'https://example.com/a', href: 'https://example.com/a' }, { text: '.' }] },
  ]);
});

test('readReleaseNotes_WhenRemovingACommentJoinsAnother_ShouldDropThatToo', () => {
  assert.deepEqual(read('<!<!-- x -->-- hidden -->Shown'), [{ paragraph: [{ text: 'Shown' }] }]);
});
