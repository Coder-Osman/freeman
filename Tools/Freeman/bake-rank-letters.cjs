// Offline bake of the same outlines as the FREEMAN material preview.
// Run with Node and three@0.187.0. No runtime font, tessellator or npm dependency.
const T = require('three');
const fs = require('node:fs');
const path = require('node:path');
const grades = [
  ['D', 0.105, 2.25, 3, 19],
  ['C', 0.18, 3.05, 5, 20],
  ['B', 0.31, 1.95, 5, 17],
  ['A', 0.5, 1.9, 3, 21],
  ['AA', 0.565, 1.9, 3, 23],
  ['AAA', 0.612, 1.9, 2, 22],
  ['S', 0.742, 1.95, 5, 15],
  ['SS', 0.805, 1.95, 5, 16],
  ['SSS', 0.89, 1.95, 5, 17],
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
      // Upright Roman structure. The lower bowl reaches past the upper one.
      s.moveTo(-44, 49)
        .lineTo(2, 49)
        .bezierCurveTo(27, 49, 39, 39, 39, 25)
        .bezierCurveTo(39, 13, 29, 5, 16, 3)
        .bezierCurveTo(34, 1, 44, -8, 44, -22)
        .bezierCurveTo(44, -39, 29, -49, 4, -49)
        .lineTo(-44, -49)
        .lineTo(-44, -42)
        .lineTo(-37, -42)
        .quadraticCurveTo(-29, -42, -29, -36)
        .lineTo(-29, 36)
        .quadraticCurveTo(-29, 42, -37, 42)
        .lineTo(-44, 42)
        .closePath();
      hole()
        .moveTo(-12, 6)
        .lineTo(-12, 37)
        .quadraticCurveTo(-12, 42, -7, 42)
        .lineTo(0, 42)
        .bezierCurveTo(14, 42, 20, 36, 20, 25)
        .bezierCurveTo(20, 13, 13, 6, 0, 6)
        .closePath();
      hole()
        .moveTo(-12, -1)
        .lineTo(1, -1)
        .bezierCurveTo(17, -1, 24, -10, 24, -22)
        .bezierCurveTo(24, -36, 16, -42, 1, -42)
        .lineTo(-6, -42)
        .quadraticCurveTo(-12, -42, -12, -37)
        .closePath();
      break;
    case 'A':
      // Bold math Roman: wedge apex, heavy right diagonal, broad foot serifs.
      polygon(
        s,
        [
          -53, -49, -53, -39, -41, -39, -6, 49, 6, 49, 41, -39, 53, -39, 53, -49, 5, -49, 5, -39, 16,
          -39, 10, -23, -23, -23, -29, -39, -18, -39, -18, -49,
        ],
      );
      polygon(hole(), [-19, -13, 6, -13, -6.5, 20]);
      break;
    case 'S':
      // Blackboard bold: a continuous counter follows the spine. The serifs
      // stay solid so that the two strokes remain legible on a distant wall.
      s.moveTo(34, 42)
        .lineTo(34, 22)
        .bezierCurveTo(34, 14, 28, 14, 25.6, 21)
        .bezierCurveTo(21, 34, 11, 43, -2, 43)
        .bezierCurveTo(-13, 43, -19, 39, -19, 32)
        .bezierCurveTo(-19, 24, -11, 20, 6, 14)
        .bezierCurveTo(27, 6, 39, -3, 39, -21)
        .bezierCurveTo(39, -40, 23, -51, 0, -51)
        .bezierCurveTo(-13, -51, -21, -46, -26, -46)
        .bezierCurveTo(-29, -46, -30, -49, -33, -49)
        .quadraticCurveTo(-38, -49, -38, -42)
        .lineTo(-38, -19)
        .bezierCurveTo(-38, -11, -32, -11, -29.5, -19)
        .bezierCurveTo(-25, -34, -14, -43, 1, -43)
        .bezierCurveTo(12, -43, 20, -39, 20, -30)
        .bezierCurveTo(20, -21, 12, -17, -6, -10)
        .bezierCurveTo(-27, -2, -38, 7, -38, 23)
        .bezierCurveTo(-38, 40, -24, 51, -3, 51)
        .bezierCurveTo(10, 51, 17, 46, 23, 46)
        .bezierCurveTo(26, 46, 27, 49, 29, 49)
        .quadraticCurveTo(34, 49, 34, 42)
        .closePath();
      // Round caps have a larger radius than the bevel, preventing the
      // recessed edge from folding back into itself at either end.
      hole()
        .moveTo(-32, 26)
        .bezierCurveTo(-32, 13, -21, 5, -1, -3)
        .bezierCurveTo(15, -9.4, 23, -15, 23.5, -25)
        .bezierCurveTo(23.8, -30.6, 31.5, -30.6, 31.5, -25)
        .bezierCurveTo(31.5, -12, 22, -1, 2, 7)
        .bezierCurveTo(-14, 13.4, -23.5, 17.5, -24, 26)
        .bezierCurveTo(-24.3, 31.5, -32, 31.5, -32, 26)
        .closePath();
      break;
    case '牛':
      polygon(
        s,
        [
          -9, -52, -9, -15, -52, -15, -52, 2, -9, 2, -9, 22, -28, 22, -37, 9, -53, 16, -33, 48, -16, 45,
          -20, 38, -9, 38, -9, 53, 10, 53, 10, 38, 46, 38, 43, 22, 10, 22, 10, 2, 54, 2, 51, -15, 10,
          -15, 10, -46, 4, -52,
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
    depth,
    bevelSize: bevel,
    bevelThickness: bevel * 1.22,
    bevelSegments,
    curveSegments: 14,
  });
  const pos = geo.attributes.position;
  for (let j = 0; j < pos.count; j++)
    pos.setX(j, pos.getX(j) + pos.getY(j) * (code === '牛' ? 0.09 : code === 'B' ? 0.095 : 0.14));
  geo.center();
  const name = Buffer.from(grade);
  const out = Buffer.alloc(1 + name.length + 7 + 6 * pos.count);
  out[0] = name.length;
  name.copy(out, 1);
  let cursor = out.writeFloatLE(chroma, 1 + name.length);
  cursor = out.writeUInt8(code === 'A' ? 124 : 94, cursor);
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
fs.writeFileSync(
  path.resolve(__dirname, '../../Assets/Freeman/Resources/Freeman/RankLetters.bytes'),
  Buffer.concat(chunks),
);
