// Give the outer contour its own lead without shifting the note or its exit.
export const approachTime = 0.665;
export const cueTime = 0.84;
const smooth = (x) => ((x = Math.max(0, Math.min(1, x))), x * x * (3 - 2 * x));
export function railState(left, exit, elapsed) {
  const d = Math.max(0, Math.min(1, left / approachTime));
  const active = !exit && elapsed > 0 && left > 0 && left < cueTime - 1e-8;
  const lead = Math.min(left, cueTime);
  const phase = 1 - lead / cueTime;
  // Boost the initial gap by half and return to the previous trajectory
  // with matching position and velocity 150 ms before the strike.
  const base = 1 + (4 * lead) / approachTime + 0.1 * smooth(d / 0.12) + 0.5 * smooth((lead - 0.1) / 0.66);
  const scale = 1 + (base - 1) * (1 + 0.5 * smooth((lead - 0.15) / 0.48));
  // Ease out of the black loop boundary, including when the cue is inside the lead-in.
  const alpha = active ? smooth(elapsed / 0.16) * smooth(phase) ** 1.24 * (0.5 + 0.5 * phase ** 5) : 0;
  return { d, scale, railAlpha: alpha };
}

// One game radius expressed in letter units. The two E's need a smaller
// lane between their facing edges. Travel is measured in the plane of
// the note, independent of camera position or output resolution.
const radius = { F: 20, R: 18, E: 15, M: 21, A: 19, N: 19 };
export const distance = (letter, scale) => radius[letter] * (scale - 1);
const c = Math.SQRT2 - 1;
const bounded = (x, limit) => x / Math.hypot(1, x / limit);

// Offset the stroke edges on the note plane. A scaled copy would move
// the inner notches across the printed face. The short opposing edges
// instead share the available clearance, approaching parallel to the face.
// Each row gives the clearances on the left and right and vertical stretch.
const room = {
  F: [28, 5.55, 0.5],
  R: [6.05, 12.15, 0.31],
  E: [7.25, 7.25, 0.51],
  M: [12.0, 13.75, 0.68],
  A: [11.2, 13.1, 0.32],
  N: [5.5, 28, 0.6],
};
export function contourOffsets(letter, g) {
  const [left, right, stretch] = room[letter];
  const side = (limit) => g / (1 + (g / limit) ** 1.45) ** (1 / 1.45);
  const w = side(Math.min(left, right));
  const h = w + (g - w) * stretch;
  const y = shifted(letter, h);
  const a = shifted(letter, side(left)),
    b = shifted(letter, side(right));
  const offsets = y.map(([_, dy], i) => [a[i][0] < 0 ? a[i][0] : b[i][0], dy]);
  // Vertex indices follow the outside stroke in motion.mjs. Account for
  // the sideways projection of tall corners on these tilted planes.
  const wide = smooth((g / radius[letter] - 2.3) / 4.5);
  if (letter === 'F') offsets[2][0] -= 3.65 * wide;
  if (letter === 'R') {
    // Expand above the bowl. Limit the reach of the diagonal foot so
    // the contour keeps enclosing the toe and clears the first E.
    for (const j of [0, 1]) offsets[j][1] -= 10 * wide;
    offsets[0][0] += 2.1 * wide;
    offsets[11][0] += 2.1 * wide;
    for (const j of [6, 7]) offsets[j][1] = h <= 19 ? h : 19 + bounded(h - 19, 9);
  }
  if (letter === 'E') offsets[1][0] -= 3.2 * wide;
  if (letter === 'N') {
    // The last note has room to open out to the right of the stage.
    for (const j of [0, 1]) offsets[j][0] += 2.4 * wide;
    for (const j of [5, 6]) offsets[j][0] += 18 * wide;
  }
  return offsets;
}
function shifted(letter, g) {
  const v = bounded(g, 7.5),
    u = bounded(g, 14);
  switch (letter) {
    case 'F':
      return [
        [-g, -c * g],
        [-c * g, -g],
        [g, -g],
        [g, v],
        [g, v],
        [g, -v],
        [g, -v],
        [g, g],
        [g, g],
        [g, g],
        [-g, g],
      ];
    case 'E':
      return [
        [-g, -g],
        [g, -g],
        [g, v],
        [g, v],
        [g, -v],
        [g, -v],
        [g, v],
        [g, v],
        [g, -v],
        [g, -v],
        [g, g],
        [-c * g, g],
        [-g, c * g],
      ];
    case 'R': {
      const s = bounded(g, 4),
        b = 0.09 * g;
      return [
        [-g, -g],
        [c * g, -g],
        [g, -c * g],
        [g, c * g],
        [1.31 * g, b],
        [1.29 * g, b],
        [g + 0.96 * s, g],
        [0.69 * g - 1.22 * s, g],
        [-0.52 * s, s],
        [s, s],
        [s, g],
        [-g, g],
      ];
    }
    case 'M':
      return [
        [-g, g],
        [-g, -g],
        [0.45 * u, -g],
        [0, -g - 0.6 * u],
        [-0.45 * u, -g],
        [g, -g],
        [g, g],
        [-u, g],
        [-u, g + 1.65 * u],
        [0, g + 0.55 * u],
        [u, g + 1.65 * u],
        [u, g],
      ];
    case 'A':
      return [
        [-g - 0.4 * u, g],
        [-0.71 * g, -g],
        [0.71 * g, -g],
        [g + 0.4 * u, g],
        [-0.72 * u, g],
        [-0.72 * u, g],
        [0.72 * u, g],
        [0.72 * u, g],
      ];
    case 'N':
      return [
        [-g, g],
        [-g, -g],
        [0.52 * u, -g],
        [-u, -g - 1.94 * u],
        [-u, -g],
        [g, -g],
        [g, g],
        [-0.52 * u, g],
        [u, g + 1.94 * u],
        [u, g],
      ];
  }
}
