// Builds the plugin's item pool from the game's own data. Run it after a Deadlock update:
//   node tools/build-pool.mjs            rebuild src/ItemRoulette/Data/*.json and print what changed
//   node tools/build-pool.mjs --check    only report; exit code 1 if the pool is out of date
import { readFile, writeFile } from 'node:fs/promises';
import { existsSync } from 'node:fs';

const API = 'https://api.deadlock-api.com/v1/assets/items?language=english';
const GAME = 'https://raw.githubusercontent.com/SteamDatabase/GameTracking-Deadlock/master/game/citadel/pak01_dir';
const DATA = new URL('../src/ItemRoulette/Data/', import.meta.url);
const COST = { 1: 800, 2: 1600, 3: 3200, 4: 6400 };
const check = process.argv.includes('--check');

const get = async url => { const r = await fetch(url); if (!r.ok) throw new Error(`${url} -> ${r.status}`); return r.text(); };
const [items, abilitiesVdata, heroesVdata, pak] = await Promise.all([
  get(API).then(JSON.parse), get(`${GAME}/scripts/abilities.vdata`), get(`${GAME}/scripts/heroes.vdata`), get(`${GAME}.txt`)]);

const lf = s => s.replace(/\r\n/g, '\n');
const blocks = text => new Map([...lf(text).matchAll(/^\t(\w+) = \n\t\{\n(.*?)^\t\}\n/gms)].map(m => [m[1], m[2]]));
const field = (block, name) => block.match(new RegExp(`^\\t\\t${name} = (?:panorama:)?"(.*)"`, 'm'))?.[1] ?? '';
const vdata = blocks(abilitiesVdata);

// Every image must really be in the game's files, otherwise players see an empty card.
const files = new Set(lf(pak).split('\n').map(l => l.split(' ')[0].toLowerCase()));
const problems = [];
const image = (path, who) => {
  const p = path.replace('file://{images}/', 'panorama/images/').toLowerCase(), dot = p.lastIndexOf('.');
  if (!path || !(files.has(`${p.slice(0, dot)}_${p.slice(dot + 1)}.vtex_c`) || files.has(`${p}_c`))) problems.push(`${who}: image not in the game files: ${path || '(none)'}`);
  return path;
};

const pool = items
  .filter(i => i.type === 'upgrade' && i.shopable && !i.disabled && ['weapon', 'vitality', 'spirit'].includes(i.item_slot_type) && COST[i.item_tier])
  .map(i => {
    const b = vdata.get(i.class_name);
    if (!b) { problems.push(`${i.class_name}: not in abilities.vdata`); return null; }
    if (i.cost !== COST[i.item_tier]) problems.push(`${i.class_name}: costs ${i.cost}, but tier ${i.item_tier} is ${COST[i.item_tier]}`);
    return {
      id: i.class_name, name: i.name, category: i.item_slot_type, tier: i.item_tier,
      active: !!i.is_active_item, imbue: !!i.imbue, corruptible: /^\t\tm_CorruptedItemInfo = /m.test(b),
      icon: image(field(b, 'm_strShopIconLarge'), i.class_name),
      disabledOn: [...(b.match(/^\t\tm_vecDisabledOnHeroes = \n\t\t\[\n(.*?)^\t\t\]/ms)?.[1] ?? '').matchAll(/"(\w+)"/g)].map(m => m[1]),
    };
  })
  .filter(Boolean)
  .sort((a, b) => a.category.localeCompare(b.category) || a.tier - b.tier || a.name.localeCompare(b.name));

// Names and icons for the "choose an ability" step of imbue items.
const names = new Map(items.filter(i => i.type === 'ability').map(i => [i.class_name, i.name]));
const abilities = {};
for (const [, id] of lf(heroesVdata).matchAll(/ESlot_Signature_[1-4] = "(\w+)"/g)) {
  const b = vdata.get(id), icon = b && field(b, 'm_strAbilityImage');
  if (names.has(id) && icon) abilities[id] = { name: names.get(id), icon };
}

const count = {};
for (const i of pool) (count[`${i.category} ${COST[i.tier]}`] ??= []).push(i);
for (const [k, v] of Object.entries(count)) console.log(`${k.padEnd(14)} ${String(v.length).padStart(3)} items, ${v.filter(i => i.corruptible).length} can be corrupted`);
console.log(`${pool.length} items, ${Object.keys(abilities).length} abilities`);
if (Object.keys(count).length !== 12) problems.push('a category/price has no items at all');
if (problems.length) { console.error('\nPROBLEMS\n  ' + problems.join('\n  ')); process.exit(2); }

const file = new URL('pool.json', DATA);
const old = existsSync(file) ? JSON.parse(await readFile(file, 'utf8')) : [];
const by = l => new Map(l.map(i => [i.id, i])), was = by(old), now = by(pool);
const diff = [
  ...pool.filter(i => !was.has(i.id)).map(i => `added    ${i.name} (${i.category} ${COST[i.tier]})`),
  ...old.filter(i => !now.has(i.id)).map(i => `removed  ${i.name} (${i.category} ${COST[i.tier]})`),
  ...pool.filter(i => was.has(i.id) && JSON.stringify(i) !== JSON.stringify(was.get(i.id))).map(i => `changed  ${i.name}`)];
console.log(diff.length ? `\nCHANGES since the saved pool\n  ${diff.slice(0, 40).join('\n  ')}${diff.length > 40 ? `\n  ...and ${diff.length - 40} more` : ''}` : '\nThe saved pool is up to date.');
if (check) process.exit(diff.length ? 1 : 0);
await writeFile(file, '[\n' + pool.map(i => '  ' + JSON.stringify(i)).join(',\n') + '\n]\n');
await writeFile(new URL('abilities.json', DATA), JSON.stringify(abilities, null, 1) + '\n');
