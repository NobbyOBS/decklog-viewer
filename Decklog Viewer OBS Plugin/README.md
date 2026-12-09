# Decklog Viewer OBS Plugin

Paste a Deck Log link, get every card in the deck saved as its own image, and click cards in an
OBS dock to put them on stream. Windows only. Nothing extra to install.

## Setup (once)

Keep this folder somewhere permanent; OBS will point at it.

1. **Script:** OBS > Tools > Scripts > **+** > choose `decklog-viewer-obs.lua`.
   This starts the card server hidden whenever OBS runs, and the server stops when OBS closes.
2. **Control panel:** OBS > Docks > Custom Browser Docks. Name `Decklog Viewer`, URL
   `http://localhost:17817/`. Apply, then drag the dock where you want it.
3. **Overlays:** in your scene, add a **Browser** source with URL
   `http://localhost:17817/overlay`, width `700`, height `1016`. This is **Player 1**. For
   **Player 2**, add another with URL `http://localhost:17817/overlay?player=2`. Move and resize each
   in the preview; that is where its cards appear. Keep them above your camera and game sources.
4. **Hotkeys (optional):** Settings > Hotkeys > `Decklog Viewer: remove card from screen` (clears
   both players), `remove Player 1 from screen` and `remove Player 2 from screen`.

If the dock was blank when you added it, right-click inside it and refresh, or restart OBS.

## Use

- **Player 1** and **Player 2** at the top choose whose screen you are controlling. Each remembers its
  own deck. A red dot means that player has something on screen.
- **Auto-hide 15s** takes each card or picture off screen 15 seconds after you show it. It is on to
  start with; the countdown shows beside the name. Untick it to leave things up.
- **Deck list** puts the whole deck on screen: every card with its number of copies, sized to fit the
  browser source. Cards are small in a 700 x 1016 source; make the source larger if viewers need to
  read them.
- Choose the site in the drop-down left of the import box (**EN**, **JP**, or **JP (EN Site)** for
  Japanese decks on the English site), enter the deck code and press **Import**.
- You can also paste a full link such as `https://decklog-en.bushiroad.com/view/ABCD`; the
  drop-down switches to match the link.
- Click a card to show it. The bar at the top shows what is on screen; press **Remove card** there,
  click the card again, or use the hotkey to take it off. Clicking a different card swaps to it.
- Rest the mouse on a thumbnail for a moment to see a large preview. It does not go on stream.
- For a sideways card, the small **↻** next to **Remove card** turns the card on screen a quarter
  turn per click. The dock remembers that card's rotation.
- **Stats** puts the selected deck's stats picture on the overlay (grade, colour, cost or bloom
  level chart plus card counts), for Vanguard, Weiss Schwarz, Shadowverse: Evolve and hololive.
  Press it again or **Remove stats** to take it off; the remove hotkey works too. Rest the mouse on
  the button to preview it first. The **Light** / **Dark** button switches the colours of the
  stats and deck list pictures, including ones already on screen, and the choice is remembered. Decks imported
  before this need reading from Deck Log again: press **Stats** twice.
- Imported decks stay in the drop-down, so import before you go live.
- To delete a deck, choose it, press **Delete**, then press **Confirm?** within 4 seconds. This
  permanently deletes its exported images (no Recycle Bin). Other files you added to the folder stay.

Card images are saved to `decks\<CODE>\`, named like
`D-LTD01_001EN Astesice, Kairi (3f9a1c2e).png`. The code in brackets identifies the picture, so the
name stays the same when the deck is reordered. A card with four copies is one file; the panel shows
`×4`. Importing a deck again only renames or deletes files the deck list itself named; your own
files in the folder are left alone. Decks saved with the older numbered names switch over the next
time you import them, so repoint any OBS source that used a file directly.

## Supported links

| Link | Site |
|---|---|
| `decklog-en.bushiroad.com/view/CODE` | English |
| `decklog.bushiroad.com/view/CODE` | Japanese |
| `decklog-en.bushiroad.com/ja/view/CODE` | Japanese decks on the English site |

## Troubleshooting

- **"Cannot reach the card server"**: open `server.log` and `startup.log` in this folder (see
  below), or double-click `start-server.cmd` and read the message.
- **Logs:** `server.log` records starts, stops and failed imports or downloads (it rolls over to
  `server.log.old` at 1 MB). `startup.log` holds the console output of the last launch from OBS,
  including errors that stop the server before it can log.
- **The server stopped by itself:** OBS's script starts it again, up to 5 times, and the dock shows
  "Card server is not responding" until it answers. If it keeps stopping, `server.log` says why.
- **A download hangs:** it gives up after 30 seconds and the card controls keep working meanwhile.
  After three failures in a row the import stops; press **Import** again to fetch what is missing.
- **Windows blocks the script** (for example after copying the folder from a download): the OBS
  script already starts the server with PowerShell's script policy bypassed for that one process, so
  this only happens when a company policy forbids that. Then right-click `server.ps1` > Properties >
  Unblock, and the same for `stats.ps1` and `cards.ps1`, or ask whoever manages the PC.
- **Import stops working for every deck**: Deck Log has no public API; this uses the same address
  its own web page uses, which Bushiroad can change without notice.
- **Port 17817 already used**: change `PORT` in `decklog-viewer-obs.lua`, `$Port` in `server.ps1`,
  and the two URLs in OBS.

Card images belong to Bushiroad and the respective rights holders. Check their content guidelines
before using them on monetised streams.
