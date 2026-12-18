// Hit feedback for the Pure ice skin. Each (x,y) lies on the actual stroke
// that sheds the sliver. Tap bearings are degrees clockwise from straight up.
// A notch, counter, or empty space in a letter must never emit particles.
// prettier-ignore
const sites = [
  [[5,4,313],[82,57,95],[22,118,140],[67,2,17],[2,81,268], [2,38,254],[93,15,75],[53,72,144],[3,114,221]],
  [[2,19,313],[97,51,91],[72,117,159],[4,117,217],[55,2,16], [90,15,45],[35,75,196],[2,57,270],[97,118,112]],
  [[4,5,316],[79,55,78],[89,117,126],[5,110,257],[53,2,8], [2,42,264],[89,14,87],[48,68,178],[40,118,177]],
  [[85,3,40],[2,58,271],[62,118,155],[25,2,337],[79,65,113], [8,115,227],[50,48,2],[89,106,121],[2,20,306]],
  [[12,111],[101,22],[57,77],[16,39],[112,93], [40,38],[104,111],[21,89],[85,47]],
  [[46,25],[90,83],[12,115],[70,84],[66,15], [31,63],[103,116],[42,90],[74,39]],
  [[8,16],[94,90],[41,51],[21,104],[84,16], [15,61],[81,108],[96,38],[55,65]]
];
import { approachTime } from './rail.mjs';
const rad = Math.PI / 180;
export const exitTime = approachTime * 0.2; // RhythmNoteVisuals.ExitFraction at the preview's 665 ms approach.
export const travel = 132;
export function iceSeeds(index, swing, plane) {
  const flick = swing != null;
  // Match the seed clock and two waves in RhythmHitFeedback.Spawn.
  let state = (Math.imul(index + 1, 747796405) + 17) >>> 0;
  const rnd = () => {
    state ^= state << 13;
    state ^= state >>> 17;
    state ^= state << 5;
    return (state & 0xffffff) / 0x1000000;
  };
  rnd();
  rnd();
  const delay = 0.0275 + 0.015 * rnd();
  const units = 120 / (0.065 * 2 * (flick ? 1.3 : 1.2 * 1.33));
  return sites[index].map(([x, y, bearing], j) => {
    const roll = rnd();
    const deviation = flick ? 60 * (rnd() - 0.5) : 50 * (rnd() - 0.5);
    const angle = ((swing ?? bearing) + deviation) * rad;
    const taper = rnd();
    const length = (0.026 + 0.018 * rnd()) * 0.7 * units;
    const speed = (0.32 + 0.24 * rnd()) * units;
    const lifetime = 0.18 + 0.09 * rnd();
    // Match the game's rotation around the note normal. The two waves
    // fan out in that plane, independent of the camera and exit pose.
    const delta = deviation * rad;
    const [vx, vy, vz] = flick
      ? plane.along.map((v, i) => speed * (v * Math.cos(delta) + plane.across[i] * Math.sin(delta)))
      : [Math.sin(angle) * speed, -Math.cos(angle) * speed, 0.9 * units];
    return {
      x,
      y,
      length,
      speed,
      lifetime,
      delay: j < 5 ? 0 : delay,
      vx,
      vy,
      vz,
      // Keep the long axis close to the trajectory, like the 3D preview.
      roll: angle - Math.PI / 2 + (roll - 0.5) * 0.86,
      taper,
      white: j % 3 !== 2,
    };
  });
}

// Independent of the glyph's animated pose: once released, a shard stays at
// its own depth and velocity. Age comes only from the seekable song clock.
export function iceFrame(n, cam, focal) {
  if (!n.exit || n.age > 0.313) return [];
  const parts = [];
  for (const seed of n.seeds) {
    const t = n.age - seed.delay;
    if (t < 0 || t >= seed.lifetime) continue;
    const remaining = 1 - t / seed.lifetime;
    const alpha = remaining * remaining * (3 - 2 * remaining);
    const dx = seed.x - n.width / 2,
      dy = seed.y - 60;
    let x, y, f;
    if (n.plane) {
      const [wx, wy, wz] = n.world(dx, dy, 0, true);
      const z = wz + seed.vz * t;
      f = focal / (z - cam.z);
      [x, y] = n.project([wx + seed.vx * t, wy + seed.vy * t, z]);
    } else {
      const [sx, sy] = n.source(dx, dy);
      const depth = n.Z - cam.z;
      f = focal / (depth + seed.vz * t);
      x = n.origin[0] + ((sx - n.origin[0]) * f * depth) / focal + seed.vx * t * f;
      y = n.origin[1] + ((sy - n.origin[1]) * f * depth) / focal + seed.vy * t * f;
    }
    const angle = seed.roll + 160 * rad * t;
    const length = seed.length * (0.6 + 0.4 * remaining) * f;
    const w = length * (0.36 + 0.19 * seed.taper);
    const h = (w / 2.65) * (0.53 + 0.34 * seed.taper) * (0.8 + 0.2 * Math.cos(angle * 2.1));
    parts.push({ x, y, w, h, angle, alpha, seed });
  }
  return parts;
}
