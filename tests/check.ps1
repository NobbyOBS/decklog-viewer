# Checks that the viewer (C#) and the OBS plugin (PowerShell) agree on the rules they both implement:
# deck stats, card file names, and what a re-import may rename or delete. The release workflow runs this.
#
#   powershell -File tests\check.ps1            check
#   powershell -File tests\check.ps1 -Update    rewrite tests\expected after an intended stats change
#
# The decks in tests\decks are made up. Keep this file plain ASCII.
param([switch]$Update)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$viewer = Join-Path $root 'Decklog Viewer'
$plugin = Join-Path $root 'Decklog Viewer OBS Plugin'
$utf8 = New-Object Text.UTF8Encoding $false
$work = Join-Path ([IO.Path]::GetTempPath()) ('decklog-check-' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($work)
$script:failed = 0

function Test-Same([string]$What, [string]$Expected, [string]$Actual) {
    if ($Expected.Replace("`r`n", "`n") -ceq $Actual.Replace("`r`n", "`n")) { return }
    $script:failed++
    Write-Host "FAIL: $What`n--- expected`n$Expected`n--- got`n$Actual"
}

try {
    . (Join-Path $plugin 'stats.ps1')
    . (Join-Path $plugin 'cards.ps1')

    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $library = Join-Path $work 'viewer.dll'
    $sources = @(Get-ChildItem -LiteralPath $viewer -Filter *.cs | ForEach-Object { $_.FullName })
    & $compiler /nologo /target:library "/out:$library" /r:System.Net.Http.dll /r:System.Web.Extensions.dll `
        /r:System.Windows.Forms.dll /r:System.Drawing.dll $sources
    if ($LASTEXITCODE -ne 0) { throw 'The viewer sources did not compile.' }
    Add-Type -AssemblyName System.Web.Extensions, System.Windows.Forms, System.Drawing
    $assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($library))
    $json = New-Object Web.Script.Serialization.JavaScriptSerializer

    # --- stats ---
    $statsType = $assembly.GetType('DeckViewer.DeckStats')
    $decks = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'decks') -Filter *.json)
    foreach ($file in $decks) {
        $text = [IO.File]::ReadAllText($file.FullName, $utf8)
        $data = $text | ConvertFrom-Json
        $fromViewer = $statsType::Build($data.game, $json.DeserializeObject($text)).ToText($file.BaseName)
        $saved = ConvertTo-Json -InputObject (Get-DeckStats $data.game $data) -Depth 8
        $fromPlugin = $json.Deserialize($saved, $statsType).ToText($file.BaseName)

        $expected = Join-Path $PSScriptRoot "expected\$($file.BaseName).txt"
        if ($Update) {
            [void][IO.Directory]::CreateDirectory((Split-Path -Parent $expected))
            [IO.File]::WriteAllText($expected, $fromViewer, $utf8)
        }
        Test-Same "$($file.BaseName): viewer against expected" ([IO.File]::ReadAllText($expected, $utf8)) $fromViewer
        Test-Same "$($file.BaseName): plugin against viewer" $fromViewer $fromPlugin
    }

    # --- file names ---
    $filesType = $assembly.GetType('DeckViewer.CardFiles')
    $japanese = -join [char[]](0x30AB, 0x30FC, 0x30C9)
    $names = @(
        @('AB-01/001EN', 'Plain Card', 'set/ab_001.png'),
        @('AB-01/001EN', 'Plain Card', 'set/ab_001_alt.png'),
        @('X', 'Quotes "and" <slashes> \ / : * ? |', 'x.JPG'),
        @('LONG-1', ('very long name ' * 10), 'long.webp'),
        @('JP-1', $japanese, "set/$japanese.png"),
        @('', '', 'noext')
    )
    foreach ($case in $names) {
        Test-Same "file name for $($case[2])" $filesType::Name($case[0], $case[1], $case[2]) (Get-CardFileName $case[0] $case[1] $case[2])
    }
    if ((Get-CardFileName 'A' 'B' 'one.png') -eq (Get-CardFileName 'A' 'B' 'two.png')) {
        $script:failed++; Write-Host 'FAIL: two different pictures got the same file name'
    }

    # --- re-import: rename what we saved, delete what left the deck, never touch other files ---
    $cardType = $assembly.GetType('DeckViewer.Card')
    function New-Card($File, $Url) {
        $card = [Activator]::CreateInstance($cardType)
        $card.file = $File; $card.url = $Url
        return $card
    }
    foreach ($side in 'viewer', 'plugin') {
        $dir = Join-Path $work $side
        [void][IO.Directory]::CreateDirectory($dir)
        foreach ($name in '001 Kept.png', '002 Removed.png', '003 mine.png', 'notes.txt', 'deck.json') {
            [IO.File]::WriteAllText((Join-Path $dir $name), $name)
        }
        $before = @((New-Card '001 Kept.png' 'u1'), (New-Card '002 Removed.png' 'u2'))
        $after = @((New-Card 'Kept (new).png' 'u1'))
        if ($side -eq 'viewer') {
            $listType = [Collections.Generic.List`1].MakeGenericType($cardType)
            $old = [Activator]::CreateInstance($listType); foreach ($c in $before) { $old.Add($c) }
            $new = [Activator]::CreateInstance($listType); foreach ($c in $after) { $new.Add($c) }
            $filesType::Update($dir, $old, $new)
        } else {
            Update-DeckFiles $dir $before $after
        }
        $left = (@(Get-ChildItem -LiteralPath $dir | ForEach-Object { $_.Name } | Sort-Object) -join '; ')
        $want = (@('003 mine.png', 'deck.json', 'Kept (new).png', 'notes.txt' | Sort-Object) -join '; ')
        Test-Same "$side re-import" $want $left
    }

    if ($script:failed) { Write-Host "$($script:failed) check(s) failed."; exit 1 }
    Write-Host "All checks passed: $($decks.Count) decks, $($names.Count) file names, re-import in both programs."
}
finally {
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
}
