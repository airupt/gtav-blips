import fs from 'node:fs/promises';

const SOURCE = 'https://raw.githubusercontent.com/citizenfx/fivem-docs/master/content/docs/game-references/blips.md';

const res = await fetch(SOURCE);
if (!res.ok) throw new Error(`${res.status} ${SOURCE}`);
const text = await res.text();
const ids = {};
for (const m of text.matchAll(/<strong>(\d+)<\/strong><br>(radar_[a-z0-9_]+)<\/span>/g)) ids[m[2]] = Number(m[1]);
await fs.writeFile('export/blip-ids.json', `${JSON.stringify(ids, null, 1)}\n`);
console.log(`ids ${Object.keys(ids).length}`);
