// Offline bake of the same outlines as the FREEMAN material preview.
// Run with Node and three@0.187.0. No runtime font, tessellator or npm dependency.
const T = require('three');
const fs = require('node:fs');
const path = require('node:path');
const grades = [
  ['D', 0.105, 2.25, 3, 19],
  ['C', 0.18, 3.05, 5, 20],
  ['B', 0.265, 1.95, 2, 19],
  ['BB', 0.345, 2.6, 4, 19],
  ['BBB', 0.42, 2.85, 1, 22],
  ['A', 0.5, 3.15, 4, 22],
  ['AA', 0.565, 3.05, 4, 23],
  ['AAA', 0.612, 2.4, 2, 20],
  ['S', 0.742, 3.35, 1, 23],
  ['SS', 0.805, 2.65, 3, 23],
  ['SSS', 0.89, 2.65, 2, 22],
  ['牛', 0.985, 2.9, 3, 24],
];

function outline(code) {
  const s = new T.Shape();
  const hole = () => {
    const h = new T.Path();
    s.holes.push(h);
    return h;
  };
  const polygon = (path, coords) => {
    path.moveTo(coords[0], coords[1]);
    for (let i = 2; i < coords.length; i += 2) path.lineTo(coords[i], coords[i + 1]);
    path.closePath();
  };
  // Slanted, squared shoulders echo the cut terminals of the FREEMAN logo.
  switch (code) {
    case 'D':
      s.moveTo(-38, -49).lineTo(-38, 49).lineTo(3, 49);
      s.bezierCurveTo(28, 49, 42, 34, 42, 10).lineTo(42, -10);
      s.bezierCurveTo(42, -34, 28, -49, 3, -49).closePath();
      hole()
        .moveTo(-15, -29)
        .lineTo(1, -29)
        .bezierCurveTo(14, -29, 19, -22, 19, -9)
        .lineTo(19, 9)
        .bezierCurveTo(19, 22, 14, 29, 1, 29)
        .lineTo(-15, 29)
        .closePath();
      break;
    case 'C':
      s.moveTo(38, 15)
        .lineTo(38, 20)
        .bezierCurveTo(38, 42, 22, 50, 1, 50)
        .bezierCurveTo(-27, 50, -41, 35, -41, 10)
        .lineTo(-41, -10)
        .bezierCurveTo(-41, -35, -27, -50, 1, -50)
        .bezierCurveTo(24, -50, 38, -40, 38, -18)
        .lineTo(38, -13)
        .lineTo(16, -13)
        .bezierCurveTo(15, -25, 10, -29, 0, -29)
        .bezierCurveTo(-14, -29, -18, -19, -18, -8)
        .lineTo(-18, 8)
        .bezierCurveTo(-18, 22, -12, 29, 0, 29)
        .bezierCurveTo(10, 29, 15, 25, 16, 15)
        .closePath();
      break;
    case 'B':
      s.moveTo(-36, -49)
        .lineTo(-36, 49)
        .lineTo(8, 49)
        .bezierCurveTo(27, 49, 38, 42, 38, 25)
        .bezierCurveTo(38, 12, 34, 6, 24, 1)
        .bezierCurveTo(35, -2, 41, -10, 41, -22)
        .bezierCurveTo(41, -41, 29, -49, 10, -49)
        .closePath();
      for (const [y, x] of [
        [20, 15],
        [-19, 18],
      ]) {
        hole()
          .moveTo(-14, y - 11)
          .lineTo(x - 11, y - 11)
          .bezierCurveTo(x - 3, y - 11, x, y - 7, x, y)
          .bezierCurveTo(x, y + 8, x - 3, y + 11, x - 11, y + 11)
          .lineTo(-14, y + 11)
          .closePath();
      }
      break;
    case 'A':
      polygon(s, [-46, -49, -19, 49, 19, 49, 46, -49, 22, -49, 18, -31, -18, -31, -22, -49]);
      polygon(hole(), [-13, -12, 13, -12, 3, 29, -3, 29]);
      break;
    case 'S':
      polygon(
        s,
        [
          -38, 30, -19, 49, 39, 49, 35, 29, -10, 29, -15, 24, -15, 15, -10, 10, 21, 10, 39, -8, 39, -30, 20,
          -49, -40, -49, -36, -29, 11, -29, 16, -24, 16, -15, 11, -10, -21, -10, -38, 7,
        ],
      );
      break;
    case '牛':
      polygon(
        s,
        [
          -9, -52, -9, -15, -52, -15, -52, 2, -9, 2, -9, 22, -28, 22, -37, 9, -53, 16, -33, 48, -16, 45, -20,
          38, -9, 38, -9, 53, 10, 53, 10, 38, 46, 38, 43, 22, 10, 22, 10, 2, 54, 2, 51, -15, 10, -15, 10, -46,
          4, -52,
        ],
      );
      break;
  }
  return s;
}

// Unindexed triangles preserve flat facets. Positions are stored in hundredths
// of a design unit. A word reuses one mesh, including for its entrance.
const chunks = [];
for (const [grade, chroma, bevel, bevelSegments, depth] of grades) {
  const code = grade[0];
  const geo = new T.ExtrudeGeometry(outline(code), {
    depth, bevelSize: bevel, bevelThickness: bevel * 1.22, bevelSegments, curveSegments: 14,
  });
  const pos = geo.attributes.position;
  for (let j = 0; j < pos.count; j++)
    pos.setX(j, pos.getX(j) + pos.getY(j) * (code === '牛' ? .072 : .176));
  geo.center();
  const name = Buffer.from(grade);
  const out = Buffer.alloc(1 + name.length + 7 + 6 * pos.count);
  out[0] = name.length;
  name.copy(out, 1);
  let cursor = out.writeFloatLE(chroma, 1 + name.length);
  cursor = out.writeUInt8(code === 'A' ? 103 : 91, cursor);
  cursor = out.writeUInt16LE(pos.count, cursor);
  // Reflection into Unity's +Z-forward space reverses the winding.
  for (let i = 0; i < pos.count; i += 3) {
    for (const j of [i, i + 2, i + 1]) {
      for (const v of [pos.getX(j), pos.getY(j), -pos.getZ(j)])
        cursor = out.writeInt16LE(Math.round(v * 100), cursor);
    }
  }
  chunks.push(out);
}
fs.writeFileSync(path.resolve(__dirname,'../../Assets/Freeman/Resources/Freeman/RankLetters.bytes'),Buffer.concat(chunks));
