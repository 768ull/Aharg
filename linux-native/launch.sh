#!/usr/bin/env bash
set -euo pipefail

APP_HOME="$(cd -- "$(dirname -- "$0")" && pwd)"
NODE_BIN="$(command -v node || command -v nodejs || true)"
if [[ -z "$NODE_BIN" ]]; then
  echo "Algorithomus precisa do Node.js 18 ou superior."
  echo "Debian/Ubuntu/ChromeOS Linux: sudo apt install nodejs"
  exit 1
fi
if ! "$NODE_BIN" -e 'process.exit(Number(process.versions.node.split(".")[0]) >= 18 ? 0 : 1)'; then
  echo "A versão do Node.js é antiga. Instale Node.js 18 ou superior."
  exit 1
fi

MODE="linux"
for arg in "$@"; do
  [[ "$arg" == "--chromeos" ]] && MODE="chromeos"
done

PORT="\${ALGORITHOMUS_PORT:-41816}"
URL="http://localhost:$PORT/"
STATE_DIR="\${XDG_STATE_HOME:-$HOME/.local/state}/algorithomus"
mkdir -p "$STATE_DIR"
LOG="$STATE_DIR/server.log"

server_ready() {
  "$NODE_BIN" -e 'fetch(process.argv[1]).then(async r=>process.exit(r.ok && (await r.text()).trim()==="ALGORITHOMUS_AHARG_DESKTOP_READY"?0:1)).catch(()=>process.exit(1))' \
    "http://127.0.0.1:$PORT/healthz" >/dev/null 2>&1
}

if ! server_ready; then
  nohup "$NODE_BIN" "$APP_HOME/server.mjs" \
    --site "$APP_HOME/www" \
    --host 127.0.0.1 \
    --port "$PORT" >>"$LOG" 2>&1 </dev/null &
  echo $! > "$STATE_DIR/server.pid"

  READY=0
  for _ in $(seq 1 60); do
    if server_ready; then READY=1; break; fi
    sleep 0.25
  done
  if [[ "$READY" != "1" ]]; then
    echo "O servidor local do Algorithomus não conseguiu iniciar."
    echo "Diagnóstico: $LOG"
    tail -n 40 "$LOG" 2>/dev/null || true
    exit 1
  fi
fi

if [[ "$MODE" == "chromeos" ]]; then
  if command -v xdg-open >/dev/null 2>&1; then
    xdg-open "$URL" >/dev/null 2>&1 &
    echo "Algorithomus para ChromeOS aberto em $URL"
  else
    echo "Servidor pronto. Abra este endereço no ChromeOS: $URL"
  fi
  exit 0
fi

APP_PROFILE="\${XDG_DATA_HOME:-$HOME/.local/share}/algorithomus/chrome-profile"
for browser in google-chrome-stable google-chrome chromium chromium-browser brave-browser; do
  if command -v "$browser" >/dev/null 2>&1; then
    mkdir -p "$APP_PROFILE"
    "$browser" --app="$URL" --user-data-dir="$APP_PROFILE" \
      --no-first-run --disable-infobars >/dev/null 2>&1 &
    exit 0
  fi
done

if command -v xdg-open >/dev/null 2>&1; then
  xdg-open "$URL" >/dev/null 2>&1 &
else
  echo "Servidor pronto. Abra no Chrome/Chromium: $URL"
fi
