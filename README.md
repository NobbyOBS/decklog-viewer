# Decklog Viewer

Two Windows programs for Deck Log (Bushi Navi) deck lists. Each folder is complete on its own.

| Folder | What it is |
|---|---|
| [Decklog Viewer](Decklog%20Viewer/README.md) | A desktop program for downloading and browsing a deck's cards and stats. |
| [Decklog Viewer OBS Plugin](Decklog%20Viewer%20OBS%20Plugin/README.md) | An OBS script, dock and overlay for showing cards and stats on stream. |

Some rules exist in both and must be changed together: stats (`Stats.cs` and `stats.ps1`) and card
file names (`CardFiles.cs` and `cards.ps1`). This checks that the two still agree, and the release
workflow runs it before publishing:

```powershell
powershell -File tests\check.ps1
```

Card images belong to Bushiroad and the respective rights holders.