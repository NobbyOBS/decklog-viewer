// Decklog Viewer: Bushinavi / Deck Log card downloader and viewer. No OBS, no server.
// Written for the C# 5 compiler that ships with Windows (see build.cmd).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

// Without this the compiler's output runs with old compatibility settings, including old TLS defaults.
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.7.2")]

namespace DeckViewer
{
    public class Card
    {
        public int idx { get; set; }
        public string section { get; set; }
        public string number { get; set; }
        public string name { get; set; }
        public int count { get; set; }
        public string url { get; set; }
        public string file { get; set; }
    }

    public class Deck
    {
        public string folder { get; set; }
        public string code { get; set; }
        public string title { get; set; }
        public string game { get; set; }
        public List<Card> cards { get; set; }
        public DeckStats stats { get; set; }   // null for unsupported games and decks imported before stats existed
        public override string ToString()
        {
            return (string.IsNullOrEmpty(title) ? "Untitled" : title) + "  (" + folder + ", " + game + ")";
        }
    }

    // ------------------------------------------------------------------------
    // Deck Log access and the files on disk
    // ------------------------------------------------------------------------
    public class Library
    {
        class Site
        {
            public string Host, Api;
            public Dictionary<int, string> Games;
            public Dictionary<string, string> Images;
        }

        // Tables copied from each site's /conf/const.js
        static readonly Dictionary<string, Site> Sites = BuildSites();

        static Dictionary<string, Site> BuildSites()
        {
            var en = new Dictionary<string, string> {
                { "VG", "https://en.cf-vanguard.com/wordpress/wp-content/images/cardlist/" },
                { "WS", "https://en.ws-tcg.com/wordpress/wp-content/images/cardimages/" },
                { "SVE", "https://en.shadowverse-evolve.com/wordpress/wp-content/images/cardlist/" },
                { "GCG", "https://en.godzilla-cardgame.com/wordpress/wp-content/images/cardlist/" },
                { "HOCG", "https://en.hololive-official-cardgame.com/wp-content/images/cardlist/" },
                { "POCG", "https://en.palworld-official-cardgame.com/wordpress/wp-content/images/cardlist/" } };
            var jp = new Dictionary<string, string> {
                { "VG", "https://cf-vanguard.com/wordpress/wp-content/images/cardlist/" },
                { "WS", "https://ws-tcg.com/wordpress/wp-content/images/cardlist/" },
                { "BF", "https://fc-buddyfight.com/wordpress/wp-content/images/card/" },
                { "RE", "https://rebirth-fy.com/wordpress/wp-content/images/cardlist/" },
                { "SVE", "https://shadowverse-evolve.com/wordpress/wp-content/images/cardlist/" },
                { "BLAU", "https://ws-blau.com/wordpress/wp-content/images/cardlist/" },
                { "PDO", "https://dreamorder.com/wordpress/wp-content/images/cardlist/" },
                { "HOCG", "https://hololive-official-cardgame.com/wp-content/images/cardlist/" },
                { "GYC", "https://5hanayome-cardgame.com/wordpress/wp-content/images/cardlist/" },
                { "LLC", "https://llofficial-cardgame.com/wordpress/wp-content/images/cardlist/" },
                { "WSR", "https://ws-rose.com/wordpress/wp-content/images/cardlist/" },
                { "GCG", "https://godzilla-cardgame.com/wordpress/wp-content/images/cardlist/" },
                { "POCG", "https://palworld-official-cardgame.com/wordpress/wp-content/images/cardlist/" } };

            return new Dictionary<string, Site> {
                { "en", new Site { Host = "decklog-en.bushiroad.com", Api = "system/app/api/view", Images = en,
                    Games = new Dictionary<int, string> { {1,"VG"}, {2,"WS"}, {6,"SVE"}, {7,"GCG"}, {8,"HOCG"}, {9,"POCG"} } } },
                { "jp", new Site { Host = "decklog.bushiroad.com", Api = "system/app/api/view", Images = jp,
                    Games = new Dictionary<int, string> { {1,"VG"}, {2,"WS"}, {3,"BF"}, {5,"RE"}, {6,"SVE"}, {7,"BLAU"},
                        {8,"PDO"}, {9,"HOCG"}, {10,"GYC"}, {11,"LLC"}, {12,"WSR"}, {13,"GCG"}, {14,"POCG"} } } },
                { "ja", new Site { Host = "decklog-en.bushiroad.com", Api = "system/app-ja/api/view", Images = jp,
                    Games = new Dictionary<int, string> { {101,"VG"}, {102,"WS"}, {103,"BF"}, {105,"RE"}, {106,"SVE"},
                        {107,"BLAU"}, {108,"HOCG"}, {109,"LLC"}, {110,"WSR"}, {111,"POCG"} } } } };
        }

        public readonly string Root;
        readonly HttpClient web;
        readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 20000000 };

        public Library(string root)
        {
            Root = Path.GetFullPath(root);
            Directory.CreateDirectory(Root);
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            web = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            web.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0");
        }

        // defaultSite applies to a bare deck code. A full link always names its own site.
        public static string[] ResolveLink(string link, string defaultSite)
        {
            link = (link ?? "").Trim();
            if (Regex.IsMatch(link, @"^[A-Za-z0-9]{3,12}$")) return new[] { defaultSite, link.ToUpperInvariant() };
            var m = Regex.Match(link,
                @"^(?:https?://)?(?:www\.)?(decklog(?:-en)?)\.bushiroad\.com/(ja/)?view/([A-Za-z0-9]{3,12})/?(?:[?#].*)?$",
                RegexOptions.IgnoreCase);
            if (!m.Success)
                throw new Exception("That is not a Deck Log link. Expected something like https://decklog-en.bushiroad.com/view/ABCD or just the deck code.");
            var site = m.Groups[1].Value.ToLowerInvariant() == "decklog" ? "jp" : m.Groups[2].Success ? "ja" : "en";
            return new[] { site, m.Groups[3].Value.ToUpperInvariant() };
        }

        static string SafeName(string text)
        {
            var clean = Regex.Replace(text, "[\\\\/:*?\"<>|\\x00-\\x1f]", "_").Trim(' ', '.');
            return clean.Length > 60 ? clean.Substring(0, 60).Trim(' ', '.') : clean;
        }

        static string Text(IDictionary<string, object> map, string key)
        {
            object value;
            return map.TryGetValue(key, out value) && value != null ? Convert.ToString(value) : "";
        }

        static int Number(IDictionary<string, object> map, string key)
        {
            int result;
            return int.TryParse(Text(map, key), out result) ? result : 0;
        }

        public string FolderPath(string folder)
        {
            if (!Regex.IsMatch(folder ?? "", @"^[A-Z0-9]{3,12}(-jp|-ja)?$")) throw new Exception("Bad deck folder name.");
            return Path.Combine(Root, folder);
        }

        public string CardPath(Deck deck, Card card)
        {
            // The file name comes from deck.json: never let it point outside the deck folder.
            return Path.Combine(FolderPath(deck.folder), Path.GetFileName(card.file));
        }

        // Reads the deck list from Deck Log and writes deck.json. Images are fetched separately.
        public async Task<Deck> ImportAsync(string link, string defaultSite)
        {
            var parts = ResolveLink(link, defaultSite);
            var key = parts[0];
            var code = parts[1];
            var site = Sites[key];

            var request = new HttpRequestMessage(HttpMethod.Post, "https://" + site.Host + "/" + site.Api + "/" + code);
            request.Content = new StringContent("null", Encoding.UTF8, "application/json");
            request.Headers.Referrer = new Uri("https://" + site.Host + "/view/" + code);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            string body;
            using (var response = await web.SendAsync(request))
            {
                if (!response.IsSuccessStatusCode) throw new Exception("Deck Log answered with error " + (int)response.StatusCode + ".");
                body = Encoding.UTF8.GetString(await response.Content.ReadAsByteArrayAsync());
            }
            return Save(key, code, json.DeserializeObject(body) as IDictionary<string, object>);
        }

        Deck Save(string key, string code, IDictionary<string, object> data)
        {
            var site = Sites[key];
            var cards = new List<Card>();
            var sections = new[] {
                new[] { "p_list", "Ride / Leader / Oshi" }, new[] { "list", "Main deck" }, new[] { "sub_list", "Sub deck" } };

            foreach (var section in sections)
            {
                object raw;
                if (data == null || !data.TryGetValue(section[0], out raw) || !(raw is IEnumerable)) continue;
                foreach (var item in ((IEnumerable)raw).OfType<IDictionary<string, object>>())
                {
                    var img = Text(item, "img").TrimStart('/');
                    if (img.Length == 0 || img.Contains("..") || img.Contains(":") || img.Contains("\\")) continue;
                    var ext = Path.GetExtension(img).ToLowerInvariant();
                    if (!new[] { ".png", ".jpg", ".jpeg", ".webp", ".gif" }.Contains(ext)) ext = ".png";
                    var index = cards.Count;
                    cards.Add(new Card {
                        idx = index, section = section[1], number = Text(item, "card_number"), name = Text(item, "name"),
                        count = Number(item, "num"), url = img,
                        file = (index + 1).ToString("D3") + " " + SafeName(Text(item, "card_number") + " " + Text(item, "name")) + ext });
                }
            }
            if (cards.Count == 0) throw new Exception("Deck " + code + " was not found (private, deleted, or on the other language site).");

            string game;
            if (!site.Games.TryGetValue(Number(data, "game_title_id"), out game) || !site.Images.ContainsKey(game))
                throw new Exception("Unsupported game (id " + Text(data, "game_title_id") + ").");
            foreach (var card in cards) card.url = site.Images[game] + card.url;

            var deck = new Deck {
                folder = key == "en" ? code : code + "-" + key, code = code, title = Text(data, "title"), game = game, cards = cards,
                stats = DeckStats.Build(game, data) };

            var dir = FolderPath(deck.folder);
            Directory.CreateDirectory(dir);
            // Remove images left over from an earlier version of this deck.
            var keep = new HashSet<string>(cards.Select(c => c.file), StringComparer.OrdinalIgnoreCase);
            foreach (var old in Directory.GetFiles(dir))
            {
                var name = Path.GetFileName(old);
                if (Regex.IsMatch(name, @"^\d{3} ") && !keep.Contains(name)) File.Delete(old);
            }
            File.WriteAllText(Path.Combine(dir, "deck.json"), json.Serialize(deck), new UTF8Encoding(false));
            return deck;
        }

        public async Task DownloadAsync(Deck deck, Card card)
        {
            var path = CardPath(deck, card);
            if (File.Exists(path)) return;
            using (var response = await web.GetAsync(card.url))
            {
                if (!response.IsSuccessStatusCode) throw new Exception("The card site answered with error " + (int)response.StatusCode + ".");
                var type = response.Content.Headers.ContentType;
                if (type == null || !type.MediaType.StartsWith("image/")) throw new Exception("The card site did not return an image.");
                var bytes = await response.Content.ReadAsByteArrayAsync();
                File.WriteAllBytes(path + ".part", bytes);
                File.Move(path + ".part", path);
            }
        }

        public List<Deck> List()
        {
            var result = new List<Deck>();
            foreach (var dir in new DirectoryInfo(Root).GetDirectories().OrderByDescending(d => d.LastWriteTime))
            {
                try
                {
                    var deck = json.Deserialize<Deck>(File.ReadAllText(Path.Combine(FolderPath(dir.Name), "deck.json"), Encoding.UTF8));
                    if (deck != null && deck.cards != null && deck.folder == dir.Name) result.Add(deck);
                }
                catch (Exception) { }   // not a deck folder
            }
            return result;
        }

        // Removes only the files this program created. Anything else in the folder is left alone.
        public void Delete(Deck deck)
        {
            var dir = FolderPath(deck.folder);
            foreach (var card in deck.cards)
            {
                var path = CardPath(deck, card);
                File.Delete(path);
                File.Delete(path + ".part");
            }
            File.Delete(Path.Combine(dir, "deck.json"));
            if (!Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir);
        }

        // Loads without keeping the file locked.
        public static Bitmap LoadImage(string path)
        {
            try
            {
                using (var stream = new MemoryStream(File.ReadAllBytes(path)))
                using (var image = Image.FromStream(stream))
                    return new Bitmap(image);
            }
            catch (Exception) { return null; }
        }
    }

    // ------------------------------------------------------------------------
    // Window
    // ------------------------------------------------------------------------
    public class MainForm : Form
    {
        readonly Library library;
        readonly TextBox link = new TextBox();
        readonly Button import = new Button { Text = "Import" };
        readonly Button options = new Button { Text = "Settings" };
        readonly ComboBox decks = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        readonly TextBox filter = new TextBox();
        readonly Button delete = new Button { Text = "Delete" };
        readonly Button openFolder = new Button { Text = "Open folder" };
        readonly Button statistics = new Button { Text = "Stats" };
        readonly ListView grid = new ListView { View = View.LargeIcon, MultiSelect = false, HideSelection = false, ShowItemToolTips = true };
        readonly PictureBox picture = new PictureBox { SizeMode = PictureBoxSizeMode.Zoom };
        readonly Label caption = new Label { TextAlign = ContentAlignment.MiddleCenter, AutoEllipsis = true };
        readonly Button previous = new Button { Text = "◀" };
        readonly Button next = new Button { Text = "▶" };
        readonly Button rotate = new Button { Text = "↻" };
        readonly Label status = new Label { TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
        readonly ImageList thumbs = new ImageList { ColorDepth = ColorDepth.Depth32Bit };
        readonly Dictionary<string, int> rotations = new Dictionary<string, int>();   // kept while the program is open
        bool busy, statusIsError;
        Settings settings;
        readonly float scale;
        string SettingsPath { get { return Path.Combine(library.Root, "settings.json"); } }

        Deck Current { get { return decks.SelectedItem as Deck; } }

        public MainForm(Library library)
        {
            this.library = library;
            Text = "Decklog Viewer";
            Font = new Font("Segoe UI", 9f);
            settings = Settings.Load(SettingsPath);
            using (var g = CreateGraphics()) scale = g.DpiX / 96f;
            Func<int, int> px = v => (int)(v * scale);

            var area = Screen.PrimaryScreen.WorkingArea;
            ClientSize = new Size(Math.Min(px(1100), area.Width - px(40)), Math.Min(px(720), area.Height - px(60)));
            MinimumSize = new Size(px(720), px(460));
            StartPosition = FormStartPosition.CenterScreen;
            KeyPreview = true;

            var importRow = Row(px, new Control[] { link, import, options }, new[] { 0, 90, 100 });
            var deckRow = Row(px, new Control[] { decks, filter, statistics, delete, openFolder }, new[] { 0, 180, 80, 80, 100 });

            thumbs.ImageSize = new Size(Math.Min(256, px(90)), Math.Min(256, px(126)));
            grid.LargeImageList = thumbs;
            grid.Dock = DockStyle.Fill;

            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = px(34), WrapContents = false };
            foreach (var button in new[] { previous, next }) { button.Size = new Size(px(48), px(28)); buttons.Controls.Add(button); }
            rotate.Size = new Size(px(28), px(28));
            rotate.Tag = "icon";
            buttons.Controls.Add(rotate);
            new ToolTip().SetToolTip(rotate, "Rotate this card (R)");
            caption.Dock = DockStyle.Bottom;
            caption.Height = px(26);
            picture.Dock = DockStyle.Fill;

            var split = new SplitContainer { Dock = DockStyle.Fill, SplitterWidth = px(6) };
            split.Panel1.Controls.Add(grid);
            split.Panel2.Controls.Add(picture);
            split.Panel2.Controls.Add(caption);
            split.Panel2.Controls.Add(buttons);

            status.Dock = DockStyle.Bottom;
            status.Height = px(24);

            // Docking is applied from the last control added to the first.
            Controls.Add(split);
            Controls.Add(deckRow);
            Controls.Add(importRow);
            Controls.Add(status);
            Load += delegate { split.SplitterDistance = (int)(split.Width * 0.55); };

            import.Click += async delegate { await ImportDeck(link.Text, settings.site); };
            link.KeyDown += async (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; await ImportDeck(link.Text, settings.site); } };
            options.Click += delegate { OpenSettings(); };
            decks.SelectedIndexChanged += delegate { ShowDeck(); };
            filter.TextChanged += delegate { FillGrid(); };
            delete.Click += delegate { DeleteDeck(); };
            statistics.Click += async delegate { await OpenStats(); };
            openFolder.Click += delegate
            {
                var path = Current == null ? library.Root : library.FolderPath(Current.folder);
                Process.Start("explorer.exe", "\"" + path + "\"");
            };
            grid.SelectedIndexChanged += delegate { ShowCard(); };
            previous.Click += delegate { Step(-1); };
            next.Click += delegate { Step(1); };
            rotate.Click += delegate { Rotate(); };
            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.R && !(ActiveControl is TextBox) && !(ActiveControl is ComboBox)) { Rotate(); e.SuppressKeyPress = true; }
            };

            link.HandleCreated += delegate { ShowLinkHint(); };
            filter.HandleCreated += delegate { SetHint(filter, "Filter cards"); };
            Load += delegate { Theme.Apply(this, settings.Dark); };
            RefreshDecks(null);
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, string lParam);

        // Grey hint text inside an empty box (EM_SETCUEBANNER).
        static void SetHint(TextBox box, string hint)
        {
            SendMessage(box.Handle, 0x1501, (IntPtr)1, hint);
        }

        // Says which site a bare code will be looked up on, since that is chosen in Settings.
        void ShowLinkHint()
        {
            SetHint(link, "Deck code (" + settings.SiteName + ") or full Deck Log URL");
        }

        void OpenSettings()
        {
            using (var dialog = new SettingsForm(settings, scale))
                if (dialog.ShowDialog(this) == DialogResult.OK) ApplySettings(dialog.Chosen);
        }

        void ApplySettings(Settings chosen)
        {
            settings = chosen;
            Theme.Apply(this, settings.Dark);
            // Changing the theme recreates some boxes, which drops their hints.
            ShowLinkHint();
            SetHint(filter, "Filter cards");
            Say(status.Text, statusIsError);
            try { settings.Save(SettingsPath); }
            catch (Exception e) { Say("Settings apply now but could not be saved: " + e.Message, true); }
        }

        static TableLayoutPanel Row(Func<int, int> px, Control[] controls, int[] widths)
        {
            var row = new TableLayoutPanel { Dock = DockStyle.Top, Height = px(34), ColumnCount = controls.Length, RowCount = 1 };
            for (var i = 0; i < controls.Length; i++)
            {
                row.ColumnStyles.Add(widths[i] == 0
                    ? new ColumnStyle(SizeType.Percent, 100)
                    : new ColumnStyle(SizeType.Absolute, px(widths[i])));
                controls[i].Anchor = AnchorStyles.Left | AnchorStyles.Right;
                if (controls[i] is Button) controls[i].Height = px(28);
                row.Controls.Add(controls[i], i, 0);
            }
            return row;
        }

        void Say(string text, bool error = false)
        {
            status.Text = text;
            statusIsError = error;
            status.ForeColor = error ? (settings.Dark ? Color.Salmon : Color.Firebrick)
                : (settings.Dark ? Theme.DarkText : SystemColors.ControlText);
        }

        void SetBusy(bool value)
        {
            busy = value;
            import.Enabled = decks.Enabled = !value;
            delete.Enabled = !value && Current != null;
            statistics.Enabled = !value && Current != null;
        }

        void RefreshDecks(string select)
        {
            var list = library.List();
            decks.BeginUpdate();
            decks.Items.Clear();
            foreach (var deck in list) decks.Items.Add(deck);
            decks.EndUpdate();
            var index = list.FindIndex(d => d.folder == select);
            if (list.Count > 0) decks.SelectedIndex = Math.Max(0, index);
            else
            {
                ShowDeck();
                Say("No decks yet. Pick the site, enter a deck code or link, and press Import.");
            }
        }

        void ShowDeck()
        {
            delete.Enabled = !busy && Current != null;
            statistics.Enabled = !busy && Current != null;
            FillGrid();
        }

        Bitmap Thumbnail(Card card)
        {
            var size = thumbs.ImageSize;
            var result = new Bitmap(size.Width, size.Height);
            using (var g = Graphics.FromImage(result))
            using (var image = Library.LoadImage(library.CardPath(Current, card)))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                if (image == null)
                {
                    g.Clear(Color.Gainsboro);
                    TextRenderer.DrawText(g, "not\ndownloaded", Font, new Rectangle(Point.Empty, size), Color.DimGray,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
                }
                else
                {
                    var fit = Math.Min((float)size.Width / image.Width, (float)size.Height / image.Height);
                    var w = image.Width * fit;
                    var h = image.Height * fit;
                    g.DrawImage(image, (size.Width - w) / 2, (size.Height - h) / 2, w, h);
                }
            }
            return result;
        }

        void FillGrid()
        {
            grid.BeginUpdate();
            grid.Items.Clear();
            grid.Groups.Clear();
            thumbs.Images.Clear();
            var deck = Current;
            if (deck != null)
            {
                var term = filter.Text.Trim().ToLowerInvariant();
                var groups = new Dictionary<string, ListViewGroup>();
                foreach (var card in deck.cards)
                {
                    if (term.Length > 0 && !(card.name + " " + card.number).ToLowerInvariant().Contains(term)) continue;
                    ListViewGroup group;
                    if (!groups.TryGetValue(card.section ?? "", out group))
                    {
                        group = new ListViewGroup(card.section ?? "");
                        groups[card.section ?? ""] = group;
                        grid.Groups.Add(group);
                    }
                    using (var thumb = Thumbnail(card))
                    {
                        thumbs.Images.Add(thumb);
                        var handle = thumbs.Handle;    // copies the picture before it is disposed
                    }
                    grid.Items.Add(new ListViewItem("×" + card.count + "  " + card.name, thumbs.Images.Count - 1, group) {
                        Tag = card, ToolTipText = card.number + "  " + card.name });
                }
            }
            grid.EndUpdate();
            if (grid.Items.Count > 0) grid.Items[0].Selected = true;
            else ShowCard();
        }

        Card Selected { get { return grid.SelectedItems.Count > 0 ? (Card)grid.SelectedItems[0].Tag : null; } }

        string RotationKey(Card card) { return Current.folder + "/" + card.file; }

        void ShowCard()
        {
            var old = picture.Image;
            picture.Image = null;
            if (old != null) old.Dispose();

            var card = Selected;
            previous.Enabled = next.Enabled = grid.Items.Count > 1;
            rotate.Enabled = false;
            if (card == null || Current == null) { caption.Text = ""; return; }

            caption.Text = card.number + "   " + card.name + "   ×" + card.count;
            var image = Library.LoadImage(library.CardPath(Current, card));
            if (image == null) { caption.Text += "   (image not downloaded: import the deck again)"; return; }
            int turned;
            if (rotations.TryGetValue(RotationKey(card), out turned))
                for (var i = 0; i < turned; i++) image.RotateFlip(RotateFlipType.Rotate90FlipNone);
            picture.Image = image;
            rotate.Enabled = true;
        }

        void Rotate()
        {
            var card = Selected;
            if (card == null || picture.Image == null) return;
            int turned;
            rotations.TryGetValue(RotationKey(card), out turned);
            rotations[RotationKey(card)] = (turned + 1) % 4;
            picture.Image.RotateFlip(RotateFlipType.Rotate90FlipNone);
            picture.Refresh();
        }

        void Step(int by)
        {
            if (grid.Items.Count == 0) return;
            var index = grid.SelectedIndices.Count > 0 ? grid.SelectedIndices[0] : 0;
            index = (index + by + grid.Items.Count) % grid.Items.Count;
            grid.Items[index].Selected = true;
            grid.Items[index].Focused = true;
            grid.EnsureVisible(index);
        }

        async Task OpenStats()
        {
            var deck = Current;
            if (busy || deck == null) return;
            if (!DeckStats.Supports(deck.game))
            {
                Say("Stats are available for Vanguard, Weiss Schwarz, Shadowverse: Evolve and hololive decks only.", true);
                return;
            }
            if (deck.stats == null)
            {
                var answer = MessageBox.Show(this,
                    "This deck was imported before stats were added.\n\nRead it from Deck Log again now? Images you already have are kept.",
                    "Deck stats", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (answer != DialogResult.Yes) return;
                var site = deck.folder.EndsWith("-jp") ? "jp" : deck.folder.EndsWith("-ja") ? "ja" : "en";
                await ImportDeck(deck.code, site);
                var fresh = Current;
                if (fresh == null || fresh.folder != deck.folder || fresh.stats == null) return;   // the status line says why
                deck = fresh;
            }
            using (var window = new StatsForm(deck, settings.Dark, scale)) window.ShowDialog(this);
        }

        async Task ImportDeck(string input, string defaultSite)
        {
            if (busy || input.Trim().Length == 0) return;
            SetBusy(true);
            try
            {
                Say("Reading deck list...");
                var deck = await library.ImportAsync(input, defaultSite);

                int failed = 0, inARow = 0;
                var lastError = "";
                for (var i = 0; i < deck.cards.Count; i++)
                {
                    Say("Downloading card " + (i + 1) + " of " + deck.cards.Count + "...");
                    try { await library.DownloadAsync(deck, deck.cards[i]); inARow = 0; }
                    catch (Exception e)
                    {
                        failed++;
                        lastError = Describe(e);
                        // The card site is probably down: do not wait out a timeout for every card.
                        if (++inARow == 3) { failed += deck.cards.Count - i - 1; break; }
                    }
                }
                filter.Text = "";
                RefreshDecks(deck.folder);
                if (failed > 0) Say(failed + " card image(s) not downloaded (" + lastError + ") Press Import again to retry.", true);
                else Say("Saved " + deck.cards.Count + " cards to " + library.FolderPath(deck.folder));
            }
            catch (Exception e) { Say(Describe(e), true); }
            finally { SetBusy(false); }
        }

        static string Describe(Exception e)
        {
            if (e is TaskCanceledException) return "The website took too long to respond.";
            if (e is HttpRequestException) return "Could not reach the website. Check your internet connection.";
            return e.Message;
        }

        void DeleteDeck()
        {
            var deck = Current;
            if (busy || deck == null) return;
            var answer = MessageBox.Show(this,
                "Delete \"" + deck + "\" and its downloaded images?\n\nThey do not go to the Recycle Bin.",
                "Delete deck", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (answer != DialogResult.Yes) return;
            try
            {
                library.Delete(deck);
                RefreshDecks(null);
                Say("Deleted \"" + deck + "\".");
            }
            catch (Exception e) { Say(e.Message, true); }
        }
    }

    static class Program
    {
        [DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();

        [STAThread]
        static void Main(string[] args)
        {
            SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                // Cards go in "decks" next to the program, or in the folder given as the first argument.
                var root = args.Length > 0 ? args[0] : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "decks");
                Application.Run(new MainForm(new Library(root)));
            }
            catch (Exception e)
            {
                MessageBox.Show(e.Message, "Decklog Viewer", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
