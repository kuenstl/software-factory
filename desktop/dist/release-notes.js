// The release notes in the update window (REQ-017 AC13, ADR-42kt), from the Markdown GitHub writes
// for a release (`--generate-notes`): headings, lists, paragraphs, **bold**, `code` and links.
// The notes hold pull request titles other people wrote, so they never become HTML: the text is
// read into a small tree (`readReleaseNotes`, tested in desktop/test/release-notes.test.mjs) and
// the page builds elements from it with textContent (`releaseNotesElements`). Only https links
// survive; a pull request, issue or compare address reads as `#123` or `v0.2.1...v0.3.0`.
'use strict';

(function (root) {
  /** The text a link shows: short names for GitHub's pull request, issue and compare addresses. */
  function linkText(href) {
    const pull = /^https:\/\/github\.com\/[^/]+\/[^/]+\/(?:pull|issues)\/(\d+)\/?$/.exec(href);
    if (pull) return `#${pull[1]}`;
    const compare = /^https:\/\/github\.com\/[^/]+\/[^/]+\/compare\/([^/?#]+)$/.exec(href);
    if (compare) return decodeURIComponent(compare[1]);
    return href;
  }

  const safeHref = (href) => (/^https:\/\/[^\s]+$/.test(href) ? href : null);

  /** Inline Markdown of one line: [{ text }, { bold }, { code }, { link, href }]. */
  function readInline(line) {
    const parts = [];
    const pattern = /\*\*(.+?)\*\*|`([^`]+)`|\[([^\]]+)\]\(([^)\s]+)\)|(https:\/\/[^\s)<>]+)/g;
    let at = 0;
    for (let match = pattern.exec(line); match; match = pattern.exec(line)) {
      if (match.index > at) parts.push({ text: line.slice(at, match.index) });
      if (match[1] !== undefined) parts.push({ bold: match[1] });
      else if (match[2] !== undefined) parts.push({ code: match[2] });
      else if (match[3] !== undefined) {
        const href = safeHref(match[4]);
        parts.push(href ? { link: match[3], href } : { text: match[3] });
      } else {
        const href = match[5].replace(/[.,;:]+$/, '');
        parts.push({ link: linkText(href), href });
        if (href.length < match[5].length) parts.push({ text: match[5].slice(href.length) });
      }
      at = pattern.lastIndex;
    }
    if (at < line.length) parts.push({ text: line.slice(at) });
    return parts;
  }

  /**
   * The notes as blocks: { heading, level (1..3), parts }, { list: [parts…] } and
   * { paragraph: parts }. HTML comments, which GitHub leaves in generated notes, are dropped.
   */
  function readReleaseNotes(markdown) {
    const blocks = [];
    let list = null;
    let paragraph = null;
    const close = () => {
      list = null;
      paragraph = null;
    };
    // Comments are dropped until none is left, so that removing one cannot join a new one. The
    // text never becomes HTML either way.
    let text = String(markdown ?? '').replace(/\r\n?/g, '\n');
    for (let before = ''; before !== text; ) {
      before = text;
      text = text.replace(/<!--[\s\S]*?-->/g, '');
    }
    for (const raw of text.split('\n')) {
      const line = raw.trim();
      const heading = /^(#{1,6})\s+(.*)$/.exec(line);
      const item = /^[*-]\s+(.*)$/.exec(line);
      if (!line) {
        close();
      } else if (heading) {
        close();
        blocks.push({ heading: true, level: Math.min(heading[1].length, 3), parts: readInline(heading[2]) });
      } else if (item) {
        paragraph = null;
        if (!list) {
          list = { list: [] };
          blocks.push(list);
        }
        list.list.push(readInline(item[1]));
      } else if (paragraph) {
        paragraph.paragraph.push({ text: ' ' }, ...readInline(line));
      } else {
        list = null;
        paragraph = { paragraph: readInline(line) };
        blocks.push(paragraph);
      }
    }
    return blocks;
  }

  /** Elements for the blocks, made with createElement and textContent only. */
  function releaseNotesElements(markdown, doc) {
    const inline = (parent, parts) => {
      for (const part of parts) {
        let node;
        if (part.bold !== undefined) {
          node = doc.createElement('strong');
          node.textContent = part.bold;
        } else if (part.code !== undefined) {
          node = doc.createElement('code');
          node.textContent = part.code;
        } else if (part.link !== undefined) {
          node = doc.createElement('a');
          node.href = part.href;
          node.target = '_blank';
          node.rel = 'noreferrer';
          node.textContent = part.link;
        } else {
          node = doc.createTextNode(part.text);
        }
        parent.appendChild(node);
      }
    };
    const fragment = doc.createDocumentFragment();
    for (const block of readReleaseNotes(markdown)) {
      let element;
      if (block.heading) {
        element = doc.createElement(`h${block.level + 1}`);
        inline(element, block.parts);
      } else if (block.list) {
        element = doc.createElement('ul');
        for (const parts of block.list) {
          const li = doc.createElement('li');
          inline(li, parts);
          element.appendChild(li);
        }
      } else {
        element = doc.createElement('p');
        inline(element, block.paragraph);
      }
      fragment.appendChild(element);
    }
    return fragment;
  }

  root.readReleaseNotes = readReleaseNotes;
  root.releaseNotesElements = releaseNotesElements;
})(globalThis);
