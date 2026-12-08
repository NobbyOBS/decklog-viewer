# Decklog Viewer

Downloads the card images of a Deck Log (Bushi Navi) deck and lets you look through them.
It is a normal Windows program: no OBS, no server, nothing to install.

## Run

Double-click **`Decklog Viewer.exe`**. If it is not there yet, double-click `build.cmd` first.

## Use

1. Enter a deck code or paste a link, and press **Import**. A bare code is looked up on the default
   site (shown in the box's hint); a full link always uses the site in the link.
2. Click a card on the left to see it large on the right. Use the arrow buttons or your arrow keys
   to move between cards.
3. The small **↻** (or the **R** key) turns a card a quarter turn. Rotations last until you close
   the program; the image files are not changed.
4. **Filter cards** searches by name or card number. **Open folder** shows the image files.
5. **Delete** removes the selected deck and its images permanently, after asking.

## Deck stats

Choose a deck and press **Stats** (**Esc** closes the window). It shows the same figures as the
deck's page on Deck Log:

| Game | Chart | Counts |
|---|---|---|
| Vanguard | Grade | Normal Unit, Trigger Unit, Order, G Unit (if the deck has a G deck) |
| Weiss Schwarz | Color | Character, Event, Climax, Soul trigger icons |
| Shadowverse: Evolve | Cost | Follower, Spell, Amulet, Evolved, Advanced |
| hololive | Bloom Level, Color | holomem, Buzz holomem, Support, LIMITED, Cheer |

Plus the deck's rules, nation, clan, title or class where it has one, and the card totals. Other
games have no stats.

**Copy stats** (or **Ctrl+C**) puts everything in the window on the clipboard as plain text.
**Copy picture** copies the whole page of charts and counts as an image, in the current light or dark
theme, ready to paste into a chat, document or image editor.

A deck imported before stats were added has none stored. Pressing **Stats** offers to read it from
Deck Log again; images you already have are kept.

## Settings

Press **Settings**, make your choices, then **Save**:

- **Default site for deck codes:** **EN**, **JP**, or **JP (EN Site)**.
- **Appearance:** **Light** or **Dark**.

Both are remembered in `decks\settings.json`. In dark mode the card list's scroll bar and the delete
confirmation box stay light.

## Files

Images are saved in `decks\<CODE>\` next to the program, one file per card entry. Decks imported
in Decklog Viewer OBS Plugin are kept separately; to see one here, copy its folder from the plugin's `decks`
folder into this program's `decks` folder and restart.

You can move `Decklog Viewer.exe` anywhere; it makes its `decks` folder beside itself.

## Rebuild

After editing `DeckViewer.cs`, `Settings.cs` or `Stats.cs`, close the program and run `build.cmd`. It uses the C# compiler that
comes with Windows.

Deck Log has no public API, so a change on Bushiroad's side could stop imports working. Card images
belong to Bushiroad and the respective rights holders.
