// REQ-017 AC5.2: the wizard's address check reads what RepositoryUrl.TryParse reads
// (tests/Factory.Tests/Web/RepositoryUrlTests.cs has the same cases). Run with `npm test`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import '../dist/repository-url.js';

const parse = globalThis.parseRepositoryUrl;

test('parseRepositoryUrl_WhenGitHubDotCom_ShouldNameOwnerAndRepository', () => {
  for (const text of [
    'https://github.com/kuenstl/software-factory',
    '  https://github.com/kuenstl/software-factory.git  ',
    'https://github.com/kuenstl/software-factory/pull/12',
    'https://www.github.com/kuenstl/software-factory/',
    'git@github.com:kuenstl/software-factory.git',
  ]) {
    assert.deepEqual(parse(text), { ok: true, system: 'GitHub', owner: 'kuenstl', name: 'software-factory', server: 'https://github.com' }, text);
  }
});

test('parseRepositoryUrl_WhenAnotherHostNamesOwnerAndRepository_ShouldBeAnEnterpriseServer', () => {
  for (const [text, server] of [
    ['https://github.example.test/team/shop', 'https://github.example.test'],
    ['https://git.example.test:8443/team/shop.git', 'https://git.example.test:8443'],
    ['git@github.example.test:team/shop.git', 'https://github.example.test'],
  ]) {
    assert.deepEqual(parse(text), { ok: true, system: 'GitHub', owner: 'team', name: 'shop', server }, text);
  }
});

test('parseRepositoryUrl_WhenBitbucketDataCenter_ShouldTakeTheServerAndTheProject', () => {
  for (const [text, server] of [
    ['https://bitbucket.example.test/scm/SHOP/webshop.git', 'https://bitbucket.example.test'],
    ['https://bitbucket.example.test/projects/SHOP/repos/webshop/browse', 'https://bitbucket.example.test'],
    ['https://example.test/bitbucket/scm/SHOP/webshop.git', 'https://example.test/bitbucket'],
    ['https://example.test/bitbucket/projects/SHOP/repos/webshop/pull-requests', 'https://example.test/bitbucket'],
  ]) {
    assert.deepEqual(parse(text), { ok: true, system: 'Bitbucket', owner: 'SHOP', name: 'webshop', server }, text);
  }
});

test('parseRepositoryUrl_WhenTheOwnerOnGitHubIsCalledScm_ShouldStillBeGitHub', () => {
  const url = parse('https://github.com/scm/foo/bar');
  assert.equal(url.system, 'GitHub');
  assert.equal(url.owner, 'scm');
  assert.equal(url.name, 'foo');
});

test('parseRepositoryUrl_WhenItIsNoRepositoryAddress_ShouldSayWhy', () => {
  for (const [text, named] of [
    [null, 'Enter the address'],
    ['  ', 'Enter the address'],
    ['http://github.com/kuenstl/software-factory', 'https://'],
    ['github.com/kuenstl/software-factory', 'https://'],
    ['https://user:secret@github.com/kuenstl/software-factory', 'https://'],
    ['https://github.com/kuenstl', 'owner and a repository'],
    ['https://bitbucket.org/team/shop', 'Bitbucket Cloud'],
  ]) {
    const result = parse(text);
    assert.equal(result.ok, false, String(text));
    assert.match(result.problem, new RegExp(named.replace(/[.*+?^${}()|[\]\\/]/g, '\\$&')), String(text));
  }
});
