# Deadlock Item Roulette

A [Deadworks](https://deadworks.net) mod for Deadlock that turns the Curiosity Shop into a roulette machine. Pick a department (Weapon, Vitality, Spirit) and a price (800, 1,600, 3,200, 6,400 souls), spin, and keep what lands. Nothing can be sold back. 1% of 3,200 and 6,400 spins come back Corrupted.

![The shop page](docs/shop.png)

**Status:** finished and tested outside the game. It has not run on a live Deadlock server yet. Do the [first run](#first-run-on-a-real-server) before you announce anything.

## Install

1. Set up a [Deadworks server](https://docs.deadworks.net/getting-started/server-admins).
2. Copy `release/ItemRoulette.dll` into the server's `managed/plugins` folder. It loads by itself.

Players need the Deadworks launcher to see the machine. There is nothing else to download: the page uses art that is already in the game. Anyone without the launcher can play from chat with `/roulette weapon 800`.

For several lobbies at once, see [tournament/README.md](tournament/README.md).

## First run on a real server

These depend on the game itself and could not be checked without it. About ten minutes, on an empty server:

1. In the server console: `dw_role_grant <your name> admin`.
2. Pick a hero and type `/roulette_selftest`. Every line should say PASS. It checks prices, net worth, refunds, Corrupted items, imbuing and the item limit.
3. Open the shop. The machine should appear in its place. If the normal shop flickers or stays, set `ReplaceShop` to `false` and have players type `/roulette`.
4. Spin at each price. Look for missing pictures, cut-off text and missing sounds.
5. Try to buy and sell in the normal shop, including quickbuy. Both should be refused.
6. Repeat with a second player.

## Commands

| Command | What it does |
|---|---|
| `/roulette` or `/spin` | Open or close the machine |
| `/roulette weapon 800` | Spin from chat |
| `/scrap <item>` | Throw an item away, for no souls, to free its slot |
| `/roulette_status` | Admins: spins, refunds, who has no launcher |
| `/roulette_selftest` | Admins: check the mod against this version of the game |

In the server console they start with `dw_`, for example `dw_roulette_status`.

## How it plays

- The server decides every result. The reel only shows it.
- Every item that can come up has the same chance. Items you own, items your hero can't use, and active items when you hold four are left out, and greyed out on the page.
- A paid spin always ends with the item or with the souls back. That includes closing the page, dying, swapping hero and leaving.
- Imbue items ask which ability they go into. After 20 seconds the first one that fits is used.
- Deadlock has no Corrupted versions of 800 and 1,600 items, so the 1% only applies to the two higher prices.
- If a card is ever missing from the page, close it and open it again.

## Settings

`configs/RoulettePlugin/RoulettePlugin.jsonc` is written on the first start. `dw_reloadconfig` applies changes.

| Setting | Default | |
|---|---|---|
| `Enabled` | `true` | Switches the whole mod off |
| `ReplaceShop` | `true` | Opening the shop opens the machine |
| `BlockNormalBuying` | `true` | Items only come from the machine |
| `BlockSelling` | `true` | Leave on, or spins can be sold back |
| `RequireShop` | `true` | Spinning needs a shop, the base, or being dead |
| `CorruptedChance` | `0.01` | |
| `ForceCorrupted` | `false` | Testing only |
| `AllowScrap` | `true` | Players may throw items away |
| `SpinSeconds`, `FastSpinSeconds` | `4`, `0.9` | Players can switch to the fast reel |
| `ChooseSeconds` | `20` | Time to pick an ability for an imbue item |
| `BaseItemSlots`, `MaxActiveItems` | `9`, `4` | Flex slots are added on top |
| `AnnounceCorrupted` | `true` | Tell everyone in chat |
| `Sounds` | `true` | |
| `LogSpins` | `true` | Every spin goes to `configs/RoulettePlugin/logs/roulette-DATE.jsonl` |

## After a Deadlock update

`node tools/build-pool.mjs --check` says whether items changed. Without `--check` it rewrites the item list; build and copy the plugin again.

## Working on it

Needs the .NET 10 SDK and a Deadworks install. If it isn't in the default Steam folder, add `-p:DeadworksManaged="<path to game/bin/win64/managed>"` to each command.

```bash
dotnet build src/ItemRoulette -c Release
```

```bash
dotnet test tests/ItemRoulette.Tests
```

`dotnet build src/ItemRoulette -c Release -t:Deploy` builds and copies it to the server in one go.

**Preview.** The page can be opened in a browser without the game. It runs the plugin's real page code through Deadworks' real client script (from the [Deadworks source](https://github.com/Deadworks-net/deadworks)). Only the game's window system is imitated, so fonts and spacing can differ slightly.

```bash
dotnet run -c Release --project preview -- <deadworks source>/client-bootstrap/panorama/scripts/dw_bootstrap.js
```

`node preview/check.mjs <the same path>` clicks through every state and checks what is on screen (needs Playwright).

| Folder | |
|---|---|
| `src/ItemRoulette/Core` | The rules, with no game code |
| `src/ItemRoulette/Ui` | The page |
| `src/ItemRoulette/Game` | Everything that touches Deadlock |
| `mockup.html` | The approved design. Open it through a web server; from a double-click the page is blank |
