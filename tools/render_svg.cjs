// node render_svg.cjs <sharp folder> <svg dir> <out dir>: each icon's white shape as a 512 px alpha picture (game-icons.net SVGs have a black square behind)
const [,, sharpDir, src, out] = process.argv; const sharp = require(sharpDir), fs = require('fs'), path = require('path');
(async () => { for (const f of fs.readdirSync(src).filter(f => f.endsWith('.svg')))
  await sharp(Buffer.from(fs.readFileSync(path.join(src, f), 'utf8').replace(/<path d="M0 0h512v512H0z"\/>/, '')), {density: 144}).resize(512, 512).png().toFile(path.join(out, f.replace('.svg', '.png'))); })();
