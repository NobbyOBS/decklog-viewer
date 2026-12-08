# Deck statistics, calculated the way Deck Log's own deck page does it. Used by server.ps1.
# Supported: Vanguard, Weiss Schwarz, Shadowverse: Evolve, hololive OFFICIAL CARD GAME.
# Same rules as ..\Decklog Viewer\Stats.cs: change both together.
# Keep this file plain ASCII (Windows PowerShell 5.1 reads it in the system code page).

function Test-StatsSupport([string]$Game) { return @('VG', 'WS', 'SVE', 'HOCG') -contains $Game }

# Each card carries g_param values g0..g9; -1 means the card has no value.
function Get-StatEntries($Items) {
    $result = New-Object Collections.ArrayList
    foreach ($item in @($Items)) {
        if (-not $item) { continue }
        $g = New-Object int[] 10
        for ($i = 0; $i -lt 10; $i++) {
            $number = 0
            if ($item.g_param -and [int]::TryParse("$($item.g_param."g$i")", [ref]$number)) { $g[$i] = $number } else { $g[$i] = -1 }
        }
        [void]$result.Add(@{ Copies = [int]$item.num; Slot = [int]$item.slot; G = $g })
    }
    return , $result.ToArray()
}

# Sum of g_param[index] x copies.
function Get-StatSum($Cards, [int]$Index) {
    $total = 0
    foreach ($card in $Cards) { if ($card.G[$Index] -gt 0) { $total += $card.G[$Index] * $card.Copies } }
    return $total
}

# Copies of the cards that have g_param[index] set at all.
function Get-StatHaving($Cards, [int]$Index) {
    $total = 0
    foreach ($card in $Cards) { if ($card.G[$Index] -gt 0) { $total += $card.Copies } }
    return $total
}

function New-StatCount([string]$Label, [int]$Value) { return [ordered]@{ label = $Label; value = $Value } }

# One bar per label; a card counts towards the bar whose number is in any of the given fields.
function New-StatChart([string]$Caption, [string[]]$Labels, $Cards, [int[]]$Fields) {
    $values = New-Object int[] $Labels.Count
    foreach ($card in $Cards) {
        foreach ($field in $Fields) {
            $bar = $card.G[$field]
            if ($bar -ge 0 -and $bar -lt $Labels.Count) { $values[$bar] += $card.Copies }
        }
    }
    $bars = for ($i = 0; $i -lt $Labels.Count; $i++) { New-StatCount $Labels[$i] $values[$i] }
    return [ordered]@{ caption = $Caption; bars = @($bars) }
}

function Get-StatName($Table, [string]$Key) {
    if ($Table -and $Key) {
        $name = "$($Table.$Key)"
        if ($name) { return $name }
    }
    return $Key
}

function Get-StatRule([string]$Code, [hashtable]$Names) {
    if ($Code -and $Names.ContainsKey($Code)) { return $Names[$Code] }
    return $Code
}

# Returns $null for games without stats.
function Get-DeckStats([string]$Game, $Data) {
    if (-not (Test-StatsSupport $Game) -or -not $Data) { return $null }

    $rule = "$($Data.deck_param1)"
    $choice = "$($Data.deck_param2)"
    $chosen = $choice -and $choice -ne 'none'
    $main = Get-StatEntries $Data.list
    $sub = Get-StatEntries $Data.sub_list
    # Gloryfinder keeps the leader in the main list; Deck Log leaves it out of every number.
    if ($Game -eq 'SVE' -and $rule -ceq 'G') { $main = @($main | Where-Object { $_.Slot -ne 1 }) }

    $header = @(); $charts = @(); $counts = @(); $subCounts = @(); $max = 50; $subMax = 0
    $total = 0; foreach ($card in $main) { $total += $card.Copies }
    $subTotal = 0; foreach ($card in $sub) { $subTotal += $card.Copies }

    switch ($Game) {
        'VG' {
            $header += 'Regulation: ' + (Get-StatRule $rule @{ D = 'Standard'; V = 'V Premium'; P = 'Premium'; O = 'Other' })
            if ($rule -ceq 'D') { $header += 'Nation: ' + (Get-StatName $Data.s_list3 $choice) }
            elseif ($chosen) { $header += 'Clan: ' + (Get-StatName $Data.s_list2 $choice) }
            else { $header += 'Clan: Not specified' }
            $charts += New-StatChart 'Grade' @('0', '1', '2', '3', '4+') $main @(0)
            $counts += New-StatCount 'Normal Unit' (Get-StatSum $main 1)
            $counts += New-StatCount 'Trigger Unit' (Get-StatSum $main 2)
            $counts += New-StatCount 'Order' (Get-StatSum $main 3)
            if ($sub.Count -gt 0) {
                $subCounts += New-StatCount 'G Unit' ((Get-StatSum $main 4) + (Get-StatHaving $sub 4))
                $subMax = 16
            }
        }
        'WS' {
            $header += 'Deck Construction Rules: ' + (Get-StatRule $rule @{ N = 'Neo Standard'; T = 'Title'; S = 'Standard'; O = 'Other' })
            $header += 'Neo-Standard Title: ' + $(if ($chosen) { Get-StatName $Data.s_list2 $choice } else { 'Not specified' })
            $charts += New-StatChart 'Color' @('Yellow', 'Green', 'Red', 'Blue') $main @(0)
            $counts += New-StatCount 'Character' (Get-StatSum $main 1)
            $counts += New-StatCount 'Event' (Get-StatSum $main 2)
            $counts += New-StatCount 'Climax' (Get-StatSum $main 3)
            $counts += New-StatCount 'Number of Soul Trigger Icons' (Get-StatSum $main 4)
        }
        'SVE' {
            $header += 'Format: ' + (Get-StatRule $rule @{ N = 'Standard'; G = 'Gloryfinder'; O = 'Other' })
            if ($chosen) { $header += 'Deck Construction: ' + (Get-StatName $Data.s_list2 $choice) }
            $charts += New-StatChart 'Cost' @('0', '1', '2', '3', '4', '5', '6', '7', '8+') $main @(0)
            $counts += New-StatCount 'Follower' (Get-StatSum $main 1)
            $counts += New-StatCount 'Spell' (Get-StatSum $main 2)
            $counts += New-StatCount 'Amulet' (Get-StatSum $main 3)
            $subCounts += New-StatCount 'Evolved' ((Get-StatSum $main 4) + (Get-StatHaving $sub 4))
            $subCounts += New-StatCount 'Advanced' ((Get-StatSum $main 5) + (Get-StatHaving $sub 5))
            $subMax = if ($rule -ceq 'G') { 20 } else { 10 }
            if ($rule -ceq 'O') { $max = 0; $subMax = 0 }
        }
        'HOCG' {
            $branch = [string][char]0x2514
            $header += 'Deck Construction Rules: ' + (Get-StatRule $rule @{ S = 'Standard'; O = 'Other' })
            $charts += New-StatChart 'Bloom Level' @('Debut', '1st', '2nd', 'Spot') $main @(0)
            $charts += New-StatChart 'Color' @('White', 'Green', 'Red', 'Blue', 'Purple', 'Yellow', 'Neutral') $main @(9, 8)
            $counts += New-StatCount 'holomem' (Get-StatSum $main 1)
            $counts += New-StatCount "$branch Buzz holomem" (Get-StatSum $main 2)
            $counts += New-StatCount 'Support' (Get-StatSum $main 3)
            $counts += New-StatCount "$branch LIMITED" (Get-StatSum $main 4)
            $subCounts += New-StatCount 'Cheer' ((Get-StatSum $main 5) + (Get-StatHaving $sub 5))
            $subMax = 20
        }
    }

    return [ordered]@{
        header = @($header); charts = @($charts); counts = @($counts); total = $total; max = $max
        subCounts = @($subCounts); subTotal = $subTotal; subMax = $subMax
    }
}
