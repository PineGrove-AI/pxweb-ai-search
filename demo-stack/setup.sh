#!/usr/bin/env bash
# Starts PxWeb with AI search, and sets it up on the first start. setup.cmd is the same for Windows.
# Safe to run again at any time: it only does what is not done yet.
#
#   ./setup.sh                        start, and set up what isn't yet
#   ./setup.sh reindex [--fresh]      restart PxWebApi and update both searches (README.md, "Updating search")
#
# In a terminal, the first start asks where the tables are and which models to use, and checks the answers.
# Later starts show what runs, and a menu.
#
#   1. Makes .env from .env.example, with the answers, and makes the secrets.
#   2. Downloads the images that aren't there yet.
#   3. Starts the stack and waits until it is healthy.
#   4. Makes the knowledge base's folder and API key for the AI search (first start only).
#   5. Indexes the tables for AI search (a few minutes): on the first start, and when .env has other
#      data or models than last time.
#   6. Tries one AI search, and prints where everything is.
set -euo pipefail
cd "$(dirname "$0")"
umask 077
# No adverts from Docker under its error messages.
export DOCKER_CLI_HINTS=false

step() { printf '\n== %s\n' "$1"; }
stop() { printf '\n%s\n' "$1" >&2; exit 1; }

# get NAME: its value in .env, or nothing.
get() { sed -n "s/^$1=//p" "${2:-.env}" | tail -n 1 | tr -d '\r'; }

# put NAME VALUE: sets it in .env. awk, not sed, so the value can have any characters.
put() {
    local temporary
    temporary=$(mktemp .env.XXXXXX)
    NAME=$1 VALUE=$2 awk '
        index($0, ENVIRON["NAME"] "=") == 1 { if (!found) print ENVIRON["NAME"] "=" ENVIRON["VALUE"]; found = 1; next }
        { print }
        END { if (!found) print ENVIRON["NAME"] "=" ENVIRON["VALUE"] }' .env > "$temporary"
    mv "$temporary" .env
}

# put_value NAME VALUE: as put, in single quotes when docker compose would read it otherwise ($, #, spaces).
put_value() {
    case $2 in
        *[!A-Za-z0-9_./:@+=,-]*) put "$1" "'$(printf '%s' "$2" | sed "s/'/\\\\'/g")'" ;;
        *) put "$1" "$2" ;;
    esac
}

secret() { od -An -N24 -tx1 /dev/urandom | tr -d ' \n'; }

ask() { local answer; read -r -p "$1${2:+ [$2]}: " answer; printf '%s' "${answer:-$2}"; }
ask_secret() { local answer; read -r -s -p "$1: " answer; echo >&2; printf '%s' "$answer"; }

# PxWebApi is restarted first: with PX files, only then does it notice a language's first or last file.
reindex() {
    docker compose restart pxweb-api
    docker compose up -d --wait --wait-timeout 3600 || stop 'PxWebApi did not start. See: docker compose logs --tail 50 pxweb-api'
    exec docker compose run --rm -T setup reindex "$@"
}

# docker compose for checking the first start's answers. compose.yml requires MODELS_API_KEY, which .env only
# has once the models are chosen; the checks don't use it, so a stand-in lets docker compose read the project.
check_compose() { MODELS_API_KEY=unused docker compose "$@"; }

# check_cnmm HOST PORT DATABASE SCHEMA USER PASSWORD: connects from the stack's network as PxWebApi will, and
# says what is missing. psql from the knowledge base's PostgreSQL image, which the stack has anyway.
check_cnmm() {
    local result tables temporary replica services
    # A database that is a service of this stack itself (such as demo-stack/dev/compose.cnmm.yml's) has to run first.
    # Not piped into grep -q, which stops reading early: with pipefail, that would count as a failure.
    services=$(check_compose config --services 2> /dev/null) || true
    if grep -qx "$1" <<< "$services"; then
        check_compose up -d --wait --quiet-pull "$1" > /dev/null 2>&1 || { echo "The service $1 did not start."; return 1; }
    fi
    result=$(PGHOST=$1 PGPORT=$2 PGDATABASE=$3 PGUSER=$5 PGPASSWORD=$6 PGCONNECT_TIMEOUT=10 \
        check_compose run --rm --no-deps -T --quiet-pull --entrypoint psql \
        -e PGHOST -e PGPORT -e PGDATABASE -e PGUSER -e PGPASSWORD -e PGCONNECT_TIMEOUT \
        kb-postgres -X -q -t -A -v ON_ERROR_STOP=1 -v schema="$4" <<'SQL'
select (select count(*) from information_schema.tables where table_schema = :'schema'
          and lower(table_name) in ('maintable', 'contents', 'subtable', 'metabaseinfo', 'datastorage')),
       has_database_privilege(current_database(), 'TEMPORARY'), pg_is_in_recovery();
SQL
    ) || return 1
    IFS='|' read -r tables temporary replica <<< "$result"
    if [ "$tables" != 5 ]; then
        echo "The login sees $tables of the 5 CNMM tables PxWeb reads first in the schema $4 (MainTable, Contents,"
        echo 'SubTable, MetabaseInfo, DataStorage): another schema, or the login may not read them.'
        return 1
    fi
    [ "$temporary" = t ] || { echo "The login may not make temporary tables (PostgreSQL's TEMPORARY privilege)."; return 1; }
    [ "$replica" = f ] || { echo 'This is a read-only replica, where nobody can make temporary tables.'; return 1; }
    echo 'Connected: the CNMM tables are there, and the login may make temporary tables.'
}

# check_models URL KEY MODELS [1]: whether the API at URL (without /v1) takes the key, called from Docker
# as AI search will. With 1, the models must be in its list.
check_models() {
    CHECK_URL=$1 CHECK_KEY=$2 CHECK_MODELS=$3 CHECK_STRICT=${4:-} check_compose run --rm --no-deps -T --quiet-pull --interactive=false \
        -e CHECK_URL -e CHECK_KEY -e CHECK_MODELS -e CHECK_STRICT setup check-models
}

ask_data() {
    local choice=1 host port database schema user password
    [ "$(get DATA_SOURCE)" != CNMM ] || choice=2
    printf '\nWhere are the tables?\n  1  PX files, in px/\n  2  A CNMM database in PostgreSQL\n'
    if [ "$(ask 'Choose' "$choice")" != 2 ]; then
        put DATA_SOURCE PX
        return
    fi
    # What .env has first; on another try, what was typed last.
    host=$(get CNMM_HOST) port=$(get CNMM_PORT) database=$(get CNMM_DATABASE) schema=$(get CNMM_SCHEMA) user=$(get CNMM_USER)
    while :; do
        host=$(ask 'Database server, as Docker reaches it (not localhost)' "$host")
        [ -n "$host" ] || stop 'No database server given.'
        port=$(ask 'Port' "$port")
        database=$(ask 'Database' "$database")
        schema=$(ask 'Schema with the CNMM tables' "$schema")
        user=$(ask 'Login for PxWeb' "$user")
        password=$(ask_secret 'Its password')
        echo 'Checking the database ...'
        check_cnmm "$host" "$port" "$database" "$schema" "$user" "$password" && break
        [ "$(ask 'Try again? (y/n)' y)" = y ] || stop 'Run setup again when the database is ready.'
    done
    put DATA_SOURCE CNMM
    put_value CNMM_HOST "$host"
    put_value CNMM_PORT "$port"
    put_value CNMM_DATABASE "$database"
    put_value CNMM_SCHEMA "$schema"
    put_value CNMM_USER "$user"
    put_value CNMM_PASSWORD "$password"
}

OPENAI_URL=https://api.openai.com

ask_models() {
    local choice=1 key url chat embedding rerank models
    [ "$(get MODELS_BASE_URL)" = "$OPENAI_URL" ] || choice=2
    printf '\nWhich language models?\n  1  OpenAI\n  2  Your own, behind an OpenAI-compatible API\n'
    if [ "$(ask 'Choose' "$choice")" != 2 ]; then
        # The models .env names, if they are OpenAI's.
        chat=gpt-4.1-mini embedding=text-embedding-3-large
        [ "$choice" = 2 ] || chat=$(get MODELS_CHAT) embedding=$(get MODELS_EMBEDDING)
        while :; do
            key=$(ask_secret 'OpenAI API key (sk-...)')
            [ -n "$key" ] || stop 'No OpenAI API key given.'
            echo 'Checking the key ...'
            check_models "$OPENAI_URL" "$key" "$chat $embedding" 1 && break
            [ "$(ask 'Try again? (y/n)' y)" = y ] || stop 'Run setup again with a key that works.'
        done
        put MODELS_BASE_URL "$OPENAI_URL"
        put_value MODELS_API_KEY "$key"
        put_value MODELS_CHAT "$chat"
        put MODELS_CHAT_THINKING ''
        put_value MODELS_EMBEDDING "$embedding"
        put MODELS_EMBEDDING_DIMENSIONS 1024
        put MODELS_RERANK none
        return
    fi
    url='' chat=chat embedding=embedding rerank=rerank
    [ "$choice" != 2 ] || url=$(get MODELS_BASE_URL) chat=$(get MODELS_CHAT) embedding=$(get MODELS_EMBEDDING) rerank=$(get MODELS_RERANK)
    while :; do
        url=$(ask 'Its address, without /v1 (not localhost)' "$url")
        url=${url%/}
        url=${url%/v1}
        [ -n "$url" ] || stop 'No address given.'
        key=$(ask_secret 'Its API key')
        chat=$(ask 'Its chat model' "$chat")
        embedding=$(ask 'Its embedding model, which gives 1,024 numbers' "$embedding")
        rerank=$(ask 'Its reranker (none if it has none)' "$rerank")
        echo 'Checking the API ...'
        models="$chat $embedding"
        [ "$rerank" = none ] || models="$models $rerank"
        check_models "$url" "$key" "$models" && break
        [ "$(ask 'Try again? (y/n)' y)" = y ] || stop 'Run setup again when the API answers.'
    done
    put_value MODELS_BASE_URL "$url"
    put_value MODELS_API_KEY "$key"
    put_value MODELS_CHAT "$chat"
    put MODELS_CHAT_THINKING false
    put_value MODELS_EMBEDDING "$embedding"
    put MODELS_EMBEDDING_DIMENSIONS ''
    put_value MODELS_RERANK "$rerank"
}

# What runs, and what to do next. Returns to go on with setup; the other choices end here.
menu() {
    local url running= services
    url=$(get PUBLIC_URL)
    echo
    services=$(docker compose ps --status running --services 2> /dev/null) || true
    if grep -qx search-api <<< "$services"; then
        running=1
        echo "Running: PxWeb at ${url:-http://localhost:8080}"
    else
        echo 'Stopped.'
    fi
    if [ "$(get DATA_SOURCE)" = CNMM ]; then
        echo "Data: the CNMM database $(get CNMM_DATABASE) at $(get CNMM_HOST)"
    else
        echo 'Data: the PX files in px/'
    fi
    if [ "$(get MODELS_BASE_URL)" = "$OPENAI_URL" ]; then
        echo "Models: OpenAI ($(get MODELS_CHAT), $(get MODELS_EMBEDDING))"
    else
        echo "Models: $(get MODELS_CHAT) and $(get MODELS_EMBEDDING) at $(get MODELS_BASE_URL)"
    fi
    [ -z "$running" ] || docker compose run --rm --no-deps -T --interactive=false setup status 2> /dev/null || true
    printf '\n  1  Start, and check everything (also after changing .env)\n  2  Update search now\n'
    printf '  3  Change the data\n  4  Change the models\n  5  Stop\n  q  Quit\n'
    case $(ask 'Choose' 1) in
        1) ;;
        2) reindex ;;
        3) ask_data ;;
        4) ask_models ;;
        5) exec docker compose stop ;;
        q | Q) exit 0 ;;
        *) stop 'No such choice.' ;;
    esac
}

case ${1:-} in
    '') ;;
    reindex)
        [ -f .env ] || stop 'Run ./setup.sh first.'
        shift
        reindex "$@"
        ;;
    *) stop "Unknown command: $1. Use ./setup.sh, or ./setup.sh reindex [--fresh]." ;;
esac

# --- Docker ------------------------------------------------------------------------------------

step 'Checking Docker'
command -v docker > /dev/null || stop 'Docker was not found. Install Docker Engine with the Compose plugin, and run this again.'
docker info > /dev/null 2>&1 || stop "Docker is not running, or $(id -un) may not use it. Start it, or run this as a user in the docker group."
docker compose version > /dev/null 2>&1 || stop 'docker compose is missing: install the Compose plugin.'
echo "Docker $(docker info --format '{{.ServerVersion}}'), Compose $(docker compose version --short)"

# --- 1. .env -----------------------------------------------------------------------------------

step 'Settings (.env)'
first_run=
if [ ! -f .env ]; then
    first_run=1
    tr -d '\r' < .env.example > .env
    echo 'Made .env from .env.example.'
fi

for name in KB_DB_PASSWORD KB_STORAGE_ACCESS_KEY KB_STORAGE_SECRET_KEY PXWEBAPI_ADMIN_KEY REINDEX_KEY; do
    [ -n "$(get "$name")" ] || put "$name" "$(secret)"
done
# In a terminal: the questions on the first start, the menu after that.
if [ -t 0 ] && [ -t 1 ]; then
    if [ -n "$first_run" ]; then
        ask_data
        ask_models
    elif [ -n "$(get KB_API_KEY)" ]; then
        menu
    fi
fi

[ -n "$(get MODELS_BASE_URL)" ] && [ -n "$(get MODELS_CHAT)" ] && [ -n "$(get MODELS_EMBEDDING)" ] ||
    stop 'MODELS_BASE_URL, MODELS_CHAT and MODELS_EMBEDDING are needed in .env (README.md, "The models").'
if [ -z "$(get MODELS_API_KEY)" ]; then
    [ -t 0 ] || stop 'There is no MODELS_API_KEY in .env.'
    read -r -s -p "API key for $(get MODELS_BASE_URL): " key && echo
    [ -n "$key" ] || stop 'No API key given. Put it in .env (MODELS_API_KEY=...) or run this again.'
    put_value MODELS_API_KEY "$key"
    echo 'Saved the API key in .env.'
fi

data_source=$(get DATA_SOURCE)
cnmm_host=$(get CNMM_HOST)
case ${data_source:-PX} in
    PX) ;;
    CNMM)
        [ -n "$cnmm_host" ] && [ -n "$(get CNMM_PASSWORD)" ] ||
            stop 'DATA_SOURCE=CNMM needs your database'"'"'s address and password in .env: CNMM_HOST and CNMM_PASSWORD (README.md, "A CNMM database").'
        ;;
    *) stop 'DATA_SOURCE in .env must be PX or CNMM.' ;;
esac
mkdir -p px catalogue
if [ "${data_source:-PX}" = PX ] && [ -z "$(find px -type f -iname '*.px' -print -quit)" ]; then
    stop 'There are no PX files in px/ yet. Put yours there, in folders for subjects (README.md, "Your own PX files"),
or set DATA_SOURCE=CNMM in .env for a database (README.md, "A CNMM database"). Then run this again.'
fi
# PxWebApi isn't root in its container: it writes its menu next to the PX files, and reads the rest.
chmod -R a+rX px pxweb setup catalogue 2> /dev/null || true
chmod a+rwx px 2> /dev/null || true

# --- 2. Images ---------------------------------------------------------------------------------

step 'Images'
images=$(docker compose --profile setup config --images | sort -u) ||
    stop 'docker compose could not read docker-compose.yml with .env (see the message above).'
missing() {
    for image in $images; do
        docker image inspect "$image" > /dev/null 2>&1 || echo "$image"
    done
}
# servers IMAGE: where it is downloaded from.
servers() {
    case $1 in
        ghcr.io/*) echo 'ghcr.io and pkg-containers.githubusercontent.com' ;;
        docker.io/*) echo 'auth.docker.io, registry-1.docker.io and production.cloudfront.docker.com' ;;
        *) echo "${1%%/*}" ;;
    esac
}
for image in $(missing); do
    echo "Downloading $image ..."
    docker pull "$image" || stop "$image could not be downloaded: see the message above.
Docker needs access to $(servers "$image").
Behind a web proxy, set it up in Docker too. If it is your own registry and needs a login, run docker login.
Then run this again."
done
echo 'All images are there.'

# --- 3. Start ----------------------------------------------------------------------------------

step 'Starting (the first start takes a few minutes: PxWebApi indexes its tables)'
# PxWebApi first: Docker starts it again when it fails, and "up --wait" would go on waiting. It has an hour,
# as its health check has for a first start (PXWEBAPI_WAIT_SECONDS in the environment changes that).
wait_seconds=${PXWEBAPI_WAIT_SECONDS:-3600}
why=''
pxwebapi_started() {
    local container restarts state deadline=$((SECONDS + wait_seconds))
    docker compose up -d pxweb-api || return 1
    container=$(docker compose ps -q pxweb-api)
    restarts=$(docker inspect -f '{{.RestartCount}}' "$container" 2> /dev/null) || { why='PxWebApi did not start.'; return 1; }
    while :; do
        state=$(docker inspect -f '{{.RestartCount}} {{if .State.Health}}{{.State.Health.Status}}{{end}}' "$container" 2> /dev/null) ||
            { why="PxWebApi's container is gone."; return 1; }
        case $state in
            "$restarts healthy") return 0 ;;
            "$restarts unhealthy") why='PxWebApi is unhealthy.'; return 1 ;;
            "$restarts "*) ;;
            *) docker compose stop pxweb-api; why='PxWebApi stopped, and Docker started it again.'; return 1 ;;
        esac
        if [ "$SECONDS" -ge "$deadline" ]; then
            why="PxWebApi was not ready after $wait_seconds seconds."
            [ "$wait_seconds" -lt 120 ] || why="PxWebApi was not ready after $((wait_seconds / 60)) minutes."
            return 1
        fi
        sleep 2
    done
}
if ! pxwebapi_started || ! docker compose up -d --wait --wait-timeout 3600; then
    echo
    [ -z "$why" ] || echo "$why"
    docker compose ps -a --format 'table {{.Service}}\t{{.Status}}'
    echo
    docker compose logs --no-log-prefix --tail 2000 pxweb-api 2> /dev/null | grep '^start.sh:' | tail -n 5 || true
    stop 'Not everything started: see above, and docker compose logs --tail 50 <service>.'
fi

# --- 4. Knowledge base folder and key ----------------------------------------------------------

if [ -z "$(get KB_API_KEY)" ] || [ -z "$(get KB_FOLDER_ID)" ]; then
    step 'Knowledge base: folder and API key for the AI search'
    # -T: no terminal, so stdout carries only the KEY=value lines.
    output=$(docker compose run --rm -T setup kb) || stop 'Setting up the knowledge base failed (see the message above).'
    while IFS='=' read -r name value; do
        case $name in KB_FOLDER_ID | KB_API_KEY) put "$name" "$(echo "$value" | tr -d '\r')" ;; esac
    done <<< "$output"
    [ -n "$(get KB_API_KEY)" ] || stop 'The knowledge base gave no API key.'
    docker compose up -d --wait --wait-timeout 300 search-api
fi

# --- 5. Index ----------------------------------------------------------------------------------

step 'AI search index'
# What the index was made from, so that a change in .env makes a new one.
data_now="${data_source:-PX}"
[ "$data_now" = PX ] || data_now="CNMM $cnmm_host $(get CNMM_PORT) $(get CNMM_DATABASE) $(get CNMM_SCHEMA)"
data_now="$data_now $(get LANGUAGES)"
models_now="$(get MODELS_BASE_URL) $(get MODELS_EMBEDDING) dimensions:$(get MODELS_EMBEDDING_DIMENSIONS)"
if [ -n "$(get INDEXED_MODELS)" ] && [ "$(get INDEXED_MODELS)" != "$models_now" ]; then
    echo 'The embedding model has changed: every table is embedded again.'
    docker compose run --rm -T setup reindex --fresh
elif [ -n "$(get INDEXED_DATA)" ] && [ "$(get INDEXED_DATA)" != "$data_now" ]; then
    echo 'The data has changed.'
    docker compose run --rm -T setup reindex
else
    docker compose run --rm -T setup reindex --if-missing
fi
put INDEXED_DATA "$data_now"
put INDEXED_MODELS "$models_now"

# --- 6. Try it ---------------------------------------------------------------------------------

step 'One AI search'
docker compose run --rm -T setup search

step 'Ready'
url=$(get PUBLIC_URL)
echo "PxWeb (choose AI search in the search mode toggle):  ${url:-http://localhost:8080}"
echo 'The other apps, such as the knowledge base and Swagger: README.md, "Other apps".'
echo
echo 'After changing the files in px:   ./setup.sh reindex'
echo 'Stop it:   docker compose stop    Start it again: ./setup.sh'
