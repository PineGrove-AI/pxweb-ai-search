<#
.SYNOPSIS
  Starts PxWeb with AI search, and sets it up on the first start. setup.sh is the same for Linux.

.DESCRIPTION
  Safe to run again at any time: it only does what is not done yet.
    1. Makes .env from .env.example: asks where the tables are and which models to use, and makes the secrets.
    2. Downloads the images that aren't there yet.
    3. Starts the stack and waits until it is healthy.
    4. Makes the knowledge base's folder and API key for the AI search (first start only).
    5. Indexes the tables for AI search (a few minutes): on the first start, and when .env has other
       data or models than last time.
    6. Tries one AI search, and prints where everything is.

.EXAMPLE
  .\setup.cmd
  Starts it, and sets up what isn't yet. In a window, the first start asks where the tables are and which
  models to use, and checks the answers; later starts show what runs, and a menu.
.EXAMPLE
  .\setup.cmd reindex [--fresh]
  Restarts PxWebApi and updates both searches (README.md, "Updating search").
#>

# Native commands report through exit codes; Stop would turn their stderr output into errors.
$ErrorActionPreference = 'Continue'
Set-Location -LiteralPath $PSScriptRoot
# No adverts from Docker under its error messages.
$env:DOCKER_CLI_HINTS = 'false'

function Write-Step([string]$Message) {
    Write-Host ''
    Write-Host "== $Message" -ForegroundColor Cyan
}

function Stop-Setup([string]$Message) {
    Write-Host ''
    Write-Host $Message -ForegroundColor Red
    exit 1
}

# Runs docker with the given arguments and stops the setup if it fails.
function Invoke-Docker {
    & docker @args
    if ($LASTEXITCODE -ne 0) { Stop-Setup "Failed: docker $($args -join ' ')" }
}

# --- .env --------------------------------------------------------------------------------------

$EnvFile = Join-Path $PSScriptRoot '.env'
$ExampleFile = Join-Path $PSScriptRoot '.env.example'

function Read-Lines([string]$Path) {
    return [System.IO.File]::ReadAllLines($Path, (New-Object System.Text.UTF8Encoding $false))
}

# UTF-8 without a byte order mark and with LF line ends: docker compose reads .env as it is.
function Write-Lines([string]$Path, [string[]]$Lines) {
    $text = ($Lines -join "`n") + "`n"
    [System.IO.File]::WriteAllText($Path, $text, (New-Object System.Text.UTF8Encoding $false))
}

# The last line for it counts, as with docker compose and setup.sh.
function Get-EnvValue([string]$Name) {
    $value = ''
    foreach ($line in (Read-Lines $EnvFile)) {
        if ($line -match "^$Name=(.*)$") { $value = $Matches[1].Trim() }
    }
    return $value
}

function Set-EnvValue([string]$Name, [string]$Value) {
    $lines = @(Read-Lines $EnvFile)
    $found = $false
    for ($i = 0; $i -lt $lines.Count; $i++) {
        if ($lines[$i] -match "^$Name=") {
            $lines[$i] = "$Name=$Value"
            $found = $true
        }
    }
    if (-not $found) { $lines += "$Name=$Value" }
    Write-Lines $EnvFile $lines
}

# As Set-EnvValue, in single quotes when docker compose would read it otherwise ($, #, spaces).
function Set-EnvQuoted([string]$Name, [string]$Value) {
    if ($Value -match '[^A-Za-z0-9_./:@+=,-]') { $Value = "'" + $Value.Replace("'", "\'") + "'" }
    Set-EnvValue $Name $Value
}

function Read-Answer([string]$Prompt, [string]$Default = '') {
    if ($Default) { $Prompt = "$Prompt [$Default]" }
    $answer = Read-Host $Prompt
    if ($answer) { return $answer.Trim() }
    return $Default
}

function Read-Secret([string]$Prompt) {
    $secure = Read-Host $Prompt -AsSecureString
    $bstr = [System.Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
    try { return [System.Runtime.InteropServices.Marshal]::PtrToStringBSTR($bstr) }
    finally { [System.Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr) }
}

function New-Secret {
    $bytes = New-Object byte[] 24
    [System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
    return -join ($bytes | ForEach-Object { $_.ToString('x2') })
}

# --- Commands: reindex, test -------------------------------------------------------------------

$Command = ''
$Rest = @()
if ($args.Count -gt 0) { $Command = $args[0]; $Rest = @($args | Select-Object -Skip 1) }
if ($Command -and $Command -ne 'reindex') {
    Stop-Setup "Unknown command: $Command. Use setup.cmd, or setup.cmd reindex [--fresh]."
}
if ($Command -and -not (Test-Path -LiteralPath $EnvFile)) { Stop-Setup 'Run setup.cmd first.' }

# PxWebApi is restarted first: with PX files, only then does it notice a language's first or last file.
function Invoke-Reindex([string[]]$Options) {
    & docker compose restart pxweb-api
    & docker compose up -d --wait --wait-timeout 3600
    if ($LASTEXITCODE -ne 0) { Stop-Setup 'PxWebApi did not start. See: docker compose logs --tail 50 pxweb-api' }
    & docker compose run --rm -T setup reindex @Options
    exit $LASTEXITCODE
}

if ($Command -eq 'reindex') { Invoke-Reindex $Rest }

# Connects from the stack's network as PxWebApi will, and says what is missing. psql from the knowledge base's
# PostgreSQL image, which the stack has anyway.
function Test-Cnmm([string]$DbHost, [string]$Port, [string]$Database, [string]$Schema, [string]$User, [string]$Password) {
    # compose.yml requires MODELS_API_KEY, which .env only has once the models are chosen. This check doesn't use
    # it: a stand-in lets docker compose read the project.
    $env:MODELS_API_KEY = 'unused'
    # A database that is a service of this stack itself (such as demo-stack/dev/compose.cnmm.yml's) has to run first.
    if (@(& docker compose config --services 2>$null) -contains $DbHost) {
        & docker compose up -d --wait --quiet-pull $DbHost *> $null
        if ($LASTEXITCODE -ne 0) {
            Remove-Item Env:MODELS_API_KEY -ErrorAction SilentlyContinue
            Write-Host "The service $DbHost did not start."
            return $false
        }
    }
    $env:PGHOST = $DbHost; $env:PGPORT = $Port; $env:PGDATABASE = $Database
    $env:PGUSER = $User; $env:PGPASSWORD = $Password; $env:PGCONNECT_TIMEOUT = '10'
    $sql = "select (select count(*) from information_schema.tables where table_schema = :'schema' " +
        "and lower(table_name) in ('maintable', 'contents', 'subtable', 'metabaseinfo', 'datastorage')), " +
        "has_database_privilege(current_database(), 'TEMPORARY'), pg_is_in_recovery();"
    try {
        $result = $sql | & docker compose run --rm --no-deps -T --quiet-pull --entrypoint psql `
            -e PGHOST -e PGPORT -e PGDATABASE -e PGUSER -e PGPASSWORD -e PGCONNECT_TIMEOUT `
            kb-postgres -X -q -t -A -v ON_ERROR_STOP=1 -v "schema=$Schema"
        $ok = $LASTEXITCODE -eq 0
    } finally {
        foreach ($name in 'PGHOST', 'PGPORT', 'PGDATABASE', 'PGUSER', 'PGPASSWORD', 'PGCONNECT_TIMEOUT', 'MODELS_API_KEY') {
            Remove-Item "Env:$name" -ErrorAction SilentlyContinue
        }
    }
    if (-not $ok) { return $false }
    $tables, $temporary, $replica = "$result".Trim().Split('|')
    if ($tables -ne '5') {
        Write-Host "The login sees $tables of the 5 CNMM tables PxWeb reads first in the schema $Schema (MainTable, Contents,"
        Write-Host 'SubTable, MetabaseInfo, DataStorage): another schema, or the login may not read them.'
        return $false
    }
    if ($temporary -ne 't') { Write-Host "The login may not make temporary tables (PostgreSQL's TEMPORARY privilege)."; return $false }
    if ($replica -ne 'f') { Write-Host 'This is a read-only replica, where nobody can make temporary tables.'; return $false }
    Write-Host 'Connected: the CNMM tables are there, and the login may make temporary tables.'
    return $true
}

# Whether the API at the address (without /v1) takes the key, called from Docker as AI search will. With -Strict,
# the models must be in its list.
function Test-Models([string]$Url, [string]$Key, [string]$Models, [switch]$Strict) {
    # MODELS_API_KEY: as in Test-Cnmm, a stand-in so docker compose reads the project before .env has the key.
    $env:CHECK_URL = $Url; $env:CHECK_KEY = $Key; $env:CHECK_MODELS = $Models; $env:MODELS_API_KEY = 'unused'
    $env:CHECK_STRICT = $(if ($Strict) { '1' } else { '' })
    try {
        & docker compose run --rm --no-deps -T --quiet-pull --interactive=false `
            -e CHECK_URL -e CHECK_KEY -e CHECK_MODELS -e CHECK_STRICT setup check-models
        return $LASTEXITCODE -eq 0
    } finally {
        foreach ($name in 'CHECK_URL', 'CHECK_KEY', 'CHECK_MODELS', 'CHECK_STRICT', 'MODELS_API_KEY') { Remove-Item "Env:$name" -ErrorAction SilentlyContinue }
    }
}

function Read-DataSettings {
    $choice = '1'
    if ((Get-EnvValue 'DATA_SOURCE') -eq 'CNMM') { $choice = '2' }
    Write-Host ''
    Write-Host 'Where are the tables?'
    Write-Host '  1  PX files, in px\'
    Write-Host '  2  A CNMM database in PostgreSQL'
    if ((Read-Answer 'Choose' $choice) -ne '2') {
        Set-EnvValue 'DATA_SOURCE' 'PX'
        return
    }
    # What .env has first; on another try, what was typed last.
    $dbHost = Get-EnvValue 'CNMM_HOST'; $port = Get-EnvValue 'CNMM_PORT'; $database = Get-EnvValue 'CNMM_DATABASE'
    $schema = Get-EnvValue 'CNMM_SCHEMA'; $user = Get-EnvValue 'CNMM_USER'
    while ($true) {
        $dbHost = Read-Answer 'Database server, as Docker reaches it (not localhost)' $dbHost
        if (-not $dbHost) { Stop-Setup 'No database server given.' }
        $port = Read-Answer 'Port' $port
        $database = Read-Answer 'Database' $database
        $schema = Read-Answer 'Schema with the CNMM tables' $schema
        $user = Read-Answer 'Login for PxWeb' $user
        $password = Read-Secret 'Its password'
        Write-Host 'Checking the database ...'
        if (Test-Cnmm $dbHost $port $database $schema $user $password) { break }
        if ((Read-Answer 'Try again? (y/n)' 'y') -ne 'y') { Stop-Setup 'Run setup again when the database is ready.' }
    }
    Set-EnvValue 'DATA_SOURCE' 'CNMM'
    Set-EnvQuoted 'CNMM_HOST' $dbHost
    Set-EnvQuoted 'CNMM_PORT' $port
    Set-EnvQuoted 'CNMM_DATABASE' $database
    Set-EnvQuoted 'CNMM_SCHEMA' $schema
    Set-EnvQuoted 'CNMM_USER' $user
    Set-EnvQuoted 'CNMM_PASSWORD' $password
}

$OpenAiUrl = 'https://api.openai.com'

function Read-ModelSettings {
    $choice = '1'
    if ((Get-EnvValue 'MODELS_BASE_URL') -ne $OpenAiUrl) { $choice = '2' }
    Write-Host ''
    Write-Host 'Which language models?'
    Write-Host '  1  OpenAI'
    Write-Host '  2  Your own, behind an OpenAI-compatible API'
    if ((Read-Answer 'Choose' $choice) -ne '2') {
        # The models .env names, if they are OpenAI's.
        $chat = 'gpt-4.1-mini'; $embedding = 'text-embedding-3-large'
        if ($choice -ne '2') { $chat = Get-EnvValue 'MODELS_CHAT'; $embedding = Get-EnvValue 'MODELS_EMBEDDING' }
        while ($true) {
            $key = Read-Secret 'OpenAI API key (sk-...)'
            if (-not $key) { Stop-Setup 'No OpenAI API key given.' }
            Write-Host 'Checking the key ...'
            if (Test-Models $OpenAiUrl $key "$chat $embedding" -Strict) { break }
            if ((Read-Answer 'Try again? (y/n)' 'y') -ne 'y') { Stop-Setup 'Run setup again with a key that works.' }
        }
        Set-EnvValue 'MODELS_BASE_URL' $OpenAiUrl
        Set-EnvQuoted 'MODELS_API_KEY' $key
        Set-EnvQuoted 'MODELS_CHAT' $chat
        Set-EnvValue 'MODELS_CHAT_THINKING' ''
        Set-EnvQuoted 'MODELS_EMBEDDING' $embedding
        Set-EnvValue 'MODELS_EMBEDDING_DIMENSIONS' '1024'
        Set-EnvValue 'MODELS_RERANK' 'none'
        return
    }
    $url = ''; $chat = 'chat'; $embedding = 'embedding'; $rerank = 'rerank'
    if ($choice -eq '2') {
        $url = Get-EnvValue 'MODELS_BASE_URL'; $chat = Get-EnvValue 'MODELS_CHAT'
        $embedding = Get-EnvValue 'MODELS_EMBEDDING'; $rerank = Get-EnvValue 'MODELS_RERANK'
    }
    while ($true) {
        $url = (Read-Answer 'Its address, without /v1 (not localhost)' $url).TrimEnd('/')
        if ($url.EndsWith('/v1')) { $url = $url.Substring(0, $url.Length - 3) }
        if (-not $url) { Stop-Setup 'No address given.' }
        $key = Read-Secret 'Its API key'
        $chat = Read-Answer 'Its chat model' $chat
        $embedding = Read-Answer 'Its embedding model, which gives 1,024 numbers' $embedding
        $rerank = Read-Answer 'Its reranker (none if it has none)' $rerank
        Write-Host 'Checking the API ...'
        $models = "$chat $embedding"
        if ($rerank -ne 'none') { $models = "$models $rerank" }
        if (Test-Models $url $key $models) { break }
        if ((Read-Answer 'Try again? (y/n)' 'y') -ne 'y') { Stop-Setup 'Run setup again when the API answers.' }
    }
    Set-EnvQuoted 'MODELS_BASE_URL' $url
    Set-EnvQuoted 'MODELS_API_KEY' $key
    Set-EnvQuoted 'MODELS_CHAT' $chat
    Set-EnvValue 'MODELS_CHAT_THINKING' 'false'
    Set-EnvQuoted 'MODELS_EMBEDDING' $embedding
    Set-EnvValue 'MODELS_EMBEDDING_DIMENSIONS' ''
    Set-EnvQuoted 'MODELS_RERANK' $rerank
}

# What runs, and what to do next. Returns to go on with setup; the other choices end here.
function Show-Menu {
    Write-Host ''
    $running = @(& docker compose ps --status running --services 2>$null) -contains 'search-api'
    $publicUrl = Get-EnvValue 'PUBLIC_URL'
    if (-not $publicUrl) { $publicUrl = 'http://localhost:8080' }
    if ($running) { Write-Host "Running: PxWeb at $publicUrl" } else { Write-Host 'Stopped.' }
    if ((Get-EnvValue 'DATA_SOURCE') -eq 'CNMM') {
        Write-Host "Data: the CNMM database $(Get-EnvValue 'CNMM_DATABASE') at $(Get-EnvValue 'CNMM_HOST')"
    } else {
        Write-Host 'Data: the PX files in px\'
    }
    if ((Get-EnvValue 'MODELS_BASE_URL') -eq $OpenAiUrl) {
        Write-Host "Models: OpenAI ($(Get-EnvValue 'MODELS_CHAT'), $(Get-EnvValue 'MODELS_EMBEDDING'))"
    } else {
        Write-Host "Models: $(Get-EnvValue 'MODELS_CHAT') and $(Get-EnvValue 'MODELS_EMBEDDING') at $(Get-EnvValue 'MODELS_BASE_URL')"
    }
    if ($running) { & docker compose run --rm --no-deps -T --interactive=false setup status 2>$null }
    Write-Host ''
    Write-Host '  1  Start, and check everything (also after changing .env)'
    Write-Host '  2  Update search now'
    Write-Host '  3  Change the data'
    Write-Host '  4  Change the models'
    Write-Host '  5  Stop'
    Write-Host '  q  Quit'
    switch (Read-Answer 'Choose' '1') {
        '1' { return }
        '2' { Invoke-Reindex @() }
        '3' { Read-DataSettings; return }
        '4' { Read-ModelSettings; return }
        '5' { & docker compose stop; exit $LASTEXITCODE }
        'q' { exit 0 }
        default { Stop-Setup 'No such choice.' }
    }
}

# --- 0. Docker ---------------------------------------------------------------------------------

Write-Step 'Checking Docker'
if (-not (Get-Command docker -ErrorAction SilentlyContinue)) {
    Stop-Setup 'Docker was not found. Install Docker Desktop (README.md, "What it needs") and run this again.'
}
$serverVersion = & docker info --format '{{.ServerVersion}}' 2>$null
if ($LASTEXITCODE -ne 0 -or -not $serverVersion) {
    Stop-Setup 'Docker is installed but not running. Start Docker Desktop, wait until it says it is running, and run this again.'
}
$composeVersion = & docker compose version --short 2>$null
if ($LASTEXITCODE -ne 0) {
    Stop-Setup 'docker compose is missing: Docker Desktop includes it; update Docker Desktop.'
}
Write-Host "Docker $serverVersion, Compose $composeVersion"

# --- 1. .env -----------------------------------------------------------------------------------

Write-Step 'Settings (.env)'
$firstRun = -not (Test-Path -LiteralPath $EnvFile)
if ($firstRun) {
    Write-Lines $EnvFile (Read-Lines $ExampleFile)
    Write-Host 'Made .env from .env.example.'
}

foreach ($name in 'KB_DB_PASSWORD', 'KB_STORAGE_ACCESS_KEY', 'KB_STORAGE_SECRET_KEY', 'PXWEBAPI_ADMIN_KEY', 'REINDEX_KEY') {
    if (-not (Get-EnvValue $name)) { Set-EnvValue $name (New-Secret) }
}
# In a window: the questions on the first start, the menu after that.
if (-not [Console]::IsInputRedirected -and -not [Console]::IsOutputRedirected) {
    if ($firstRun) {
        Read-DataSettings
        Read-ModelSettings
    } elseif (Get-EnvValue 'KB_API_KEY') {
        Show-Menu
    }
}

if (-not ((Get-EnvValue 'MODELS_BASE_URL') -and (Get-EnvValue 'MODELS_CHAT') -and (Get-EnvValue 'MODELS_EMBEDDING'))) {
    Stop-Setup 'MODELS_BASE_URL, MODELS_CHAT and MODELS_EMBEDDING are needed in .env (README.md, "The models").'
}

$dataSource = Get-EnvValue 'DATA_SOURCE'
$cnmmHost = Get-EnvValue 'CNMM_HOST'
if ($dataSource -and $dataSource -ne 'PX' -and $dataSource -ne 'CNMM') { Stop-Setup 'DATA_SOURCE in .env must be PX or CNMM.' }
if ($dataSource -eq 'CNMM') {
    if (-not $cnmmHost -or -not (Get-EnvValue 'CNMM_PASSWORD')) {
        Stop-Setup 'DATA_SOURCE=CNMM needs your database''s address and password in .env: CNMM_HOST and CNMM_PASSWORD (README.md, "A CNMM database").'
    }
}

if (-not (Get-EnvValue 'MODELS_API_KEY')) {
    if ([Console]::IsInputRedirected) { Stop-Setup 'There is no MODELS_API_KEY in .env.' }
    $key = (Read-Secret "API key for $(Get-EnvValue 'MODELS_BASE_URL')").Trim()
    if (-not $key) { Stop-Setup 'No API key given. Put it in .env (MODELS_API_KEY=...) or run this again.' }
    Set-EnvQuoted 'MODELS_API_KEY' $key
    Write-Host 'Saved the API key in .env.'
}

New-Item -ItemType Directory -Force -Path px, catalogue | Out-Null
if ((-not $dataSource -or $dataSource -eq 'PX') -and
    -not (Get-ChildItem -LiteralPath px -Recurse -File -Filter *.px -ErrorAction SilentlyContinue | Select-Object -First 1)) {
    Stop-Setup (@(
        'There are no PX files in px\ yet. Put yours there, in folders for subjects (README.md, "Your own PX files"),',
        'or set DATA_SOURCE=CNMM in .env for a database (README.md, "A CNMM database"). Then run this again.') -join "`n")
}

# --- 2. Images ---------------------------------------------------------------------------------

Write-Step 'Images'
$images = & docker compose --profile setup config --images
if ($LASTEXITCODE -ne 0) { Stop-Setup 'docker compose could not read docker-compose.yml with .env (see the message above).' }
function Get-MissingImages {
    foreach ($image in ($images | Sort-Object -Unique)) {
        & docker image inspect $image *> $null
        if ($LASTEXITCODE -ne 0) { $image }
    }
}
# Where an image is downloaded from.
function Get-Servers([string]$Image) {
    if ($Image -like 'ghcr.io/*') { return 'ghcr.io and pkg-containers.githubusercontent.com' }
    if ($Image -like 'docker.io/*') { return 'auth.docker.io, registry-1.docker.io and production.cloudfront.docker.com' }
    return $Image.Split('/')[0]
}
foreach ($image in @(Get-MissingImages)) {
    Write-Host "Downloading $image ..."
    & docker pull $image
    if ($LASTEXITCODE -ne 0) {
        Stop-Setup (@(
            "$image could not be downloaded: see the message above.",
            "Docker needs access to $(Get-Servers $image).",
            'Behind a web proxy, set it up in Docker Desktop too (Settings, Resources, Proxies).',
            'If it is your own registry and needs a login, run docker login. Then run this again.') -join "`n")
    }
}
Write-Host 'All images are there.'

# --- 3. Start ----------------------------------------------------------------------------------

Write-Step 'Starting (the first start takes a few minutes: PxWebApi indexes its tables)'
# PxWebApi first: Docker starts it again when it fails, and "up --wait" would go on waiting. It has an hour,
# as its health check has for a first start (PXWEBAPI_WAIT_SECONDS in the environment changes that).
$waitSeconds = 3600
if ($env:PXWEBAPI_WAIT_SECONDS) { $waitSeconds = [int]$env:PXWEBAPI_WAIT_SECONDS }
$why = ''
& docker compose up -d pxweb-api
$started = $LASTEXITCODE -eq 0
if ($started) {
    $container = & docker compose ps -q pxweb-api
    $restarts = & docker inspect -f '{{.RestartCount}}' $container 2>$null
    if ($LASTEXITCODE -ne 0 -or -not $container) {
        $started = $false
        $why = 'PxWebApi did not start.'
    }
    $clock = [System.Diagnostics.Stopwatch]::StartNew()
    while ($started) {
        $state = & docker inspect -f '{{.RestartCount}} {{if .State.Health}}{{.State.Health.Status}}{{end}}' $container 2>$null
        if ($LASTEXITCODE -ne 0) {
            $started = $false
            $why = "PxWebApi's container is gone."
        } elseif ($state -eq "$restarts healthy") {
            break
        } elseif ($state -eq "$restarts unhealthy") {
            $started = $false
            $why = 'PxWebApi is unhealthy.'
        } elseif (-not "$state".StartsWith("$restarts ")) {
            & docker compose stop pxweb-api
            $started = $false
            $why = 'PxWebApi stopped, and Docker started it again.'
        } elseif ($clock.Elapsed.TotalSeconds -ge $waitSeconds) {
            $started = $false
            $why = "PxWebApi was not ready after $waitSeconds seconds."
            if ($waitSeconds -ge 120) { $why = "PxWebApi was not ready after $([int]($waitSeconds / 60)) minutes." }
        } else {
            Start-Sleep -Seconds 2
        }
    }
}
if ($started) {
    & docker compose up -d --wait --wait-timeout 3600
    $started = $LASTEXITCODE -eq 0
}
if (-not $started) {
    Write-Host ''
    if ($why) { Write-Host $why }
    & docker compose ps -a --format 'table {{.Service}}\t{{.Status}}'
    Write-Host ''
    & docker compose logs --no-log-prefix --tail 2000 pxweb-api 2>$null | Select-String -Pattern '^start\.sh:' | Select-Object -Last 5 | ForEach-Object { $_.Line }
    Stop-Setup 'Not everything started: see above, and docker compose logs --tail 50 <service>.'
}

# --- 4. Knowledge base folder and key ----------------------------------------------------------

if (-not (Get-EnvValue 'KB_API_KEY') -or -not (Get-EnvValue 'KB_FOLDER_ID')) {
    Write-Step 'Knowledge base: folder and API key for the AI search'
    # -T: no terminal, so stdout carries only the KEY=value lines.
    $output = & docker compose run --rm -T setup kb
    if ($LASTEXITCODE -ne 0) { Stop-Setup 'Setting up the knowledge base failed (see the message above).' }
    foreach ($line in $output) {
        if ($line -match '^(KB_FOLDER_ID|KB_API_KEY)=(.+)$') { Set-EnvValue $Matches[1] $Matches[2].Trim() }
    }
    if (-not (Get-EnvValue 'KB_API_KEY')) { Stop-Setup 'The knowledge base gave no API key.' }
    Invoke-Docker compose up -d --wait --wait-timeout 300 search-api
}

# --- 5. Index ----------------------------------------------------------------------------------

Write-Step 'AI search index'
# What the index was made from, so that a change in .env makes a new one.
$dataNow = 'PX'
if ($dataSource -eq 'CNMM') {
    $dataNow = "CNMM $cnmmHost $(Get-EnvValue 'CNMM_PORT') $(Get-EnvValue 'CNMM_DATABASE') $(Get-EnvValue 'CNMM_SCHEMA')"
}
$dataNow = "$dataNow $(Get-EnvValue 'LANGUAGES')".Trim()
$modelsNow = "$(Get-EnvValue 'MODELS_BASE_URL') $(Get-EnvValue 'MODELS_EMBEDDING') dimensions:$(Get-EnvValue 'MODELS_EMBEDDING_DIMENSIONS')"
$indexedModels = Get-EnvValue 'INDEXED_MODELS'
$indexedData = Get-EnvValue 'INDEXED_DATA'
if ($indexedModels -and $indexedModels -cne $modelsNow) {
    Write-Host 'The embedding model has changed: every table is embedded again.'
    Invoke-Docker compose run --rm -T setup reindex --fresh
} elseif ($indexedData -and $indexedData -cne $dataNow) {
    Write-Host 'The data has changed.'
    Invoke-Docker compose run --rm -T setup reindex
} else {
    Invoke-Docker compose run --rm -T setup reindex --if-missing
}
Set-EnvValue 'INDEXED_DATA' $dataNow
Set-EnvValue 'INDEXED_MODELS' $modelsNow

# --- 6. Try it ---------------------------------------------------------------------------------

Write-Step 'One AI search'
Invoke-Docker compose run --rm -T setup search

Write-Step 'Ready'
$publicUrl = Get-EnvValue 'PUBLIC_URL'
if (-not $publicUrl) { $publicUrl = 'http://localhost:8080' }
Write-Host "PxWeb (choose AI search in the search mode toggle):  $publicUrl"
Write-Host 'The other apps, such as the knowledge base and Swagger: README.md, "Other apps".'
Write-Host ''
Write-Host 'After changing the files in px:   setup.cmd reindex'
Write-Host 'Stop it:   docker compose stop        Start it again: setup.cmd'
