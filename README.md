# GTA V Blips

Every GTA V map blip sprite with its name and ID.

Site: https://gtav-blips.airupt.dev

![Blips](docs/screenshot.png)

## Features

- 814 blip sprites, drawn as SVG straight from the game's minimap movie, so they stay sharp at any size.
- The sprite ID for 786 of them.
- Search by name or ID. An exact ID match comes first.
- Click an ID or name to copy it. The search is kept in the URL.

Blips that the game tints at runtime show in their base colour.

## Data

The sprites are exported from a local GTA V install with [CodeWalker.Core](https://github.com/dexyfex/CodeWalker). The exporter reads `minimap.gfx` and parses its SWF tags itself: the exported `radar_*` symbols, the sprites they place, and the shapes with their solid, gradient and bitmap fills. It turns each blip into an SVG. Bitmap fills point into the blip texture sheets from `minimap.ytd`, which are published as PNG. Blips that the game maps to its `blip_shouldnt_exist` placeholder are left out.

Sprite IDs: FiveM documentation. `npm run ids` reads only the ID and name of each blip from it into `export/blip-ids.json`. An ID is shown only when its name matches a sprite in the game files.

## Run

```sh
npm install
cp .env.example .env.local
npm run dev
```

`VITE_DATA_URL` points at the published data folder.

## Export and publish the data

Requires Windows, the .NET 11 SDK, [CodeWalker](https://github.com/dexyfex/CodeWalker) cloned next to this repo (`../CodeWalker`) and GTA V installed. Set `GTAV_DIR` if the game is not in the default Rockstar Launcher folder.

```sh
npm run ids
npm run export
node publish.mjs data stage gtav/blips/v1/
node publish.mjs data stage gtav/blips/v1/ go
```

`publish.mjs` writes every data file under a content-hashed name, plus an `index.json` that maps each name to its file. Without `go` it only reports what is new. With `go` it uploads the new files with a one-year immutable cache, then `index.json` last with a five-minute cache. R2 credentials come from `R2_ENDPOINT`, `R2_ACCESS_KEY_ID`, `R2_SECRET_ACCESS_KEY` and `R2_BUCKET`.

## Deploy

```sh
npm run deploy
```

Builds the site and deploys it as a Cloudflare Worker with static assets.

## License

MIT
