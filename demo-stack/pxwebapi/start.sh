#!/bin/sh
# The pxweb-api container's entry point: starts PxWebApi, then builds its menu (PX files only: a CNMM
# database has its own) and search index, one after the other, and only then marks the container ready. The
# healthcheck in demo-stack/deploy/docker-compose.yml wants READY_FILE as well as /healthz/ready, so services that wait
# for pxweb-api to be healthy get an API with tables in it.
#
# The admin endpoints only queue a build (202). Each build is followed on its GET endpoint until a run
# newer than the one before the request has finished; a run that failed has finished too, with an
# Error event. The menu has one for each PX file it couldn't read and left out: those are only logged,
# so a bad file never stops the others from being served.
#
# DATA_SOURCE says what PxWebApi reads, over appsettings.json:
#   PX    the PX files in wwwroot/Database
#   CNMM  a CNMM database in PostgreSQL: CNMM_HOST, CNMM_PORT, CNMM_DATABASE, CNMM_SCHEMA, CNMM_USER,
#         CNMM_PASSWORD, CNMM_VERSION, CNMM_LANGUAGE_SUFFIXES ("vi:VI,en:ENG", the end of the other
#         languages' table names), CNMM_CONNECTION_SECONDS and CNMM_OPTIONS ("SSL Mode=Require"). They become
#         SqlDb.config.
# A connection is only used for CNMM_CONNECTION_SECONDS (5): PxWebApi would go on reading the old database
# on the ones it has after the address has moved to another. POST /api/reindex waits longer before it starts.
#
# LANGUAGES ("da:Dansk,vi:Tiếng Việt") sets PxWebApi's languages, the first one as the default, over
# appsettings.json's. PxWeb and AI search take theirs from PxWebApi. With PX files, a language none of them
# is in is left out: PxWebApi can't build its search index with one, for any language after it either.
#
# Outside Development PxWebApi answers its admin endpoints only from localhost and with the admin key
# in the API_ADMIN_KEY header (AdminProtection in appsettings.json). The key is the one PxWebApi
# reads: AdminProtection__AdminKey from the environment, else appsettings.json's.

BASE=http://localhost:8080
API=$BASE/api/v2
READY_FILE=/tmp/pxweb-ready
rm -f "$READY_FILE"

case $DATA_SOURCE in
    "" | PX | CNMM) ;;
    *) echo "start.sh: DATA_SOURCE must be PX or CNMM, not $DATA_SOURCE" >&2; exit 1 ;;
esac
[ -z "$DATA_SOURCE" ] || export DataSource__DataSourceType="$DATA_SOURCE"
source_type=${DataSource__DataSourceType:-$(sed -nE 's/.*"DataSourceType": *"([^"]*)".*/\1/p' appsettings.json)}

# suffix LANGUAGE: the end of its CNMM tables' names.
suffix() {
    echo ",$CNMM_LANGUAGE_SUFFIXES," | tr -d '[:space:]' | sed -nE "s/.*,$1:([A-Za-z0-9_]+),.*/\1/p"
}

# usable LANGUAGE IS_FIRST: whether PxWebApi can have it; says why not.
# PX: LANGUAGE="da"; or LANGUAGES="da","en"; in a file's head.
usable() {
    if [ "$source_type" = PX ]; then
        find wwwroot/Database -iname '*.px' -exec grep -liE -m1 "^LANGUAGES?=.*\"$1\"" {} + | grep -q . && return
        echo "start.sh: no PX file is in the language $1, so it is left out" >&2
        return 1
    fi
    if [ "$DATA_SOURCE" = CNMM ] && [ -z "$2" ] && [ -z "$(suffix "$1")" ]; then
        echo "start.sh: CNMM_LANGUAGE_SUFFIXES has nothing for the language $1, so it is left out" >&2
        return 1
    fi
}

xml() {
    printf '%s' "$1" | sed -e 's/&/\&amp;/g' -e 's/</\&lt;/g' -e 's/>/\&gt;/g' -e 's/"/\&quot;/g'
}

# A value in a connection string: in double quotes, with the ones in it doubled.
quoted() {
    printf '"%s"' "$(printf '%s' "$1" | sed 's/"/""/g')"
}

config_languages=
config_descriptions=

if [ -n "$LANGUAGES" ]; then
    i=0
    rest=$LANGUAGES,
    while [ -n "$rest" ]; do
        language=${rest%%,*}
        rest=${rest#*,}
        [ -n "$language" ] || continue
        id=$(echo "${language%%:*}" | tr -d '[:space:]')
        first=
        [ "$i" -gt 0 ] || first=1
        usable "$id" "$first" || continue
        if [ -n "$first" ]; then
            config_languages="<Language main=\"true\" name=\"$(xml "${language#*:}")\" code=\"$id\" metaSuffix=\"\" />"
        else
            config_languages="$config_languages<Language main=\"false\" name=\"$(xml "${language#*:}")\" code=\"$id\" metaSuffix=\"$(suffix "$id")\" />"
        fi
        config_descriptions="$config_descriptions<Description lang=\"$id\">CNMM</Description>"
        export "PxApiConfiguration__Languages__${i}__Id=$id" "PxApiConfiguration__Languages__${i}__Label=${language#*:}"
        [ "$i" -gt 0 ] || export "PxApiConfiguration__DefaultLanguage=$id"
        i=$((i + 1))
    done
fi

if [ "$DATA_SOURCE" = CNMM ]; then
    export DataSource__CNMM__DatabaseID=cnmm
    for name in CNMM_HOST CNMM_DATABASE CNMM_USER CNMM_PASSWORD; do
        eval "value=\$$name"
        [ -n "$value" ] || { echo "start.sh: DATA_SOURCE=CNMM needs $name" >&2; exit 1; }
    done
    connection="Host=$(quoted "$CNMM_HOST");Port=${CNMM_PORT:-5432};Database=$(quoted "$CNMM_DATABASE")"
    connection="$connection;Username=$(quoted "$CNMM_USER");Password=$(quoted "$CNMM_PASSWORD")"
    connection="$connection;Search Path=$(quoted "${CNMM_SCHEMA:-cnmm}")"
    connection="$connection;Connection Lifetime=${CNMM_CONNECTION_SECONDS:-5}"
    [ -z "$CNMM_OPTIONS" ] || connection="$connection;$CNMM_OPTIONS"
    # PCAxis.Sql puts DefaultUser and DefaultPassword in again for some connections, but not for all.
    cat > SqlDb.config <<XML
<?xml version="1.0" encoding="utf-8"?>
<SqlDbConfig version="2008">
  <Database id="$DataSource__CNMM__DatabaseID" metaModel="${CNMM_VERSION:-2.4}">
    <Descriptions>${config_descriptions:-<Description lang=\"da\">CNMM</Description>}</Descriptions>
    <Connection databaseType="POSTGRESQL" dataProvider="Postgres" useTemporaryTables="true">
      <ConnectionString>$(xml "$connection")</ConnectionString>
      <DefaultUser>$(xml "$CNMM_USER")</DefaultUser>
      <DefaultPassword>$(xml "$CNMM_PASSWORD")</DefaultPassword>
      <KeyForUser>Username</KeyForUser>
    </Connection>
    <Languages>${config_languages:-<Language main=\"true\" name=\"Dansk\" code=\"da\" metaSuffix=\"\" />}</Languages>
    <Codes /><Keywords />
  </Database>
</SqlDbConfig>
XML
    echo "start.sh: reading CNMM ${CNMM_VERSION:-2.4} from $CNMM_DATABASE (${CNMM_SCHEMA:-cnmm}) at $CNMM_HOST:${CNMM_PORT:-5432}, each connection for ${CNMM_CONNECTION_SECONDS:-5} s"
fi

./PxWeb &
pid=$!
# Stop PxWebApi along with the container.
trap 'kill -TERM "$pid" 2>/dev/null' TERM INT

# Stops PxWebApi and the container: it isn't healthy without its menu and index.
fail() {
    echo "start.sh: $1" >&2
    kill -TERM "$pid" 2>/dev/null
    wait "$pid"
    exit 1
}

running() {
    kill -0 "$pid" 2>/dev/null || fail "PxWebApi exited"
}

# A string, number or null field of the admin endpoints' state JSON.
field() {
    sed -nE "s/.*\"$1\":\"?([^\",}]*).*/\1/p"
}

# admin PATH [curl options]: an admin endpoint.
admin() {
    path=$1
    shift
    curl -fsS -H "API_ADMIN_KEY: ${AdminProtection__AdminKey:-test}" "$@" "$API/admin/$path"
}

# build METHOD PATH: queues the build and waits for it to finish.
build() {
    before=$(admin "$2" | field LastRunTime) || fail "GET /admin/$2 failed"
    status=$(curl -sS -H "API_ADMIN_KEY: ${AdminProtection__AdminKey:-test}" -o /dev/null -w '%{http_code}' -X "$1" "$API/admin/$2")
    case $status in
        2*) ;;
        405) echo "start.sh: no $2 to build"; return ;;
        *) fail "$1 /admin/$2 answered $status" ;;
    esac
    while :; do
        running
        state=$(admin "$2") || fail "GET /admin/$2 failed"
        if [ "$(echo "$state" | field State)" = finished ] && [ "$(echo "$state" | field LastRunTime)" != "$before" ]; then
            if echo "$state" | grep -q '"Type":"Error"'; then
                [ "$2" = database ] || fail "$2 build failed: $state"
                echo "start.sh: PX files left out: $(echo "$state" | grep -o '"Type":"Error","Message":"[^"]*"')" >&2
            fi
            echo "start.sh: $2 built"
            return
        fi
        sleep 1
    done
}

waited=0
until curl -fsS -o /dev/null "$BASE/healthz/ready" 2>/dev/null; do
    running
    sleep 1
    waited=$((waited + 1))
    if [ "$waited" -ge "${READY_TIMEOUT:-180}" ]; then
        [ "$source_type" = PX ] && fail "PxWebApi wasn't ready after $waited seconds"
        fail "PxWebApi couldn't reach its database for $waited seconds. Check the address, name, user and password (CNMM_*), and the database's log"
    fi
done

build PUT database
build POST searchindex
touch "$READY_FILE"

# Until PxWebApi stops; a signal interrupts the first wait, so wait for it to exit.
wait "$pid"
status=$?
if kill -0 "$pid" 2>/dev/null; then
    wait "$pid"
    status=$?
fi
exit "$status"
