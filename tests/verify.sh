#!/usr/bin/env bash
#
# WikiTerra — verificación end-to-end reproducible.
#
#   ./tests/verify.sh              # build + tests + smoke HTTP
#   ./tests/verify.sh --unit       # solo build + tests de dominio (rápido)
#   ./tests/verify.sh --no-smoke   # build + tests (integración incluida) sin levantar la web
#   ./tests/verify.sh --keep       # no borra el log del servidor al terminar
#
# Requisitos: dotnet 10 SDK, MariaDB en localhost con la BD `wiki_terra` (root/root)
# y el importador ya ejecutado. Si MariaDB o el backend no están listos, los tests de
# integración se MARCAN COMO SKIP (no fallan) y el script lo dice explícitamente.
#
# Variables de entorno:
#   WIKITERRA_TEST_DB    cadena de conexión para los tests (default: root/root en wiki_terra)
#   WIKITERRA_MEDIA_DIR  carpeta de imágenes (default: src/WikiTerra.Web/wwwroot/media)
#   WIKITERRA_PORT       puerto del smoke server (default: 5199)
#
# Salida: 0 si todo lo ejecutable pasó, 1 en caso contrario. Nunca deja procesos ni
# puertos ocupados: el servidor se arranca en su propio grupo de procesos y se mata
# en un trap de salida.

set -uo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$ROOT"

PORT="${WIKITERRA_PORT:-5199}"
BASE_URL="http://localhost:${PORT}"
LOG_DIR="${TMPDIR:-/tmp}/wikiterra-verify"
SERVER_LOG="${LOG_DIR}/web-server.log"
TEST_LOG="${LOG_DIR}/dotnet-test.log"
mkdir -p "$LOG_DIR"

UNIT_ONLY=0
RUN_SMOKE=1
KEEP_LOG=0
for arg in "$@"; do
  case "$arg" in
    --unit) UNIT_ONLY=1; RUN_SMOKE=0 ;;
    --no-smoke) RUN_SMOKE=0 ;;
    --keep) KEEP_LOG=1 ;;
    -h|--help) sed -n '2,26p' "${BASH_SOURCE[0]}"; exit 0 ;;
    *) echo "Argumento desconocido: $arg (usa --help)"; exit 2 ;;
  esac
done

# ---------------------------------------------------------------- output helpers
if [[ -t 1 ]]; then
  RED=$'\e[31m'; GREEN=$'\033[32m'; YELLOW=$'\e[33m'; BLUE=$'\e[34m'; BOLD=$'\e[1m'; OFF=$'\e[0m'
else
  RED=""; GREEN=""; YELLOW=""; BLUE=""; BOLD=""; OFF=""
fi

step()  { printf '\n%s==> %s%s\n' "$BLUE$BOLD" "$*" "$OFF"; }
ok()    { printf '%s  ok  %s%s\n' "$GREEN" "$*" "$OFF"; }
warn()  { printf '%s  !!  %s%s\n' "$YELLOW" "$*" "$OFF"; }
fail()  { printf '%s FAIL %s%s\n' "$RED" "$*" "$OFF"; }

FAILURES=0
SERVER_PID=""

fail_msg() { FAILURES=$((FAILURES + 1)); fail "$*"; }

# ---------------------------------------------------------------- server lifecycle
# True when nothing is listening on the port. Tries the same tools in the same order as
# stop_server, so the check agrees with the cleanup that runs after it.
port_is_free() {
  local port="$1"
  if command -v fuser >/dev/null 2>&1; then
    ! fuser "${port}/tcp" >/dev/null 2>&1
  elif command -v ss >/dev/null 2>&1; then
    ! ss -H -ltn "sport = :${port}" 2>/dev/null | grep -q .
  elif command -v lsof >/dev/null 2>&1; then
    ! lsof -nP -iTCP:"${port}" -sTCP:LISTEN >/dev/null 2>&1
  else
    return 0   # sin herramientas de inspección: no se puede afirmar lo contrario
  fi
}

# Kills the smoke server (whole process group) and frees the port. Idempotent: safe to call
# twice (once from the summary and again from the EXIT trap).
stop_server() {
  if [[ -n "$SERVER_PID" ]] && kill -0 "$SERVER_PID" 2>/dev/null; then
    kill -TERM "-$SERVER_PID" 2>/dev/null || kill -TERM "$SERVER_PID" 2>/dev/null
    for _ in $(seq 1 40); do
      kill -0 "$SERVER_PID" 2>/dev/null || break
      sleep 0.25
    done
    kill -KILL "-$SERVER_PID" 2>/dev/null || kill -KILL "$SERVER_PID" 2>/dev/null
    wait "$SERVER_PID" 2>/dev/null
  fi
  SERVER_PID=""

  # Backstop: anything else still holding the port (a re-spawned child, a stale run).
  if ! port_is_free "$PORT"; then
    if command -v fuser >/dev/null 2>&1; then
      fuser -k "${PORT}/tcp" >/dev/null 2>&1 || true
    elif command -v lsof >/dev/null 2>&1; then
      lsof -t -iTCP:"${PORT}" -sTCP:LISTEN 2>/dev/null | xargs -r kill -TERM 2>/dev/null || true
    fi
    for _ in $(seq 1 20); do
      port_is_free "$PORT" && break
      sleep 0.25
    done
  fi
}

# ---------------------------------------------------------------- cleanup
cleanup() {
  local code=$?
  stop_server
  if [[ $KEEP_LOG -eq 0 && $code -eq 0 ]]; then
    rm -f "$SERVER_LOG"
  else
    [[ -f "$SERVER_LOG" ]] && warn "log del servidor: $SERVER_LOG"
  fi
  [[ -f "$TEST_LOG" ]] && warn "log de tests:      $TEST_LOG"
  exit $code
}
trap cleanup EXIT INT TERM

# ---------------------------------------------------------------- environment probe
step "Entorno"
printf '  repo:     %s\n' "$ROOT"
printf '  dotnet:   %s\n' "$(dotnet --version 2>/dev/null || echo 'NO ENCONTRADO')"
printf '  solución: %s\n' "$([[ -f WikiTerra.slnx ]] && echo WikiTerra.slnx || echo 'WikiTerra.sln FALTA')"

if command -v mariadb >/dev/null 2>&1 || command -v mysql >/dev/null 2>&1; then
  MYSQL_CLI="$(command -v mariadb || command -v mysql)"
  TABLES=$("$MYSQL_CLI" -u root -proot wiki_terra -N -B -e "SHOW TABLES" 2>/dev/null | wc -l | tr -d ' ')
  if [[ "${TABLES:-0}" -gt 0 ]]; then
    COUNTS=$("$MYSQL_CLI" -u root -proot wiki_terra -N -B -e \
      "SELECT CONCAT('bosses=',(SELECT COUNT(*) FROM bosses),
                     ' items=',(SELECT COUNT(*) FROM items),
                     ' enemies=',(SELECT COUNT(*) FROM enemies),
                     ' search=',(SELECT COUNT(*) FROM search_entries))" 2>/dev/null)
    ok "MariaDB wiki_terra: ${TABLES} tablas · ${COUNTS}"
  else
    warn "MariaDB wiki_terra sin tablas (importador no ejecutado): los tests de integración se omitirán"
  fi
else
  warn "cliente mariadb/mysql no encontrado: no se pueden comprobar los conteos de la BD"
fi

MEDIA_DIR="${WIKITERRA_MEDIA_DIR:-src/WikiTerra.Web/wwwroot/media}"
if [[ -d "$MEDIA_DIR" ]]; then
  ok "media: $(find "$MEDIA_DIR" -type f \( -name '*.png' -o -name '*.gif' -o -name '*.jpg' -o -name '*.webp' \) 2>/dev/null | wc -l | tr -d ' ') imágenes en $MEDIA_DIR"
else
  warn "media: $MEDIA_DIR no existe todavía"
fi

# ---------------------------------------------------------------- 1. build
step "1/4 · Build"
if dotnet build WikiTerra.slnx -v quiet --nologo > "$LOG_DIR/build.log" 2>&1; then
  ok "dotnet build WikiTerra.slnx"
else
  fail_msg "dotnet build falló — ver $LOG_DIR/build.log"
  tail -30 "$LOG_DIR/build.log"
  exit 1
fi

if [[ -f WikiTerra.sln ]]; then
  dotnet build WikiTerra.sln -v quiet --nologo > /dev/null 2>&1 \
    && ok "dotnet build WikiTerra.sln" \
    || warn "WikiTerra.sln no compila (la solución real es WikiTerra.slnx)"
fi

# ---------------------------------------------------------------- 2. tests
step "2/4 · Tests"
TEST_FILTER=""
[[ $UNIT_ONLY -eq 1 ]] && TEST_FILTER='--filter "Category!=Integration&Category!=Media&Category!=Smoke"'

# shellcheck disable=SC2086
if eval dotnet test tests/WikiTerra.Tests --no-build $TEST_FILTER \
      --logger "'console;verbosity=normal'" > "$TEST_LOG" 2>&1; then
  SUMMARY="$(grep -E '^(Total tests|     Passed|     Failed|    Skipped)' "$TEST_LOG" | tr -s ' ' | tr '\n' ' ')"
  ok "dotnet test ·${SUMMARY}"
else
  fail_msg "dotnet test falló"
  grep -E '^\s+(Failed|error)' "$TEST_LOG" | head -25
fi

# `grep -c` imprime "0" y sale con 1 cuando no hay coincidencias: sin el `head -n1` el
# `|| echo 0` duplicaba el valor ("0\n0") y el [[ -gt ]] de abajo abortaba por aritmética.
SKIPPED="$(grep -cE '^\s+Skipped WikiTerra' "$TEST_LOG" 2>/dev/null | head -n1)"
SKIPPED="${SKIPPED:-0}"
if [[ "$SKIPPED" -gt 0 ]]; then
  warn "$SKIPPED tests omitidos:"
  grep -E '^\s+Skipped WikiTerra' "$TEST_LOG" | sed 's/^ */    /' | head -5
  [[ "$SKIPPED" -gt 5 ]] && printf '    ... (%s más)\n' "$((SKIPPED - 5))"
fi

# ---------------------------------------------------------------- 3. smoke HTTP
if [[ $RUN_SMOKE -eq 1 ]]; then
  step "3/4 · Smoke HTTP en $BASE_URL"

  if command -v fuser >/dev/null 2>&1 && fuser "${PORT}/tcp" >/dev/null 2>&1; then
    warn "puerto $PORT ocupado, se libera antes de arrancar"
    fuser -k "${PORT}/tcp" >/dev/null 2>&1 || true
    sleep 1
  fi

  # setsid da al servidor su propio grupo de procesos: el trap puede matarlo entero.
  setsid dotnet run --project src/WikiTerra.Web --no-build \
      --urls "$BASE_URL" --environment Development > "$SERVER_LOG" 2>&1 &
  SERVER_PID=$!

  # Sonda de readiness. curl ya escribe "000" en -w cuando falla, así que un `|| echo 000`
  # concatenaba "000000" y el servidor nunca se daba por listo (el smoke se omitía en
  # silencio). Además el arranque en frío tarda ~5 s: 3 s de timeout era demasiado justo.
  probe_code() {
    local out rc
    out=$(curl -s -o /dev/null -w '%{http_code}' --max-time 10 "$BASE_URL/" 2>/dev/null)
    rc=$?
    if [[ $rc -ne 0 || -z "$out" ]]; then printf '000'; else printf '%s' "$out"; fi
  }

  READY=0
  for _ in $(seq 1 120); do   # ~120s
    if ! kill -0 "$SERVER_PID" 2>/dev/null; then
      fail_msg "el servidor murió al arrancar (ver $SERVER_LOG)"
      tail -25 "$SERVER_LOG"
      break
    fi
    code=$(probe_code)
    if [[ "$code" == "200" ]]; then READY=1; break; fi
    sleep 1
  done

  if [[ $READY -eq 1 ]]; then
    ok "servidor listo (pid $SERVER_PID)"

    check_route() {
      local path="$1" expected="${2:-200}" body_marker="${3:-}"
      local out code body rc
      out=$(curl -s -w '\n%{http_code}' --max-time 30 "$BASE_URL$path" 2>/dev/null)
      rc=$?
      code=$(printf '%s' "$out" | tail -n1)
      # Sin `|| echo 000`: eso concatenaba el "000" que curl ya escribe y rompía el ==.
      if [[ $rc -ne 0 || -z "$code" ]]; then code="000"; fi
      body=$(printf '%s' "$out" | sed '$d')
      if [[ "$code" != "$expected" ]]; then
        fail_msg "$path -> HTTP $code (esperado $expected)"
        return
      fi
      # Here-string en vez de `printf | grep -q`: con `set -o pipefail`, `grep -q` cierra
      # el pipe al primer match, `printf` recibe SIGPIPE (141) y el pipeline se daba por
      # fallido AUNQUE hubiera match (fallo intermitente en el detalle del jefe).
      if [[ -n "$body_marker" ]] && ! grep -qiF -- "$body_marker" <<< "$body"; then
        fail_msg "$path -> 200 pero sin el texto \"$body_marker\""
        return
      fi
      if [[ -n "$body_marker" ]]; then
        ok "$path -> $code (contiene \"$body_marker\")"
      else
        ok "$path -> $code"
      fi
    }

    check_route "/" 200
    check_route "/jefes" 200 "Eye of Cthulhu"
    check_route "/jefes/eye-of-cthulhu" 200 "Eye of Cthulhu"
    check_route "/items" 200
    check_route "/enemigos" 200
    check_route "/calculadora" 200
    check_route "/progreso" 200

    # Cifras de vida reales en el HTML del detalle. La UI está en español y agrupa los miles
    # ("2.800"), así que se aceptan ambas grafías: el valor es el contrato, el separador no.
    DETAIL_BODY=$(curl -s --max-time 30 "$BASE_URL/jefes/eye-of-cthulhu")
    for value in 2800 3640 4641; do
      # 2800 -> 2.800 sin bucles en sed (el patrón :a/ta podía colgarse).
      BG=""
      printf -v PRE "%d" "${value%???}"
      [[ -n "$PRE" ]] && BG="${PRE}."
      # Here-string: ver el comentario de check_route sobre pipefail + grep -q.
      if grep -qF -- "$value" <<< "$DETAIL_BODY" ||
         grep -qF -- "${BG}${value: -3}" <<< "$DETAIL_BODY"; then
        ok "/jefes/eye-of-cthulhu muestra vida $value"
      else
        fail_msg "/jefes/eye-of-cthulhu no muestra la vida $value"
      fi
    done

    # Una imagen del caché local servida por /media.
    MEDIA_FILE=$(find "$MEDIA_DIR" -type f -name '*Eye of Cthulhu*' 2>/dev/null | head -1)
    [[ -z "$MEDIA_FILE" ]] && MEDIA_FILE=$(find "$MEDIA_DIR" -type f 2>/dev/null | head -1)
    if [[ -n "$MEDIA_FILE" ]]; then
      REL="${MEDIA_FILE#"$MEDIA_DIR"/}"
      ENCODED=$(python3 -c 'import sys,urllib.parse; print("/".join(urllib.parse.quote(p, safe="") for p in sys.argv[1].split("/")))' "$REL" 2>/dev/null || printf '%s' "$REL")
      code=$(curl -s -o /dev/null -w '%{http_code}' --max-time 10 "$BASE_URL/media/$ENCODED")
      if [[ "$code" == "200" ]]; then
        ok "/media/$REL -> 200"
      else
        fail_msg "/media/$REL -> HTTP $code"
      fi
    else
      warn "no hay imágenes en $MEDIA_DIR: se omite la comprobación de /media"
    fi

    # Ahora que hay servidor, se ejecutan los tests de humo (mismo binario).
    # WIKITERRA_BASE_URL lo consume el fixture; el atributo [SmokeFact] se evalúa al
    # descubrir los tests en ESTE proceso, así que aquí sí se ejecutan (en la pasada
    # anterior se omitieron por no haber URL, pero la DLL no se recompila: --no-build).
    step "3b/4 · Tests de humo HTTP (xunit)"
    SMOKE_LOG="$LOG_DIR/smoke-test.log"
    if WIKITERRA_BASE_URL="$BASE_URL" dotnet test tests/WikiTerra.Tests --no-build \
         --filter "Category=Smoke" --logger "console;verbosity=normal" \
         > "$SMOKE_LOG" 2>&1; then
      if grep -q "No test matches the given testcase filter" "$SMOKE_LOG"; then
        fail_msg "la suite de humo no se descubrió (filtro Category=Smoke sin coincidencias)"
      else
        ok "suite de humo HTTP verde · $(grep -E '^(Total tests|     Passed|    Skipped|     Failed)' "$SMOKE_LOG" | tr -s ' ' | tr '\n' ' ')"
        grep -E '^\s+Skipped ' "$SMOKE_LOG" | head -3 | sed 's/^ */    /'
      fi
    else
      fail_msg "la suite de humo HTTP falló — ver $SMOKE_LOG"
      grep -E '^\s+(Failed |error)' "$SMOKE_LOG" | head -15
    fi
  elif [[ $READY -ne 1 ]]; then
    # Sin el guardia por FAILURES: un fallo anterior no debe ocultar el diagnóstico del smoke.
    fail_msg "el servidor no respondió 200 en $BASE_URL/ en 120s"
    tail -25 "$SERVER_LOG"
  fi
else
  step "3/4 · Smoke HTTP (omitido con --no-smoke/--unit)"
fi

# ---------------------------------------------------------------- 4. resumen
step "4/4 · Resumen"

# El puerto del smoke server debe quedar libre SIEMPRE, incluso si algo falló arriba.
# stop_server es idempotente, así que el trap EXIT puede volver a llamarlo sin efecto.
stop_server
if port_is_free "$PORT"; then
  ok "puerto $PORT libre"
else
  fail_msg "el puerto $PORT sigue ocupado tras el cleanup"
fi

if [[ $FAILURES -eq 0 ]]; then
  ok "Todo verde."
  exit 0
fi
fail "$FAILURES comprobación(es) fallida(s)."
exit 1
