const DATA_URL = import.meta.env.VITE_DATA_URL ?? 'https://cdn.airupt.dev/gtav/blips/v1/';

async function fetchJson(url) {
  const res = await fetch(url);
  if (!res.ok) throw new Error(`${res.status} ${url}`);
  return res.json();
}

export async function loadBlips() {
  const index = await fetchJson(`${DATA_URL}index.json?t=${Date.now()}`);
  const data = await fetchJson(DATA_URL + index.blips);
  const sheet = (name) => DATA_URL + index[`sheets/${name}`];
  return data.blips
    .map((b) => ({ ...b, svg: b.svg.replace(/href="sheet:([a-z0-9_]+)"/g, (_, n) => `href="${sheet(n)}"`), hay: `${b.name} ${b.id ?? ''}`.toLowerCase() }))
    .sort((a, b) => (a.id ?? 1e9) - (b.id ?? 1e9) || a.name.localeCompare(b.name));
}
