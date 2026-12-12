import { describe, expect, it } from 'vitest';
import { characterCount, fileSize, isDocument, mentions, readContextFile } from './context.ts';

describe('mentions', () => {
  it.each([
    ['Like ACME-102, but for the display.', ['ACME-102']],
    ['See ACME-102 and acme/thermostat-app#12; also ACME-102 again', ['ACME-102', 'acme/thermostat-app#12']],
    ['Read https://github.com/acme/app/issues/12.', ['https://github.com/acme/app/issues/12']],
    ['UTF-8 and ISO-9001 look like keys', ['UTF-8', 'ISO-9001']],
    ['lower acme-7, #12, src/ACME-3.cs and ACME-0 are not', []],
    ['night mode', []],
    ['A-1 B-2 C-3 D-4 E-5 F-6', ['A-1', 'B-2', 'C-3', 'D-4', 'E-5']]
  ])('reads %s', (text, expected) => {
    expect(mentions(text)).toEqual(expected);
  });
});

describe('readContextFile', () => {
  const file = (name: string, content: string, size = content.length) => ({
    name,
    size,
    text: async () => content,
    arrayBuffer: async () => new TextEncoder().encode(content).buffer as ArrayBuffer
  });

  it('reads a text file', async () => {
    expect(await readContextFile(file('notes.md', '# Notes'))).toEqual({ name: 'notes.md', content: '# Notes' });
  });

  it('sends a PDF or Word document as base64 for the API to read', async () => {
    expect(await readContextFile(file('limits.pdf', '%PDF-1.7'))).toEqual({ name: 'limits.pdf', data: btoa('%PDF-1.7') });
    expect(await readContextFile(file('Installer.DOCX', 'PK'))).toEqual({ name: 'Installer.DOCX', data: btoa('PK') });
  });

  it('sends a large document in one piece', async () => {
    const read = await readContextFile(file('big.pdf', 'a'.repeat(200_000)));
    expect('data' in read && atob(read.data).length).toBe(200_000);
  });

  it('refuses a document over 10 MB without reading it', async () => {
    expect(await readContextFile(file('manual.pdf', '', 10 * 1024 * 1024 + 1))).toEqual({ problem: expect.stringContaining('larger than 10 MB') });
  });

  it('refuses a binary file', async () => {
    expect(await readContextFile(file('logo.png', 'PNG\0'))).toEqual({ problem: expect.stringContaining('not a text file') });
  });

  it('refuses a long file without reading a huge one', async () => {
    expect(await readContextFile(file('big.md', 'x'.repeat(100_001)))).toEqual({ problem: expect.stringContaining('more than 100,000') });
    expect(await readContextFile(file('huge.log', '', 1_000_000))).toEqual({ problem: expect.stringContaining('too large') });
  });
});

describe('isDocument', () => {
  it('knows the formats the API reads or explains', () => {
    expect(['a.pdf', 'b.docx', 'c.doc', 'd.odt', 'e.rtf'].every(isDocument)).toBe(true);
    expect(['notes.md', 'pdf.txt', 'docx'].some(isDocument)).toBe(false);
  });
});

describe('characterCount', () => {
  it.each([
    [1, '1 character'],
    [999, '999 characters'],
    [1000, '1k characters'],
    [1234, '1.2k characters']
  ])('writes %i as %s', (n, text) => {
    expect(characterCount(n)).toBe(text);
  });
});

describe('fileSize', () => {
  it.each([
    [820, '820 B'],
    [12_400, '12 KB'],
    [1_468_006, '1.4 MB'],
    [2 * 1024 * 1024, '2 MB']
  ])('shows %i bytes as %s', (bytes, expected) => {
    expect(fileSize(bytes)).toBe(expected);
  });
});
