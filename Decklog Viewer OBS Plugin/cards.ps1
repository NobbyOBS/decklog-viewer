# Names of the exported card images and tidying a deck folder after a re-import. Used by server.ps1.
# Same rules as ..\Decklog Viewer\CardFiles.cs: change both together (tests\check.ps1 compares them).
# Keep this file plain ASCII (Windows PowerShell 5.1 reads it in the system code page).

function Get-SafeName([string]$Text) {
    $clean = ($Text -replace '[\\/:*?"<>|\x00-\x1f]', '_').Trim(' ', '.')
    if ($clean.Length -gt 60) { $clean = $clean.Substring(0, 60).Trim(' ', '.') }
    return $clean
}

# "NUMBER Name (1a2b3c4d).png". The tag comes from the picture's address on the card site, so the
# name stays the same when the deck is reordered, and two arts of one card never share a file.
function Get-CardFileName([string]$Number, [string]$Name, [string]$Image) {
    $ext = [IO.Path]::GetExtension($Image).ToLowerInvariant()
    if (@('.png', '.jpg', '.jpeg', '.webp', '.gif') -notcontains $ext) { $ext = '.png' }
    $sha = [Security.Cryptography.SHA1]::Create()
    try { $hash = $sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($Image)) } finally { $sha.Dispose() }
    $tag = (($hash[0..3] | ForEach-Object { $_.ToString('x2') }) -join '')
    return ('{0} ({1}){2}' -f (Get-SafeName "$Number $Name"), $tag, $ext).TrimStart()
}

# Called after a deck is read again. $Previous is the card list from the old deck.json, $Cards the new one.
# Only files the old list names are ever renamed or deleted: anything else in the folder is yours.
function Update-DeckFiles([string]$Dir, $Previous, $Cards) {
    $keep = @($Cards | ForEach-Object { "$($_.file)" })
    foreach ($card in @($Cards)) {
        $target = Join-Path $Dir $card.file
        if ([IO.File]::Exists($target)) { continue }
        # Reuse a picture already downloaded under an older name.
        foreach ($old in @($Previous)) {
            if (-not $old -or "$($old.url)" -cne "$($card.url)") { continue }
            $source = Join-Path $Dir ([IO.Path]::GetFileName("$($old.file)"))
            if ([IO.File]::Exists($source)) { [IO.File]::Move($source, $target); break }
        }
    }
    foreach ($old in @($Previous)) {
        if (-not $old -or -not $old.file) { continue }
        $name = [IO.Path]::GetFileName("$($old.file)")
        if ($name -eq 'deck.json' -or $keep -contains $name) { continue }
        foreach ($path in (Join-Path $Dir $name), (Join-Path $Dir "$name.part")) {
            if ([IO.File]::Exists($path)) { [IO.File]::Delete($path) }
        }
    }
}
