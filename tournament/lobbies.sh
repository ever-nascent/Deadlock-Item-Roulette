#!/usr/bin/env bash
# Several roulette lobbies on one Linux machine. They share one copy of the game; each has its own port and password.
# Needs Docker with the Compose plugin. See README.md next to this file.
set -euo pipefail
cd "$(dirname "$0")"
OUT=lobbies
DLL=${DLL:-../release/ItemRoulette.dll}
usage() {
    cat <<'EOF'
./lobbies.sh setup <count> [first port]   create or change the lobbies (keeps passwords and Steam login)
./lobbies.sh up                           start them (the first start downloads about 35 GB, once)
./lobbies.sh check                        is every lobby running with the roulette loaded?
./lobbies.sh list                         addresses and passwords to hand out
./lobbies.sh all <console command>        run a server command on every lobby, e.g. all dw_roulette_status
./lobbies.sh one <number> <command>       the same on one lobby, e.g. one 2 status
./lobbies.sh rules                        copy RoulettePlugin.jsonc and the plugin to every lobby again
./lobbies.sh update                       stop all, fetch Deadlock and Deadworks updates, start again
./lobbies.sh spins                        collect every lobby's spin log into spins/
./lobbies.sh down                         stop them
EOF
    exit 1
}
die() { echo "$*" >&2; exit 1; }
compose() { docker compose --project-directory "$OUT" -f "$OUT/compose.yaml" "$@"; }
lobbies() { [ -f "$OUT/compose.yaml" ] || die "Run ./lobbies.sh setup <count> first."; awk '/^volumes:/ { exit } /^  lobby[0-9]+:/ { sub(/:.*/, ""); print $1 }' "$OUT/compose.yaml"; }

rules() {
    [ -f "$DLL" ] || die "Plugin not found at $DLL. Build it (see the main README) or set DLL=<path>."
    local l
    for l in $(lobbies); do
        mkdir -p "$OUT/$l/plugins" "$OUT/$l/configs/RoulettePlugin" "$OUT/$l/logs"
        # Renamed into place: a running server reloads the moment it sees the file, so it must never see half of it.
        cp "$DLL" "$OUT/$l/plugins/.new" && mv "$OUT/$l/plugins/.new" "$OUT/$l/plugins/ItemRoulette.dll"
        cp RoulettePlugin.jsonc "$OUT/$l/configs/RoulettePlugin/RoulettePlugin.jsonc"
        [ -f "$OUT/$l/configs/deadworks.jsonc" ] || echo '{ "serverbrowser": { "unlisted": true } }' > "$OUT/$l/configs/deadworks.jsonc"
    done
}

setup() {
    local count=${1:-} first=${2:-27015} i port pass
    [[ $count =~ ^[0-9]+$ && $count -ge 1 && $count -le 40 && $first =~ ^[0-9]+$ && $first -ge 1024 && $((first + count)) -le 65535 ]] || usage
    mkdir -p "$OUT"; chmod 700 "$OUT"
    touch "$OUT/passwords"
    if [ ! -f "$OUT/.env" ]; then
        printf '# A Steam account that owns Deadlock, only used to download the game. Use a spare one.\nSTEAM_USERNAME=\nSTEAM_PASSWORD=\n\nSERVER_MAP=dl_midtown\n\n# "latest" picks up Deadworks fixes on restart. To freeze a version that you tested, put its tag here (like v0.6.8).\nDEADWORKS_VERSION=latest\nAUTO_UPDATE=1\n' > "$OUT/.env"
    fi
    {
        cat <<'EOF'
# Written by lobbies.sh; run "setup" again instead of editing.
name: roulette

x-server: &server
  image: ghcr.io/deadworks-net/deadworks:latest
  restart: unless-stopped
  stop_grace_period: 15s
  env_file: .env
  logging:
    options:
      max-size: "20m"
      max-file: "5"

services:
EOF
        for ((i = 1; i <= count; i++)); do
            port=$((first + i - 1))
            pass=$(awk -v n="lobby$i" '$1 == n { print $2 }' "$OUT/passwords")
            if [ -z "$pass" ]; then
                pass=$(od -An -N4 -tx1 /dev/urandom | tr -d ' \n')
                echo "lobby$i $pass" >> "$OUT/passwords"
            fi
            cat <<EOF
  lobby$i:
    <<: *server
    environment:
      SERVER_NAME: "Item Roulette - Lobby $i"
      SERVER_PORT: "$port"
      SERVER_PASSWORD: "$pass"
    ports:
      - "$port:$port/udp"
    volumes:
      - steam:/steam
      - lobby$i:/data
      - ./lobby$i/plugins:/plugins
      - ./lobby$i/configs:/configs
      - ./lobby$i/logs:/logs
EOF
        done
        echo; echo "volumes:"; echo "  steam:"
        for ((i = 1; i <= count; i++)); do echo "  lobby$i:"; done
    } > "$OUT/compose.yaml.new"
    mv "$OUT/compose.yaml.new" "$OUT/compose.yaml"
    chmod 600 "$OUT/.env" "$OUT/passwords" "$OUT/compose.yaml"
    rules
    echo "$count lobbies ready on UDP ports $first-$((first + count - 1)). Open those ports in the firewall."
    grep -q '^STEAM_USERNAME=.' "$OUT/.env" || echo "Next: put a Steam login in tournament/$OUT/.env, then ./lobbies.sh up"
}

list() {
    local ip l port pass
    ip=${ADDRESS:-<server address>}
    for l in $(lobbies); do
        port=$(awk -v l="  $l:" '$0 == l { on = 1 } on && /SERVER_PORT/ { gsub(/"/, "", $2); print $2; exit }' "$OUT/compose.yaml")
        pass=$(awk -v n="$l" '$1 == n { print $2 }' "$OUT/passwords")
        echo "$l   password $pass; connect $ip:$port"
    done
}

check() {
    local l bad=0 loaded
    for l in $(lobbies); do
        if [ -z "$(compose ps -q --status running "$l" 2>/dev/null)" ]; then echo "FAIL  $l is not running"; bad=1; continue; fi
        # Ask the plugin itself; it answers only when it is loaded.
        loaded=$(compose exec -T "$l" console dw_roulette_status 2>&1 | grep -m1 'Roulette on:' || true)
        if [ -n "$loaded" ]; then echo "PASS  $l  $loaded"; else echo "FAIL  $l runs, but the roulette did not answer (still starting? see: docker logs roulette-$l-1)"; bad=1; fi
    done
    return $bad
}

case "${1:-}" in
    setup) shift; setup "$@" ;;
    up) lobbies >/dev/null; grep -q '^STEAM_USERNAME=.' "$OUT/.env" || die "Put a Steam login in tournament/$OUT/.env first."; compose up -d --remove-orphans ;;
    check) check ;;
    list) list ;;
    all) shift; [ $# -gt 0 ] || usage; for l in $(lobbies); do echo "== $l"; compose exec -T "$l" console "$*" || echo "(no answer)"; done ;;
    one) [ $# -ge 3 ] || usage; n=$2; shift 2; compose exec -T "lobby$n" console "$*" ;;
    rules) rules; echo "Copied. Running lobbies pick up the plugin by themselves; for the rules run: ./lobbies.sh all dw_reloadconfig" ;;
    # All together: the shared game files can only change while no lobby uses them.
    update) lobbies >/dev/null; compose pull; compose down; compose up -d ;;
    spins) mkdir -p spins; for l in $(lobbies); do for f in "$OUT/$l"/configs/RoulettePlugin/logs/*.jsonl; do [ -f "$f" ] && cp "$f" "spins/$l-$(basename "$f")"; done; done; ls spins ;;
    down) lobbies >/dev/null; compose down ;;
    *) usage ;;
esac
