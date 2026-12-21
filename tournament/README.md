# Running several lobbies

One Deadworks server runs one match, so four lobbies are four servers. They can share a machine and one copy of the game.

`lobbies.sh` sets that up on a Linux machine with Docker. The script was tested with a stand-in for Docker and its Compose file was validated, but it has not started real servers yet. Try it well before the event.

## What you need

- A Linux server near the players, with Docker and its Compose plugin.
- Memory: plan 4 GB per lobby and 2 GB spare. Watch real use during a test match (`docker stats`) before you commit to a size.
- Disk: about 40 GB for the game, once, and about 1 GB per lobby.
- One open UDP port per lobby, from 27015 up.
- A spare Steam account that has Deadlock. It only downloads the game.

## Set up

Copy this repository to the server, then from this folder:

```bash
./lobbies.sh setup 4
```

Put the Steam login in `lobbies/.env`, then:

```bash
./lobbies.sh up
```

The first start downloads the game and takes a while. When it is done:

```bash
./lobbies.sh check
```

```bash
ADDRESS=<server address> ./lobbies.sh list
```

`list` prints a line per lobby for players to paste into the Deadlock console. Every lobby has its own password and is kept out of the Deadworks server list.

If Steam asks for a code: `cd lobbies && docker compose run --rm lobby1 login`.

## Rules

Edit `RoulettePlugin.jsonc` here, so that every lobby plays by the same ones:

```bash
./lobbies.sh rules
```

```bash
./lobbies.sh all dw_reloadconfig
```

## Event day

1. A Deadlock update can stop Deadworks until its authors release a fix. Look for one the day before, and again that morning.
2. If there is one: `./lobbies.sh update`. This stops all lobbies, so not during matches.
3. If everything works, set `AUTO_UPDATE=0` in `lobbies/.env` and `DEADWORKS_VERSION` to the version you tested, then run `./lobbies.sh up`. Players' games still update by themselves, so undo this if Deadlock updates.
4. `./lobbies.sh check`. Every line should say PASS.
5. Ask players to start the game through the Deadworks launcher. `./lobbies.sh all dw_roulette_status` shows who didn't.
6. Afterwards, `./lobbies.sh spins` collects every spin of every lobby, for disputes and statistics.

## Try this in a rehearsal

- Does the match wait for all players before hero selection, and are the teams right? The roulette does not control that.
- How do casters watch? Deadworks starts servers with SourceTV off.
- How much memory and CPU does a full lobby use?

## Without a machine of your own

Rent one server per lobby from Deadworks and upload `ItemRoulette.dll` and `RoulettePlugin.jsonc` to each. Nothing to install, and it updates itself, but you change every lobby by hand.

On Windows, one Deadworks install can also run several servers at once: start `deadworks.exe` once per lobby with a different `+hostport`.
