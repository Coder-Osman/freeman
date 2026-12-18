import { iceSeeds, iceFrame, exitTime, travel as slideLength } from './hit.mjs';
import { railState, cueTime, distance, contourOffsets } from './rail.mjs';
// Anchor coordinates in the 1920 x 1080 centre-eye composition. Times are
// 60 Hz ticks in EntranceSound.wav. Both Es land on the same tick.
// Letter, hit, flick bearing, x, y, height, yaw, pitch, roll, release, rail gap.
// prettier-ignore
const sequence = [
  ['F', 60, null, 154, 403, 279, 0, -4,  6, 0.85,  1],
  ['R', 75, null, 433, 453, 248, 0,  2, -2, 0.83,  1],
  ['E', 90, null, 686, 493, 238, 0, -4,  4, 0.885, 0.89],
  ['E', 90, null, 931, 530, 250, 0,  2, -2, 0.655, 0.89],
  ['M', 135, 180, 1200, 489, 249, 0, 0,  2, 0.81, 0.81],
  ['A', 150, 0,   1478, 446, 234, 0, 0, -4, 0.795, 0.84],
  ['N', 165, 135, 1768, 393, 279, 0, 0, -5, 0.93, 1],
].map(([letter, frame, swing, x, y, h, yaw, pitch, roll, releaseSide, railGap]) =>
  ({letter,frame,swing,x,y,h,yaw,pitch,roll,releaseSide,railGap}));
const clock = { fps: 60, bpm: 120, restBeats: 0.5, drop: 183, impact: 225, hero: 291 };
const pi = Math.PI,
  sin = Math.sin,
  cos = Math.cos,
  rad = pi / 180;
const clamp = (x) => Math.max(0, Math.min(1, x)),
  sm = (x) => ((x = clamp(x)), x * x * (3 - 2 * x));
const F = 1230;
// prettier-ignore
const glyphs={
 F:[[[0,7],[7,0],[95,0],[95,25],[28,25],[28,49],[83,49],[83,74],[28,74],[28,120],[0,120]]],
 R:[[[0,0],[78,0],[99,21],[99,57],[80,76],[70,76],[102,120],[68,120],[38,77],[28,77],[28,120],[0,120]],[[28,25],[28,53],[64,53],[71,46],[71,32],[64,25]]],
 E:[[[0,0],[91,0],[91,24],[27,24],[27,47],[81,47],[81,71],[27,71],[27,96],[91,96],[91,120],[7,120],[0,113]]],
 M:[[[0,120],[0,0],[24,0],[60,47],[96,0],[120,0],[120,120],[93,120],[93,48],[60,90],[27,48],[27,120]]],
 A:[[[0,120],[42,0],[72,0],[114,120],[85,120],[77,96],[36,96],[28,120]],[[43,73],[70,73],[57,32]]],
 N:[[[0,120],[0,0],[24,0],[76,73],[76,0],[103,0],[103,120],[80,120],[27,47],[27,120]]]
};

export const hero = clock.hero / clock.fps;
const chord = sequence[2].frame / clock.fps,
  beat = 60 / clock.bpm,
  manCueStart = chord + clock.restBeats * beat;
const tap = { rgb: [36, 143, 255], mid: [102, 200, 255], ice: [211, 250, 255] };
const swipe = { rgb: [255, 44, 122], mid: [255, 110, 166], ice: [255, 217, 237] };
const gold = { rgb: [255, 154, 20], mid: [255, 208, 84], ice: [255, 246, 187] };
const lens = { x: 9.708, y: -3.527, z: 4.045 };
const dot = (a, b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
// Author the stroke in the note plane once. Adding a multiple of the
// centre ray to the requested direction keeps its projected bearing.
// Choose that multiple to cancel the normal component, then keep the
// resulting world vector fixed even when the viewer moves the camera.
function strikePlane({ X, Y, Z, yaw, pitch, flick }) {
  const normal = [sin(yaw) * cos(pitch), -sin(pitch), cos(yaw) * cos(pitch)];
  const sight = [X - lens.x, Y - lens.y, Z - lens.z];
  const heading = [sin(flick * rad), -cos(flick * rad), 0];
  const correction = dot(normal, heading) / dot(normal, sight);
  const tangent = heading.map((v, i) => v - correction * sight[i]);
  const length = Math.hypot(...tangent);
  const along = tangent.map((v) => v / length);
  const [nx, ny, nz] = normal,
    [x, y, z] = along;
  return { along, across: [ny * z - nz * y, nz * x - nx * z, nx * y - ny * x] };
}
function makeNote({ letter, x, y, h, yaw, pitch, roll, frame, swing, releaseSide, railGap }, i) {
  const depth = (120 * F) / h,
    shape = glyphs[letter],
    width = Math.max(...shape[0].map((p) => p[0]));
  const note = {
    letter,
    i,
    X: ((x - 960) * depth) / F,
    Y: ((y - 540) * depth) / F,
    Z: depth,
    shape,
    width,
    hit: frame / clock.fps,
    releaseSide,
    railGap,
    flick: swing,
    yaw: yaw * rad,
    pitch: pitch * rad,
    roll: roll * rad,
    paired: sequence.some((other, j) => j !== i && other.frame === frame),
  };
  const plane = swing == null ? null : strikePlane(note);
  return { ...note, plane, seeds: iceSeeds(i, swing, plane) };
}
export const score = sequence.map(makeNote);
// Keep MAN offstage for half a beat following EE. Run the three
// approaches on one clock so the frames keep the same clearance. Match
// velocity and acceleration to the song clock at M and on every swipe.
const firstFlick = score[4].hit;
function approachClock(n, t) {
  if (n.flick == null || t >= firstFlick) return t;
  const u = clamp((firstFlick - t) / (firstFlick - manCueStart));
  const delay = cueTime - (firstFlick - manCueStart);
  return t - delay * u ** 3 * (10 - 15 * u + 6 * u * u);
}
const drop = clock.drop / clock.fps,
  impact = clock.impact / clock.fps;
// Moving away from the lens naturally reduces apparent speed. Interpolate
// along a 3D line using the perspective-correct weight of the start point.
function remainingFlight(phase, near, far) {
  const remaining = 1 - phase;
  return (remaining * far) / (remaining * far + phase * near);
}
// Starting depth, lift and rotations for the seven
// rigid glyphs. The launch is overhead, between the lens and the stage.
// prettier-ignore
const release=[
 [.31,151,  28, -21, -12], // F
 [.30, 94, -25,  15,  10], // R
 [.29,151,  39,  16, -14], // E
 [.31, 78, -28, -12,  12], // E
 [.30,117,  28, -26, -12], // M
 [.31, 46, -33,  14,   8], // A
 [.31, 83,  33,  24,  13], // N
];
function dropPose(n, t, lensZ) {
  const [depth, lift, rx, ry, rz] = release[n.i];
  const dt = t - impact;
  const v = clamp((t - drop) / (impact - drop));
  // phase''(v) = 1.08 + 0.6v, positive for the complete flight.
  // Rotate against the same phase to avoid a last-moment change of speed.
  const phase = 0.36 * v + 0.54 * v * v + 0.1 * v ** 3;
  const air = remainingFlight(phase, depth * n.Z - lensZ, n.Z - lensZ);
  const spin = 1 - phase;
  // Seat all seven faces for three frames. Allow one low, overdamped
  // recovery, with no secondary jump or camera displacement.
  const liftPhase = Math.max(0, dt - 3 / clock.fps) / 0.081;
  const recoil = liftPhase ** 2 * Math.exp(2 * (1 - liftPhase)) * (1 - sm((dt - 0.26) / 0.19));
  return {
    ...n,
    X: n.X * (1 - (1 - n.releaseSide) * air),
    Y: n.Y - lift * air - 2.6 * recoil,
    Z: n.Z * (1 - (1 - depth) * air) + 0.85 * recoil,
    yaw: n.yaw + ry * rad * spin,
    pitch: n.pitch + rx * rad * spin - 0.005 * recoil,
    roll: n.roll + rz * rad * spin,
    exposure: sm(v / 0.16),
    pulse: dt >= 0 ? Math.exp(-dt * 11) : 0,
    contact: dt >= 0 ? Math.exp(-dt * 6.5) * (1 - sm((dt - 0.4) / 0.3)) : 0,
  };
}

function timing(hit, t) {
  const left = Math.max(0, hit - t),
    age = Math.max(0, t - hit),
    exit = t >= hit - 1e-8;
  const u = exit ? clamp(age / exitTime) : 0;
  const rail = railState(left, exit, t);
  const fade = exit ? clamp((Math.exp(-1.6 * u) - Math.exp(-1.6)) / (1 - Math.exp(-1.6))) : sm(1 - rail.d);
  return { exit, age, u, fade, ...rail };
}
function noteFrame(n, t) {
  const state =
    n.exposure == null
      ? timing(n.hit, approachClock(n, t))
      : { u: 0, age: 0, fade: n.exposure, exit: false, scale: 1, railAlpha: 0 };
  const { u, exit } = state;
  const material = n.paired ? gold : n.flick != null ? swipe : tap;
  const retreat = exit && !n.plane ? 0.31 * u : 0;
  const [tx, ty, tz] = n.plane && exit ? n.plane.along.map((v) => v * slideLength * u) : [0, 0, 0];
  const X = n.X * (1 + retreat * 0.92) + tx,
    Y = n.Y * (1 + retreat * 0.92) + ty,
    Z = n.Z * (1 + retreat) + tz;
  const cy = cos(n.yaw),
    sy = sin(n.yaw),
    cp = cos(n.pitch),
    sp = sin(n.pitch),
    cr = cos(n.roll),
    sr = sin(n.roll);
  function world(dx = 0, dy = 0, z = 0, fixed = false) {
    const x = dx * cr - dy * sr,
      y = dy * cr + dx * sr,
      k = y * sp + z * cp;
    return [
      (fixed ? n.X : X) + x * cy + k * sy,
      (fixed ? n.Y : Y) + y * cp - z * sp,
      (fixed ? n.Z : Z) - x * sy + k * cy,
    ];
  }
  function project([wx, wy, wz]) {
    const f = F / (wz - lens.z);
    return [960 + (wx - lens.x) * f + lens.x * 2.12, 540 + (wy - lens.y) * f + lens.y * 2.12];
  }
  function at(dx = 0, dy = 0) {
    return project(world(dx, dy));
  }
  const [x, y] = at();
  function railLoop(scale) {
    const offsets = contourOffsets(n.letter, distance(n.letter, scale));
    return n.shape[0].map(([x, y], i) => [x - n.width / 2 + offsets[i][0], y - 60 + offsets[i][1]]);
  }
  const source = (dx, dy) => project(world(dx, dy, 0, true));
  const frame = {
    ...n,
    ...state,
    ...material,
    world,
    project,
    bottom: () => Math.max(...n.shape[0].map(([x, y]) => at(x - n.width / 2, y - 60)[1])),
    railLoop,
    x,
    y,
    source,
    origin: source(0, 0),
    champagne: material === gold,
  };
  frame.chips = iceFrame(frame, lens, F);
  return frame;
}
export function stageAt(t) {
  const finale = t >= drop;
  return score.map((n) => noteFrame(finale ? dropPose(n, t, lens.z) : n, t));
}
