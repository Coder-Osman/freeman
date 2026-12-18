// Run node Tools/Freeman/Entrance/bake.mjs to regenerate the Unity asset.
// No external packages. --check verifies the checked-in poses without writing.
import { readFileSync, writeFileSync } from 'node:fs';
import { stageAt, score, hero } from './motion.mjs';
const file = new URL('../../../Assets/Freeman/Resources/Freeman/EntranceMotion.bytes', import.meta.url);
// The two Es share an atlas cell. Keep the order in sync with the shader.
const chars = 'FREMAN',
  cell = 192,
  span = 168,
  fps = 120;
const atlas = Buffer.alloc(6 * cell * cell);
const clamp = (x) => Math.min(1, Math.max(0, x));
const pack = (x) => Math.round(255 * clamp(x));
for (let id = 0; id < 6; ++id) {
  const n = score.find((g) => g.letter === chars[id]);
  const segments = n.shape.flatMap((l) =>
    l.map(([x, y], j) => {
      const [u, v] = l[(j + 1) % l.length];
      return [x, y, u - x, v - y];
    }),
  );
  for (let j = 0; j < cell; j++)
    for (let i = 0; i < cell; i++) {
      const x = ((i + 0.5) / cell - 0.5) * span + n.width / 2,
        y = ((j + 0.5) / cell - 0.5) * span + 60;
      let inside = false,
        d2 = 1e5;
      for (const [a, b, dx, dy] of segments) {
        const u = x - a,
          v = y - b,
          t = clamp((dx * u + dy * v) / (dx * dx + dy * dy));
        d2 = Math.min(d2, (u - t * dx) ** 2 + (v - t * dy) ** 2);
        if (v > 0 !== v > dy && u < (dx * v) / dy) inside = !inside;
      }
      atlas[(Math.floor(id / 3) * cell + j) * 3 * cell + (id % 3) * cell + i] = pack(
        0.5 + ((inside ? 1 : -1) * Math.sqrt(d2)) / 44,
      );
    }
}
// The menu is 1.65 m in front of the player and 14 cm below the eye.
// Use one tangent plane per letter. The strip curves around the initial
// head position, while each glyph, its rail and the released chips stay flat.
const eye = 1.65 / 0.00155,
  eyeY = 0.14 / 0.00155;
const anchors = stageAt(hero).map((n) => {
  const theta = Math.atan2((n.x - 960) * 0.451, eye);
  return { sin: Math.sin(theta), cos: Math.cos(theta), depth: n.Z };
});
function menuPoint([sx, sy], depth, anchor) {
  const x = (sx - 960) * 0.451,
    y = 227 + (500 - sy) * 0.426 - eyeY;
  const radius = eye + Math.min(130, Math.max(-165, (depth - anchor.depth) * 0.34));
  // Intersect the eye ray with the tangent plane. Keep the same aim
  // through a flick instead of rotating its plane as the letter moves.
  const p = radius / (x * anchor.sin + eye * anchor.cos);
  return [x * p, eyeY + y * p, eye * (p - 1)];
}
const uv = [
  [0, 0],
  [1, 0],
  [1, 1],
  [0, 1],
];
const vertices = Buffer.alloc(16 * 1024 * 1024);
let count = 0,
  max = 0;
function quad(points, rgb, a, kind, extra = 0) {
  for (let k = 0; k < 4; k++) {
    const [x, y, z] = points[k],
      off = 20 * count++;
    if (!Number.isFinite(x + y + z + a + extra)) throw Error('Invalid vertex');
    vertices.writeFloatLE(x, off);
    vertices.writeFloatLE(y, off + 4);
    vertices.writeFloatLE(z, off + 8);
    vertices.set([...rgb, pack(a), ...uv[k].map(pack), kind, pack(extra)], off + 12);
  }
}
function letter(n) {
  const isN = n.letter === 'N';
  const anchor = anchors[n.i];
  // Scale the complete note about its moving centre, keeping the flick and drop paths.
  const centre = isN && menuPoint([n.x, n.y], n.Z, anchor);
  const menu = ([x, y], depth) => {
    // Compensate for the wider projected strokes near the two ends.
    const p = menuPoint([n.x + (x - n.x) * anchor.cos, y], depth, anchor);
    if (!isN) return p;
    return p.map((v, i) => centre[i] + (v - centre[i]) * 0.95);
  };
  const point = (x, y, z = 0) => {
    const world = n.world(x, y, z);
    return menu(n.project(world), world[2]);
  };
  const id = chars.indexOf(n.letter);
  const a = n.fade;
  if (n.contact > 0.002) {
    // A contact glow beneath each solid, kept above the first menu button.
    const y = Math.min(806, n.bottom() + 10);
    quad(
      uv.map(([s, t]) => menu([n.x + (s - 0.5) * (455 - 105 * n.contact), y + (t - 0.5) * 45], n.Z)),
      n.rgb,
      n.contact,
      9,
    );
  }
  if (a > 0.002) {
    for (const l of n.shape) {
      const front = l.map(([x, y]) => point(x - n.width / 2, y - 60));
      const rear = l.map(([x, y]) => point(x - n.width / 2, y - 60, 19));
      for (let j = 0; j < l.length; j++) {
        const k = (j + 1) % l.length,
          dx = l[k][0] - l[j][0],
          dy = l[k][1] - l[j][1];
        const shade = 0.5 + (0.5 * (0.8 * dx - 0.59 * dy)) / Math.hypot(dx, dy);
        quad([front[j], front[k], rear[k], rear[j]], n.rgb, n.exit ? a * 0.2 : a, 6, shade);
      }
    }
    const face = uv.map(([u, v]) => point((u - 0.5) * span, (v - 0.5) * span));
    quad(face, n.rgb, n.exit ? a : a ** 1.28, id, n.exit ? 1 : (n.pulse || 0) * 0.35);
  }
  if (n.railAlpha >= 0.002) {
    const l = n.railLoop(1 + (n.scale - 1) * n.railGap),
      r = 5.4 + Math.min(2, (n.scale - 1) * 0.44);
    const normals = l.map(([x, y], j) => {
      const [u, v] = l[(j + 1) % l.length],
        len = Math.hypot(u - x, v - y);
      return [(v - y) / len, (x - u) / len];
    });
    const edges = l.map(([x, y], j) => {
      const [a, b] = normals[j],
        [c, d] = normals[(j + l.length - 1) % l.length];
      const m = r / Math.max(0.17, 1 + a * c + b * d);
      return [-m, m].map((s) => point(x + s * (a + c), y + s * (b + d), -1));
    });
    for (let j = 0; j < l.length; j++) {
      const [a, b] = edges[j],
        [c, d] = edges[(j + 1) % l.length];
      quad([a, c, d, b], n.rgb, n.railAlpha, 7);
    }
  }
  for (const { x, y, w, h, angle, alpha, seed } of n.chips) {
    const tint = n.champagne ? [255, 214, 109] : seed.white ? n.ice : n.mid;
    const c = Math.cos(angle),
      s = Math.sin(angle);
    const q = (u, v) => menu([x + c * u - s * v, y + s * u + c * v], n.Z);
    const ridge = w * (seed.taper - 0.42) * 0.57;
    for (let side of [-1, 1])
      quad([q(-w, 0), q(ridge, h * side * 1.35), q(w, 0), q(w, 0)], tint, alpha, 8, side < 0 ? 1 : 0.56);
  }
}
const offsets = [0];
for (let i = 0; i <= Math.round(hero * fps); i++) {
  const frames = stageAt(i / fps).sort((a, b) => b.Z - a.Z);
  for (const n of frames) letter(n);
  max = Math.max(max, count - offsets.at(-1));
  offsets.push(count);
}
const header = Buffer.alloc(16 + offsets.length * 4);
[fps, offsets.length - 1, max, cell, ...offsets].forEach((x, i) => header.writeUInt32LE(x, i * 4));

const bytes = Buffer.concat([header, atlas, vertices.subarray(0, count * 20)]);
if (process.argv.includes('--check')) {
  if (!bytes.equals(readFileSync(file))) throw Error('EntranceMotion.bytes differs from the authored motion');
} else writeFileSync(file, bytes);
console.log({ count, max, frames: offsets.length - 1 });
