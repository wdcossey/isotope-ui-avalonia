// Draws the sample app's ring (samples/Isotope.UI.Samples/Assets/ring.png, #98): 48 by 48, its left half teal and its
// right half orange, with antialiased edges. Each pixel's colour is the average of 8 by 8 samples inside it, so an edge
// pixel is partly transparent, as a monochrome bitmap icon (its opacity masks the foreground) needs for smooth edges.
//
//   node tools/samples/draw-ring.mjs [<out.png>]
import { realpathSync, writeFileSync } from 'node:fs';
import { deflateSync } from 'node:zlib';
import { fileURLToPath } from 'node:url';

const size = 48, outer = 22, inner = 9, samples = 8;
const teal = [0, 128, 128], orange = [255, 140, 0];

export function drawRing() {
  return encodePng(size, size, ringPixels());
}

/** The ring's pixels: RGBA, straight alpha, row by row. */
export function ringPixels() {
  const rgba = Buffer.alloc(size * size * 4);
  const c = size / 2;
  for (let y = 0; y < size; y++)
    for (let x = 0; x < size; x++) {
      let r = 0, g = 0, b = 0, a = 0;
      for (let sy = 0; sy < samples; sy++)
        for (let sx = 0; sx < samples; sx++) {
          const px = x + (sx + 0.5) / samples - c, py = y + (sy + 0.5) / samples - c;
          const d = Math.hypot(px, py);
          if (d > outer || d < inner) continue;
          const colour = px < 0 ? teal : orange;
          r += colour[0]; g += colour[1]; b += colour[2]; a++;
        }
      const i = (y * size + x) * 4;
      // Straight (not premultiplied) alpha, as PNG stores it: the colour of the covered samples, and their share.
      if (a > 0) { rgba[i] = Math.round(r / a); rgba[i + 1] = Math.round(g / a); rgba[i + 2] = Math.round(b / a); }
      rgba[i + 3] = Math.round((a * 255) / (samples * samples));
    }
  return rgba;
}

function encodePng(width, height, rgba) {
  const raw = Buffer.alloc((width * 4 + 1) * height);
  for (let y = 0; y < height; y++) rgba.copy(raw, y * (width * 4 + 1) + 1, y * width * 4, (y + 1) * width * 4); // filter 0
  const header = Buffer.alloc(13);
  header.writeUInt32BE(width, 0); header.writeUInt32BE(height, 4);
  header[8] = 8; header[9] = 6; // 8 bits, RGBA
  return Buffer.concat([
    Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]),
    chunk('IHDR', header), chunk('IDAT', deflateSync(raw, { level: 9 })), chunk('IEND', Buffer.alloc(0)),
  ]);
}

function chunk(type, data) {
  const length = Buffer.alloc(4); length.writeUInt32BE(data.length);
  const body = Buffer.concat([Buffer.from(type, 'ascii'), data]);
  const crc = Buffer.alloc(4); crc.writeUInt32BE(crc32(body));
  return Buffer.concat([length, body, crc]);
}

function crc32(bytes) {
  let crc = 0xffffffff;
  for (const byte of bytes) {
    crc ^= byte;
    for (let k = 0; k < 8; k++) crc = (crc >>> 1) ^ (0xedb88320 & -(crc & 1));
  }
  return (crc ^ 0xffffffff) >>> 0;
}

// Run directly (not imported by its test); argv[1] may go through a symlink, which import.meta.url has resolved, or not
// be a file at all (node -e, or a path without its extension).
function runDirectly() {
  try { return !!process.argv[1] && realpathSync(process.argv[1]) === realpathSync(fileURLToPath(import.meta.url)); }
  catch { return false; }
}

if (runDirectly()) {
  const out = process.argv[2] ?? fileURLToPath(new URL('../../samples/Isotope.UI.Samples/Assets/ring.png', import.meta.url));
  writeFileSync(out, drawRing());
  console.log(`wrote ${out}`);
}
