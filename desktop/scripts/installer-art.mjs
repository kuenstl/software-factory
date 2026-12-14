// Draws the Windows installer's bitmaps (REQ-017 AC1): the welcome and finish page's sidebar and
// the header of the other pages, in Künstl green with the factory mark (DESIGN.md, icons/icon.svg).
// NSIS wants uncompressed BMP files, so the art is drawn on a canvas in Chromium with the UI's
// Geist font and written here as 24-bit BMP. The BMPs are committed; run this after changing the
// look:  node scripts/installer-art.mjs   (from desktop/, needs `npm ci` in ui/ for Playwright)
import { createRequire } from 'node:module';
import { readFileSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const desktop = join(dirname(fileURLToPath(import.meta.url)), '..');
const repo = join(desktop, '..');
const { chromium } = createRequire(join(repo, 'ui', 'package.json'))('@playwright/test');
const out = join(desktop, 'src-tauri', 'nsis');

const font = readFileSync(join(repo, 'ui/src/styles/fonts/geist-latin-wght-normal.woff2')).toString('base64');
// The mark from icons/icon.svg: a 16×16 box, white glyph on a green rounded square.
const glyph = 'M3.25 12.75V3.75H5.25V8.25L9 6V8.25L12.75 6V12.75ZM4.5 9.75V11.25H6V9.75ZM7.25 9.75V11.25H8.75V9.75ZM10 9.75V11.25H11.5V9.75Z';

/**
 * One drawing per bitmap. Playwright runs each `draw` in the page, where it paints a canvas of
 * the bitmap's size and returns its RGBA pixels.
 */
const drawings = {
  sidebar: {
    width: 164,
    height: 314,
    draw: ({ width: w, height: h, glyph }) => {
      const canvas = document.createElement('canvas');
      canvas.width = w;
      canvas.height = h;
      const ctx = canvas.getContext('2d');
      const sky = ctx.createLinearGradient(0, 0, w * 0.4, h);
      sky.addColorStop(0, '#24573f');
      sky.addColorStop(1, '#163a2b');
      ctx.fillStyle = sky;
      ctx.fillRect(0, 0, w, h);

      // The mark, large and faint, standing on the bottom edge.
      const big = new Path2D(glyph);
      ctx.save();
      ctx.translate(-14, h - 12.75 * 13 + 2);
      ctx.scale(13, 13);
      ctx.fillStyle = 'rgba(255, 255, 255, 0.07)';
      ctx.fill(big, 'evenodd');
      ctx.restore();

      // The app's icon, as on the taskbar: a lighter tile with the white mark.
      const x = 22;
      const y = 30;
      const s = 40;
      ctx.fillStyle = 'rgba(255, 255, 255, 0.12)';
      ctx.beginPath();
      ctx.roundRect(x, y, s, s, 9);
      ctx.fill();
      ctx.save();
      ctx.translate(x + s * 0.1, y + s * 0.1);
      ctx.scale((s * 0.8) / 16, (s * 0.8) / 16);
      ctx.fillStyle = '#ffffff';
      ctx.fill(new Path2D(glyph), 'evenodd');
      ctx.restore();

      ctx.fillStyle = '#ffffff';
      ctx.font = '600 21px Geist';
      ctx.fillText('Software', x, 110);
      ctx.fillText('Factory', x, 135);

      ctx.fillStyle = '#8fd0ae';
      ctx.font = '400 11.5px Geist';
      ctx.fillText('AI runs at night.', x, 162);
      ctx.fillText('You review in the morning.', x, 178);
      return Array.from(ctx.getImageData(0, 0, w, h).data);
    },
  },
  header: {
    width: 150,
    height: 57,
    draw: ({ width: w, height: h, glyph }) => {
      const canvas = document.createElement('canvas');
      canvas.width = w;
      canvas.height = h;
      const ctx = canvas.getContext('2d');
      ctx.fillStyle = '#ffffff';
      ctx.fillRect(0, 0, w, h);
      const s = 34;
      const x = w - s - 14;
      const y = (h - s) / 2;
      ctx.fillStyle = '#1f4d3a';
      ctx.beginPath();
      ctx.roundRect(x, y, s, s, (s * 3.5) / 16);
      ctx.fill();
      ctx.save();
      ctx.translate(x, y);
      ctx.scale(s / 16, s / 16);
      ctx.fillStyle = '#ffffff';
      ctx.fill(new Path2D(glyph), 'evenodd');
      ctx.restore();
      return Array.from(ctx.getImageData(0, 0, w, h).data);
    },
  },
};

/** A bottom-up 24-bit BMP (BITMAPINFOHEADER, no compression) from RGBA pixels. */
export function bmp(width, height, rgba) {
  const row = Math.ceil((width * 3) / 4) * 4;
  const size = 54 + row * height;
  const b = Buffer.alloc(size);
  b.write('BM', 0, 'ascii');
  b.writeUInt32LE(size, 2);
  b.writeUInt32LE(54, 10);
  b.writeUInt32LE(40, 14);
  b.writeInt32LE(width, 18);
  b.writeInt32LE(height, 22);
  b.writeUInt16LE(1, 26);
  b.writeUInt16LE(24, 28);
  b.writeUInt32LE(row * height, 34);
  b.writeInt32LE(2835, 38);
  b.writeInt32LE(2835, 42);
  for (let y = 0; y < height; y++) {
    const at = 54 + (height - 1 - y) * row;
    for (let x = 0; x < width; x++) {
      const p = (y * width + x) * 4;
      b[at + x * 3] = rgba[p + 2];
      b[at + x * 3 + 1] = rgba[p + 1];
      b[at + x * 3 + 2] = rgba[p];
    }
  }
  return b;
}

const browser = await chromium.launch();
try {
  const page = await browser.newPage();
  await page.setContent('<!doctype html><title>installer art</title>');
  await page.evaluate(async (data) => {
    const face = new FontFace('Geist', `url(data:font/woff2;base64,${data})`, { weight: '100 900' });
    document.fonts.add(await face.load());
  }, font);
  for (const [name, { width, height, draw }] of Object.entries(drawings)) {
    const pixels = await page.evaluate(draw, { width, height, glyph });
    const file = join(out, `${name}.bmp`);
    writeFileSync(file, bmp(width, height, pixels));
    console.log(`${file} (${width}×${height})`);
  }
} finally {
  await browser.close();
}
