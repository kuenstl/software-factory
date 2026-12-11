// The repository address the wizard asks for (REQ-017 AC5.2, ADR-0059), read as the backend's
// RepositoryUrl.TryParse reads it (src/Factory.Web/Hosting/RepositoryUrl.cs), so the page can say at
// once whether an address will do. The backend's `setup save` checks it again and stays the judge;
// desktop/test/repository-url.test.mjs keeps the two in step with RepositoryUrlTests.
'use strict';

(function (root) {
  const isDotCom = (host) => /^(www\.)?github\.com$/i.test(host);
  const stripGit = (name) => (/\.git$/i.test(name) ? name.slice(0, -4) : name);

  // https://HOST[:port]/a/b and git@HOST:a/b.git; the scp form has no port.
  function split(value) {
    const colon = value.indexOf(':');
    if (value.startsWith('git@') && colon > 4 && !value.includes('://')) {
      return { authority: value.slice(4, colon), path: value.slice(colon + 1) };
    }
    let url;
    try {
      url = new URL(value);
    } catch {
      return null;
    }
    if (url.protocol !== 'https:' || url.username || url.password || !url.host) return null;
    return { authority: url.host, path: url.pathname };
  }

  function bitbucket(authority, segments) {
    const scm = segments.indexOf('scm');
    const projects = segments.indexOf('projects');
    let at = -1;
    let repo = -1;
    if (scm >= 0 && segments.length >= scm + 3) [at, repo] = [scm, scm + 2];
    else if (projects >= 0 && segments.length >= projects + 4 && segments[projects + 2] === 'repos') [at, repo] = [projects, projects + 3];
    if (at < 0) return null;
    const context = segments.slice(0, at).map((s) => `/${s}`).join('');
    return { system: 'Bitbucket', owner: segments[at + 1], name: stripGit(segments[repo]), server: `https://${authority}${context}` };
  }

  function gitHub(authority, host, segments) {
    if (segments.length < 2) return null;
    return { system: 'GitHub', owner: segments[0], name: stripGit(segments[1]), server: isDotCom(host) ? 'https://github.com' : `https://${authority}` };
  }

  /**
   * @param {string | null | undefined} text What the person typed.
   * @returns {{ ok: true, system: 'GitHub' | 'Bitbucket', owner: string, name: string, server: string } | { ok: false, problem: string }}
   */
  function parseRepositoryUrl(text) {
    const value = (text ?? '').trim();
    if (!value) return { ok: false, problem: 'Enter the address of your repository.' };
    const parts = split(value);
    if (!parts) return { ok: false, problem: 'Use the https:// address the browser shows, or the git@ address of git clone.' };
    const host = parts.authority.split(':')[0];
    if (host.toLowerCase() === 'bitbucket.org') {
      return { ok: false, problem: 'This is Bitbucket Cloud; the factory works with Bitbucket Data Center or GitHub.' };
    }
    const segments = parts.path.split('/').filter((s) => s.length > 0);
    const found = (!isDotCom(host) && bitbucket(parts.authority, segments)) || gitHub(parts.authority, host, segments);
    return found ? { ok: true, ...found } : { ok: false, problem: 'Name an owner and a repository, like https://github.com/owner/repo.' };
  }

  root.parseRepositoryUrl = parseRepositoryUrl;
})(globalThis);
