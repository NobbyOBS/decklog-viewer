# Local server for the Decklog Viewer OBS Plugin.
# Listens on localhost only. Serves the control panel, the overlay and the exported card images.
param(
    [int]$Port = 17817,
    [string]$DataDir,
    [int]$ParentPid = 0,
    [string]$LogFile
)

$ErrorActionPreference = 'Stop'
$Root = Split-Path -Parent $MyInvocation.MyCommand.Path
if (-not $LogFile) { $LogFile = Join-Path $Root 'server.log' }
$Utf8 = New-Object Text.UTF8Encoding($false)

function Write-Log([string]$Message) {
    $line = '{0:yyyy-MM-dd HH:mm:ss} [{1}] {2}' -f (Get-Date), $PID, $Message
    Write-Host $line
    # Logging must never take the server down (read-only folder, file open elsewhere...).
    try {
        if ([IO.File]::Exists($LogFile) -and (New-Object IO.FileInfo($LogFile)).Length -gt 1MB) {
            [IO.File]::Copy($LogFile, "$LogFile.old", $true)
            [IO.File]::Delete($LogFile)
        }
        [IO.File]::AppendAllText($LogFile, "$line`r`n", $Utf8)
    } catch { }
}

# Anything unexpected that would end the server is recorded first.
trap {
    Write-Log "FATAL: $($_.Exception.Message) ($($_.InvocationInfo.PositionMessage -replace '\s+', ' '))"
    exit 2    # run-server.cmd starts the server again after 2
}

. (Join-Path $Root 'stats.ps1')
. (Join-Path $Root 'cards.ps1')

[Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
Add-Type -AssemblyName System.Net.Http

if (-not $DataDir) { $DataDir = Join-Path $Root 'decks' }
[void][IO.Directory]::CreateDirectory($DataDir)

# Requests to the internet run in the background so that show/hide never wait for them.
function New-WebClient([int]$TimeoutSeconds) {
    $client = New-Object Net.Http.HttpClient
    $client.Timeout = [TimeSpan]::FromSeconds($TimeoutSeconds)
    [void]$client.DefaultRequestHeaders.TryAddWithoutValidation('User-Agent', 'Mozilla/5.0')
    return $client
}
$DeckClient = New-WebClient 20
$ImageClient = New-WebClient 30
$script:Jobs = New-Object Collections.ArrayList
$script:Deferred = $false

# ---------------------------------------------------------------------------
# Deck Log tables, copied from each site's /conf/const.js
# ---------------------------------------------------------------------------
$Sites = @{
    en = @{
        Host = 'decklog-en.bushiroad.com'; Api = 'system/app/api/view'
        Games = @{ 1 = 'VG'; 2 = 'WS'; 6 = 'SVE'; 7 = 'GCG'; 8 = 'HOCG'; 9 = 'POCG' }
        Images = @{
            VG = 'https://en.cf-vanguard.com/wordpress/wp-content/images/cardlist/'
            WS = 'https://en.ws-tcg.com/wordpress/wp-content/images/cardimages/'
            SVE = 'https://en.shadowverse-evolve.com/wordpress/wp-content/images/cardlist/'
            GCG = 'https://en.godzilla-cardgame.com/wordpress/wp-content/images/cardlist/'
            HOCG = 'https://en.hololive-official-cardgame.com/wp-content/images/cardlist/'
            POCG = 'https://en.palworld-official-cardgame.com/wordpress/wp-content/images/cardlist/'
        }
    }
    jp = @{
        Host = 'decklog.bushiroad.com'; Api = 'system/app/api/view'
        Games = @{ 1 = 'VG'; 2 = 'WS'; 3 = 'BF'; 5 = 'RE'; 6 = 'SVE'; 7 = 'BLAU'; 8 = 'PDO'; 9 = 'HOCG'; 10 = 'GYC'; 11 = 'LLC'; 12 = 'WSR'; 13 = 'GCG'; 14 = 'POCG' }
    }
    # Japanese-language decks hosted on the English site (/ja/view/...)
    ja = @{
        Host = 'decklog-en.bushiroad.com'; Api = 'system/app-ja/api/view'
        Games = @{ 101 = 'VG'; 102 = 'WS'; 103 = 'BF'; 105 = 'RE'; 106 = 'SVE'; 107 = 'BLAU'; 108 = 'HOCG'; 109 = 'LLC'; 110 = 'WSR'; 111 = 'POCG' }
    }
}
$Sites.jp.Images = @{
    VG = 'https://cf-vanguard.com/wordpress/wp-content/images/cardlist/'
    WS = 'https://ws-tcg.com/wordpress/wp-content/images/cardlist/'
    BF = 'https://fc-buddyfight.com/wordpress/wp-content/images/card/'
    RE = 'https://rebirth-fy.com/wordpress/wp-content/images/cardlist/'
    SVE = 'https://shadowverse-evolve.com/wordpress/wp-content/images/cardlist/'
    BLAU = 'https://ws-blau.com/wordpress/wp-content/images/cardlist/'
    PDO = 'https://dreamorder.com/wordpress/wp-content/images/cardlist/'
    HOCG = 'https://hololive-official-cardgame.com/wp-content/images/cardlist/'
    GYC = 'https://5hanayome-cardgame.com/wordpress/wp-content/images/cardlist/'
    LLC = 'https://llofficial-cardgame.com/wordpress/wp-content/images/cardlist/'
    WSR = 'https://ws-rose.com/wordpress/wp-content/images/cardlist/'
    GCG = 'https://godzilla-cardgame.com/wordpress/wp-content/images/cardlist/'
    POCG = 'https://palworld-official-cardgame.com/wordpress/wp-content/images/cardlist/'
}
$Sites.ja.Images = $Sites.jp.Images

# Each player has a slot of their own with its own browser source. Visible $null means nothing.
$script:Slots = @{}
foreach ($player in 1, 2) { $script:Slots[$player] = @{ Visible = $null; Revision = 0; Expires = $null } }
$AutoHideSeconds = 15

# ---------------------------------------------------------------------------
# Deck handling
# ---------------------------------------------------------------------------
# $DefaultSite applies to a bare deck code. A full link always names its own site.
function Resolve-DeckLink([string]$Link, [string]$DefaultSite) {
    $Link = "$Link".Trim()
    if (-not $DefaultSite) { $DefaultSite = 'en' }
    if (@('en', 'jp', 'ja') -cnotcontains $DefaultSite) { throw 'Unknown Deck Log site.' }
    if ($Link -match '^[A-Za-z0-9]{3,12}$') { return @{ Site = $DefaultSite; Code = $Link.ToUpper() } }
    if ($Link -match '^(?:https?://)?(?:www\.)?(decklog(?:-en)?)\.bushiroad\.com/(ja/)?view/([A-Za-z0-9]{3,12})/?(?:[?#].*)?$') {
        $site = if ($Matches[1] -eq 'decklog') { 'jp' } elseif ($Matches[2]) { 'ja' } else { 'en' }
        return @{ Site = $site; Code = $Matches[3].ToUpper() }
    }
    throw 'That is not a Deck Log link. Expected something like https://decklog-en.bushiroad.com/view/ABCD or just the deck code.'
}

function Get-FolderPath([string]$Folder) {
    if ($Folder -notmatch '^[A-Z0-9]{3,12}(-jp|-ja)?$') { throw 'Bad deck folder name.' }
    return Join-Path $DataDir $Folder
}

function Read-Deck([string]$Folder) {
    $file = Join-Path (Get-FolderPath $Folder) 'deck.json'
    if (-not [IO.File]::Exists($file)) { throw "Deck $Folder has not been imported." }
    return [IO.File]::ReadAllText($file, $Utf8) | ConvertFrom-Json
}

function Add-Job($Context, $Task, [string]$Kind, $Info) {
    [void]$script:Jobs.Add(@{ Context = $Context; Task = $Task; Kind = $Kind; Info = $Info })
    $script:Deferred = $true    # the response is sent when the task finishes
}

function Start-Import($Context, [string]$Link, [string]$DefaultSite) {
    $ref = Resolve-DeckLink $Link $DefaultSite
    $site = $Sites[$ref.Site]

    $message = New-Object Net.Http.HttpRequestMessage([Net.Http.HttpMethod]::Post, "https://$($site.Host)/$($site.Api)/$($ref.Code)")
    $message.Content = New-Object Net.Http.StringContent('null', $Utf8, 'application/json')
    $message.Headers.Referrer = [Uri]"https://$($site.Host)/view/$($ref.Code)"
    [void]$message.Headers.TryAddWithoutValidation('Accept', 'application/json')
    Add-Job $Context ($DeckClient.SendAsync($message)) 'import' $ref
}

function Complete-Import($ref, [byte[]]$Bytes) {
    $site = $Sites[$ref.Site]
    $data = $Utf8.GetString($Bytes) | ConvertFrom-Json

    if (-not $data -or -not ($data.list -or $data.sub_list -or $data.p_list)) {
        throw "Deck $($ref.Code) was not found (private, deleted, or on the other language site)."
    }
    $game = $site.Games[[int]$data.game_title_id]
    if (-not $game -or -not $site.Images[$game]) { throw "Unsupported game (id $($data.game_title_id))." }

    $folder = $ref.Code
    if ($ref.Site -ne 'en') { $folder = "$($ref.Code)-$($ref.Site)" }

    $cards = New-Object Collections.ArrayList
    $sections = @(
        @{ Key = 'p_list'; Label = 'Ride / Leader / Oshi' },
        @{ Key = 'list'; Label = 'Main deck' },
        @{ Key = 'sub_list'; Label = 'Sub deck' }
    )
    foreach ($section in $sections) {
        foreach ($item in @($data.($section.Key))) {
            if (-not $item -or -not $item.img) { continue }
            $img = "$($item.img)".TrimStart('/')
            if ($img -match '\.\.|:|\\') { continue }
            $idx = $cards.Count
            [void]$cards.Add([ordered]@{
                idx     = $idx
                section = $section.Label
                number  = "$($item.card_number)"
                name    = "$($item.name)"
                count   = [int]$item.num
                url     = $site.Images[$game] + $img
                file    = Get-CardFileName "$($item.card_number)" "$($item.name)" $img
            })
        }
    }

    $deck = [ordered]@{
        folder = $folder
        code   = $ref.Code
        title  = "$($data.title)"
        game   = $game
        cards  = @($cards.ToArray())
        stats  = Get-DeckStats $game $data    # $null for games without stats
    }
    $dir = Get-FolderPath $folder
    [void][IO.Directory]::CreateDirectory($dir)
    # No readable earlier list means nothing to rename or delete.
    $previous = try { (Read-Deck $folder).cards } catch { @() }
    Update-DeckFiles $dir $previous $deck.cards
    [IO.File]::WriteAllText((Join-Path $dir 'deck.json'), (ConvertTo-Json -InputObject $deck -Depth 8), $Utf8)
    Hide-Deck $folder
    return $deck
}

function Get-CardFile($Deck, [int]$Index) {
    $card = @($Deck.cards)[$Index]
    if ($Index -lt 0 -or -not $card) { throw 'No such card.' }
    return @{ Card = $card; Path = (Join-Path (Get-FolderPath $Deck.folder) $card.file) }
}

function Start-Download($Context, [string]$Folder, [int]$Index) {
    $found = Get-CardFile (Read-Deck $Folder) $Index
    if ([IO.File]::Exists($found.Path)) { return Send-Json $Context.Response @{ ok = $true } }
    $url = [string]$found.Card.url
    Add-Job $Context ($ImageClient.GetAsync($url)) 'download' @{ Folder = $Folder; Index = $Index; Url = $url }
}

function Complete-Download($Info, [string]$Type, [byte[]]$Bytes) {
    if ($Type -notlike 'image/*') { throw 'The card site did not return an image.' }
    # The deck may have been deleted or re-imported while the image was on its way.
    $found = Get-CardFile (Read-Deck $Info.Folder) $Info.Index
    if ([string]$found.Card.url -ne $Info.Url) { throw 'The deck changed during the download.' }
    if ([IO.File]::Exists($found.Path)) { return }
    [IO.File]::WriteAllBytes("$($found.Path).part", $Bytes)
    [IO.File]::Move("$($found.Path).part", $found.Path)
}

function Complete-Job($Job) {
    $response = $Job.Context.Response
    try {
        if ($Job.Task.IsCanceled) { throw 'The website took too long to respond.' }
        if ($Job.Task.IsFaulted) { throw "Could not reach the website: $($Job.Task.Exception.GetBaseException().Message)" }
        $web = $Job.Task.Result
        try {
            if (-not $web.IsSuccessStatusCode) { throw "The website answered with error $([int]$web.StatusCode)." }
            $bytes = $web.Content.ReadAsByteArrayAsync().Result
            $type = "$($web.Content.Headers.ContentType)"
        } finally { $web.Dispose() }

        if ($Job.Kind -eq 'import') { Send-Json $response (Complete-Import $Job.Info $bytes) }
        else {
            Complete-Download $Job.Info $type $bytes
            Send-Json $response @{ ok = $true }
        }
    }
    catch {
        $detail = if ($Job.Kind -eq 'import') { "$($Job.Info.Code) ($($Job.Info.Site))" } else { $Job.Info.Url }
        Write-Log "$($Job.Kind) failed for ${detail}: $($_.Exception.Message)"
        try { Send-Json $response @{ error = $_.Exception.Message } 400 } catch { }
    }
    finally { try { $response.Close() } catch { } }
}

# Removes only the files this tool created. Anything else you put in the folder is left alone.
function Remove-Deck([string]$Folder) {
    $deck = Read-Deck $Folder
    $dir = Get-FolderPath $Folder
    Hide-Deck $Folder
    foreach ($card in @($deck.cards)) {
        foreach ($path in (Join-Path $dir $card.file), (Join-Path $dir "$($card.file).part")) {
            if ([IO.File]::Exists($path)) { [IO.File]::Delete($path) }
        }
    }
    [IO.File]::Delete((Join-Path $dir 'deck.json'))
    if (@([IO.Directory]::GetFileSystemEntries($dir)).Count -eq 0) { [IO.Directory]::Delete($dir) }
}

function Get-DeckSummaries {
    $result = @()
    foreach ($dir in (New-Object IO.DirectoryInfo($DataDir)).GetDirectories() | Sort-Object LastWriteTime -Descending) {
        try {
            $deck = Read-Deck $dir.Name
            $result += [ordered]@{ folder = $deck.folder; title = $deck.title; game = $deck.game }
        } catch { }
    }
    return , $result
}

function Set-Visible([int]$Player, $Value, [bool]$AutoHide = $false) {
    $slot = $script:Slots[$Player]
    $slot.Visible = $Value
    $slot.Revision++
    $slot.Expires = if ($Value -and $AutoHide) { [DateTime]::UtcNow.AddSeconds($AutoHideSeconds) } else { $null }
}

# Takes a deck off both players' screens.
function Hide-Deck([string]$Folder) {
    foreach ($player in 1, 2) {
        $shown = $script:Slots[$player].Visible
        if ($shown -and $shown.folder -eq $Folder) { Set-Visible $player $null }
    }
}

function Hide-Expired {
    foreach ($player in 1, 2) {
        $expires = $script:Slots[$player].Expires
        if ($expires -and [DateTime]::UtcNow -ge $expires) { Set-Visible $player $null }
    }
}

function Get-State {
    $players = foreach ($player in 1, 2) {
        $slot = $script:Slots[$player]
        $left = if ($slot.Expires) { [int][Math]::Ceiling(($slot.Expires - [DateTime]::UtcNow).TotalSeconds) } else { $null }
        # The stamp lets the overlay notice a server restart, where the revision starts again at 0.
        [ordered]@{ revision = "$PID-$($slot.Revision)"; visible = $slot.Visible; hidesIn = $left }
    }
    return [ordered]@{ players = @($players) }
}

# 1 unless 2 is asked for.
function Get-Player($Value) {
    if (-not "$Value") { return 1 }
    if (@('1', '2') -notcontains "$Value") { throw 'Player must be 1 or 2.' }
    return [int]"$Value"
}

# ---------------------------------------------------------------------------
# HTTP
# ---------------------------------------------------------------------------
function Send-Bytes($Response, [byte[]]$Bytes, [string]$Type, [int]$Status = 200) {
    $Response.StatusCode = $Status
    $Response.ContentType = $Type
    $Response.Headers['Cache-Control'] = 'no-store'
    $Response.Headers['X-Content-Type-Options'] = 'nosniff'
    $Response.ContentLength64 = $Bytes.Length
    $Response.OutputStream.Write($Bytes, 0, $Bytes.Length)
}

function Send-Json($Response, $Value, [int]$Status = 200) {
    $json = ConvertTo-Json -InputObject $Value -Depth 8 -Compress
    Send-Bytes $Response $Utf8.GetBytes($json) 'application/json; charset=utf-8' $Status
}

function Invoke-Request($Context) {
    $request = $Context.Request
    $response = $Context.Response
    $path = $request.Url.AbsolutePath

    if ($request.HttpMethod -eq 'GET') {
        if ($path -eq '/' -or $path -eq '/panel') {
            return Send-Bytes $response ([IO.File]::ReadAllBytes((Join-Path $Root 'web\panel.html'))) 'text/html; charset=utf-8'
        }
        if ($path -eq '/stats.js') {
            return Send-Bytes $response ([IO.File]::ReadAllBytes((Join-Path $Root 'web\stats.js'))) 'text/javascript; charset=utf-8'
        }
        if ($path -eq '/decklist.js') {
            return Send-Bytes $response ([IO.File]::ReadAllBytes((Join-Path $Root 'web\decklist.js'))) 'text/javascript; charset=utf-8'
        }
        if ($path -eq '/overlay') {
            return Send-Bytes $response ([IO.File]::ReadAllBytes((Join-Path $Root 'web\overlay.html'))) 'text/html; charset=utf-8'
        }
        if ($path -eq '/api/state') { return Send-Json $response (Get-State) }
        if ($path -eq '/api/decks') { return Send-Json $response (Get-DeckSummaries) }
        if ($path -match '^/api/deck/([^/]+)$') { return Send-Json $response (Read-Deck $Matches[1]) }
        if ($path -match '^/img/([^/]+)/(\d{1,4})$') {
            $found = Get-CardFile (Read-Deck $Matches[1]) ([int]$Matches[2])
            if (-not [IO.File]::Exists($found.Path)) { return Send-Json $response @{ error = 'Not downloaded yet.' } 404 }
            $type = switch ([IO.Path]::GetExtension($found.Path)) {
                '.jpg' { 'image/jpeg' } '.jpeg' { 'image/jpeg' } '.webp' { 'image/webp' } '.gif' { 'image/gif' } default { 'image/png' }
            }
            return Send-Bytes $response ([IO.File]::ReadAllBytes($found.Path)) $type
        }
    }

    if ($request.HttpMethod -eq 'POST') {
        # Other websites cannot add this header without a CORS preflight, which is never approved.
        if ($request.Headers['X-Bushi'] -ne '1') { return Send-Json $response @{ error = 'Forbidden.' } 403 }
        $reader = New-Object IO.StreamReader($request.InputStream, $Utf8)
        $text = $reader.ReadToEnd()
        $body = if ($text) { $text | ConvertFrom-Json } else { $null }

        if ($path -eq '/api/import') { return Start-Import $Context $body.link $body.site }
        if ($path -eq '/api/delete') {
            Remove-Deck $body.folder
            return Send-Json $response @{ ok = $true }
        }
        if ($path -eq '/api/download') { return Start-Download $Context $body.folder ([int]$body.idx) }
        if ($path -eq '/api/show') {
            $found = Get-CardFile (Read-Deck $body.folder) ([int]$body.idx)
            if (-not [IO.File]::Exists($found.Path)) { throw 'That card image has not been downloaded.' }
            $rotate = [int]$body.rotate    # degrees clockwise; 0 when not given
            if (@(0, 90, 180, 270) -notcontains $rotate) { throw 'Rotation must be 0, 90, 180 or 270.' }
            Set-Visible (Get-Player $body.player) ([ordered]@{
                folder = [string]$body.folder; idx = [int]$body.idx; name = [string]$found.Card.name
                file = [string]$found.Card.file; rotate = $rotate
            }) ([bool]$body.autoHide)
            return Send-Json $response (Get-State)
        }
        if ($path -eq '/api/show-stats' -or $path -eq '/api/show-deck') {
            $deck = Read-Deck $body.folder
            $type = if ($path -eq '/api/show-stats') { 'stats' } else { 'deck' }
            if ($type -eq 'stats' -and -not $deck.stats) { throw 'That deck has no stats. Import it again.' }
            $title = if ($deck.title) { [string]$deck.title } else { [string]$deck.folder }
            $label = if ($type -eq 'stats') { 'stats' } else { 'deck list' }
            # idx -1 matches no card; the overlay draws the picture from the saved deck.
            Set-Visible (Get-Player $body.player) ([ordered]@{
                type = $type; folder = [string]$body.folder; idx = -1; name = "$title - $label"; file = ''; rotate = 0
                dark = [bool]$body.dark
            }) ([bool]$body.autoHide)
            return Send-Json $response (Get-State)
        }
        if ($path -eq '/api/auto-hide') {
            # Applies the dock's checkbox to whatever is on screen now.
            foreach ($player in 1, 2) {
                $slot = $script:Slots[$player]
                if (-not $slot.Visible) { continue }
                $slot.Expires = if ($body.on) { [DateTime]::UtcNow.AddSeconds($AutoHideSeconds) } else { $null }
            }
            return Send-Json $response (Get-State)
        }
        if ($path -eq '/api/hide') {
            # ?player=1 or ?player=2 (hotkeys) or {"player": n} (dock); neither clears both.
            $which = "$($request.QueryString['player'])"
            if (-not $which -and $body) { $which = "$($body.player)" }
            $players = if ($which) { @(Get-Player $which) } else { @(1, 2) }
            foreach ($player in $players) { Set-Visible $player $null }
            return Send-Json $response (Get-State)
        }
    }

    Send-Json $response @{ error = 'Not found.' } 404
}

$listener = New-Object Net.HttpListener
$listener.Prefixes.Add("http://localhost:$Port/")
try { $listener.Start() }
catch {
    Write-Log "Could not listen on port $Port (is the server already running?): $($_.Exception.Message)"
    exit 1
}
Write-Log "Server started. Panel http://localhost:$Port/  Overlay http://localhost:$Port/overlay  Cards $DataDir"

$parent = if ($ParentPid) { Get-Process -Id $ParentPid -ErrorAction SilentlyContinue } else { $null }
try {
    $pending = $listener.GetContextAsync()
    while ($true) {
        if ($ParentPid -and (-not $parent -or $parent.HasExited)) {
            Write-Log 'Server stopping: OBS has closed.'
            break
        }
        # Wake for a new browser request, a finished background job, or every half second.
        $tasks = [Threading.Tasks.Task[]](@($pending) + @($script:Jobs | ForEach-Object { $_.Task }))
        [void][Threading.Tasks.Task]::WaitAny($tasks, 500)
        Hide-Expired

        foreach ($job in @($script:Jobs | Where-Object { $_.Task.IsCompleted })) {
            $script:Jobs.Remove($job)
            Complete-Job $job
        }

        if (-not $pending.IsCompleted) { continue }
        $context = $pending.Result
        $pending = $listener.GetContextAsync()
        $script:Deferred = $false
        try { Invoke-Request $context }
        catch {
            $message = $_.Exception.Message
            Write-Log "Request $($context.Request.Url.AbsolutePath) failed: $message"
            try { Send-Json $context.Response @{ error = $message } 400 } catch { }
        }
        finally {
            if (-not $script:Deferred) { try { $context.Response.Close() } catch { } }
        }
    }
}
finally { $listener.Stop() }
