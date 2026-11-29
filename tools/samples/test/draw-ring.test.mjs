// The sample app's ring (#98) is what tools/samples/draw-ring.mjs draws: a changed script must be run again, and the
// bitmap isn't edited by hand.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { drawRing } from '../draw-ring.mjs';

test('the committed ring.png is the bitmap draw-ring.mjs draws', () => {
  const committed = readFileSync(new URL('../../../samples/Isotope.UI.Samples/Assets/ring.png', import.meta.url));
  assert.ok(drawRing().equals(committed), 'run node tools/samples/draw-ring.mjs and commit the bitmap');
});
