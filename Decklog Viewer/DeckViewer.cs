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
        // For sorting; -1 or empty when the game has no such value.
        public int grade { get; set; }          // Vanguard grade, Weiss Schwarz level, hololive bloom level
        public int cost { get; set; }
        public int colour { get; set; }
        public string colourName { get; set; }  // Shadowverse class
    }

    public class Deck
    {
        public string folder { get; set; }
        public string code { get; set; }
        public string title { get; set; }
        public string game { get; set; }
        public List<Card> cards { get; set; }
        public DeckStats stats { get; set; }   // null for unsupported games and decks imported before stats existed
        public bool sortValues { get; set; }   // false for decks imported before sorting existed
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
            var items = new List<IDictionary<string, object>>();   // Deck Log's entry for each card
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
                    items.Add(item);
                    cards.Add(new Card {
                        idx = cards.Count, section = section[1], number = Text(item, "card_number"), name = Text(item, "name"),
                        count = Number(item, "num"), url = img,
                        file = CardFiles.Name(Text(item, "card_number"), Text(item, "name"), img) });
                }
            }
            if (cards.Count == 0) throw new Exception("Deck " + code + " was not found (private, deleted, or on the other language site).");

            string game;
            if (!site.Games.TryGetValue(Number(data, "game_title_id"), out game) || !site.Images.ContainsKey(game))
                throw new Exception("Unsupported game (id " + Text(data, "game_title_id") + ").");
            for (var i = 0; i < cards.Count; i++)
            {
                cards[i].url = site.Images[game] + cards[i].url;
                DeckTools.ReadSortValues(cards[i], game, items[i]);
            }

            var deck = new Deck {
                folder = key == "en" ? code : code + "-" + key, code = code, title = Text(data, "title"), game = game, cards = cards,
                stats = DeckStats.Build(game, data), sortValues = true };

            var dir = FolderPath(deck.folder);
            Directory.CreateDirectory(dir);
            // No readable earlier list means nothing to rename or delete.
            var previous = Read(deck.folder);
            CardFiles.Update(dir, previous == null ? new List<Card>() : previous.cards, cards);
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

        Deck Read(string folder)
        {
            try
            {
                var deck = json.Deserialize<Deck>(File.ReadAllText(Path.Combine(FolderPath(folder), "deck.json"), Encoding.UTF8));
                return deck != null && deck.cards != null && deck.folder == folder ? deck : null;
            }
            catch (Exception) { return null; }   // not a deck folder
        }

        public List<Deck> List()
        {
            return new DirectoryInfo(Root).GetDirectories().OrderByDescending(d => d.LastWriteTime)
                .Select(d => Read(d.Name)).Where(d => d != null).ToList();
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
        readonly ComboBox sort = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        readonly Button copyList = new Button { Text = "Copy list" };
        readonly Button savePicture = new Button { Text = "Save picture" };
        readonly ComboBox otherDecks = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top };
        readonly ListView otherGrid = new ListView { View = View.LargeIcon, MultiSelect = false, HideSelection = false, ShowItemToolTips = true };
        readonly ImageList otherThumbs = new ImageList { ColorDepth = ColorDepth.Depth32Bit };
        readonly SplitContainer split = new SplitContainer { Dock = DockStyle.Fill };
        readonly SplitContainer compareSplit = new SplitContainer { Dock = DockStyle.Fill };
        // Small copies of the card images, so sorting and filtering do not reload every file.
        readonly Dictionary<string, Bitmap> thumbnails = new Dictionary<string, Bitmap>();
        ListView active;            // whichever list the large card was last chosen from
        bool filling;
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

            var toolRow = Row(px, new Control[] { new Label { Text = "Sort by", TextAlign = ContentAlignment.MiddleRight }, sort,
                new Label(), copyList, savePicture }, new[] { 60, 140, 0, 90, 110 });

            thumbs.ImageSize = otherThumbs.ImageSize = new Size(Math.Min(256, px(90)), Math.Min(256, px(126)));
            grid.LargeImageList = thumbs;
            grid.Dock = DockStyle.Fill;
            otherGrid.LargeImageList = otherThumbs;
            otherGrid.Dock = DockStyle.Fill;
            active = grid;

            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = px(34), WrapContents = false };
            foreach (var button in new[] { previous, next }) { button.Size = new Size(px(48), px(28)); buttons.Controls.Add(button); }
            rotate.Size = new Size(px(28), px(28));
            rotate.Tag = "icon";
            buttons.Controls.Add(rotate);
            new ToolTip().SetToolTip(rotate, "Rotate this card (R)");
            caption.Dock = DockStyle.Bottom;
            caption.Height = px(26);
            picture.Dock = DockStyle.Fill;

            // Left: the deck. Middle: the large card. Right: the second deck, when comparing.
            split.SplitterWidth = compareSplit.SplitterWidth = px(6);
            split.Panel1.Controls.Add(grid);
            split.Panel2.Controls.Add(compareSplit);
            compareSplit.Panel1.Controls.Add(picture);
            compareSplit.Panel1.Controls.Add(caption);
            compareSplit.Panel1.Controls.Add(buttons);
            compareSplit.Panel2.Controls.Add(otherGrid);
            compareSplit.Panel2.Controls.Add(otherDecks);
            compareSplit.Panel2Collapsed = !settings.compare;

            status.Dock = DockStyle.Bottom;
            status.Height = px(24);

            // Docking is applied from the last control added to the first.
            Controls.Add(split);
            Controls.Add(toolRow);
            Controls.Add(deckRow);
            Controls.Add(importRow);
            Controls.Add(status);
            Load += delegate { Arrange(); };

            import.Click += async delegate { await ImportDeck(link.Text, settings.site); };
            link.KeyDown += async (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; await ImportDeck(link.Text, settings.site); } };
            options.Click += delegate { OpenSettings(); };
            decks.SelectedIndexChanged += delegate { ShowDeck(); };
            filter.TextChanged += delegate { FillGrid(); };
            sort.SelectedIndexChanged += async delegate { if (!filling) await SortChanged(); };
            otherDecks.SelectedIndexChanged += delegate { if (!filling) { OfferSorts(); FillGrid(); } };
            copyList.Click += delegate { CopyList(); };
            savePicture.Click += delegate { SaveDeckPicture(); };
            delete.Click += delegate { DeleteDeck(); };
            statistics.Click += async delegate { await OpenStats(); };
            openFolder.Click += delegate
            {
                var path = Current == null ? library.Root : library.FolderPath(Current.folder);
                Process.Start("explorer.exe", "\"" + path + "\"");
            };
            foreach (var list in new[] { grid, otherGrid })
            {
                var chosen = list;
                chosen.SelectedIndexChanged += delegate
                {
                    if (filling || chosen.SelectedItems.Count == 0) return;
                    active = chosen;
                    ShowCard();
                };
                // Clicking the card that is already selected in the other list shows it again.
                chosen.MouseClick += delegate { if (active != chosen) { active = chosen; ShowCard(); } };
            }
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

        // Column widths: the large card keeps the middle when a second deck is shown.
        void Arrange()
        {
            try
            {
                split.SplitterDistance = (int)(split.Width * (settings.compare ? 0.34 : 0.55));
                if (settings.compare) compareSplit.SplitterDistance = (int)(compareSplit.Width * 0.48);
            }
            catch (InvalidOperationException) { }   // window too small for these widths: keep what there is
            catch (ArgumentException) { }
        }

        void ApplySettings(Settings chosen)
        {
            var compareChanged = chosen.compare != settings.compare;
            var highlightChanged = chosen.highlight != settings.highlight;
            settings = chosen;
            if (compareChanged)
            {
                compareSplit.Panel2Collapsed = !settings.compare;
                Arrange();
                active = grid;
                FillOtherDecks();
                OfferSorts();
                FillGrid();
            }
            else if (highlightChanged) FillGrid();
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
            otherDecks.Enabled = sort.Enabled = !value;
            delete.Enabled = !value && Current != null;
            statistics.Enabled = copyList.Enabled = savePicture.Enabled = !value && Current != null;
        }

        void RefreshDecks(string select)
        {
            var list = library.List();
            filling = true;
            decks.BeginUpdate();
            decks.Items.Clear();
            foreach (var deck in list) decks.Items.Add(deck);
            decks.EndUpdate();
            if (list.Count > 0) decks.SelectedIndex = Math.Max(0, list.FindIndex(d => d.folder == select));
            ForgetThumbnails();          // images may have been added or replaced
            FillOtherDecks(list);        // after the first deck is chosen, so the second can differ from it
            filling = false;
            ShowDeck();
            if (list.Count == 0) Say("No decks yet. Pick the site, enter a deck code or link, and press Import.");
        }

        void FillOtherDecks(List<Deck> list = null)
        {
            if (list == null) list = decks.Items.Cast<Deck>().ToList();
            var keep = Other == null ? null : Other.folder;
            var current = Current == null ? null : Current.folder;
            var wasFilling = filling;
            filling = true;
            otherDecks.Items.Clear();
            foreach (var deck in list) otherDecks.Items.Add(deck);
            var index = list.FindIndex(d => d.folder == keep);
            if (index < 0) index = list.FindIndex(d => d.folder != current);
            if (list.Count > 0) otherDecks.SelectedIndex = Math.Max(0, index);
            filling = wasFilling;
        }

        Deck Other { get { return otherDecks.SelectedItem as Deck; } }
        Deck Compared { get { return settings.compare ? Other : null; } }
        Deck ActiveDeck { get { return active == otherGrid ? Compared : Current; } }
        string SortBy { get { return sort.SelectedItem as string ?? DeckTools.DeckOrder; } }

        // The sorts that make sense for the game or games on screen.
        void OfferSorts()
        {
            var chosen = SortBy;
            var names = Current == null ? new[] { DeckTools.DeckOrder } : DeckTools.SortsFor(Current.game);
            if (Current != null && Compared != null)
                names = names.Union(DeckTools.SortsFor(Compared.game)).ToArray();
            filling = true;
            sort.Items.Clear();
            sort.Items.AddRange(names);
            sort.SelectedIndex = Math.Max(0, Array.IndexOf(names, chosen));
            filling = false;
        }

        async Task SortChanged()
        {
            if (SortBy != DeckTools.DeckOrder && SortBy != DeckTools.ByCount)
            {
                // Decks imported before sorting existed have to be read again for these.
                foreach (var old in new[] { Current, Compared }.Where(d => d != null && !d.sortValues).Distinct().ToList())
                {
                    var answer = MessageBox.Show(this,
                        "\"" + old + "\" was imported before sorting was added.\n\nRead it from Deck Log again now? Images you already have are kept.",
                        "Sort cards", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                    if (answer != DialogResult.Yes) break;
                    await Reread(old);
                }
            }
            FillGrid();
        }

        // Imports a deck again without losing the choice of decks and sort on screen.
        async Task Reread(Deck deck)
        {
            var main = Current == null ? null : Current.folder;
            var other = Other == null ? null : Other.folder;
            var chosen = SortBy;
            var site = deck.folder.EndsWith("-jp") ? "jp" : deck.folder.EndsWith("-ja") ? "ja" : "en";
            await ImportDeck(deck.code, site);
            filling = true;
            decks.SelectedIndex = decks.Items.Cast<Deck>().ToList().FindIndex(d => d.folder == main);
            otherDecks.SelectedIndex = otherDecks.Items.Cast<Deck>().ToList().FindIndex(d => d.folder == other);
            filling = false;
            ShowDeck();
            var index = sort.Items.IndexOf(chosen);
            filling = true;
            if (index >= 0) sort.SelectedIndex = index;
            filling = false;
        }

        void ShowDeck()
        {
            if (filling) return;
            delete.Enabled = !busy && Current != null;
            statistics.Enabled = copyList.Enabled = savePicture.Enabled = !busy && Current != null;
            active = grid;
            OfferSorts();
            FillGrid();
        }

        void ForgetThumbnails()
        {
            foreach (var old in thumbnails.Values) old.Dispose();
            thumbnails.Clear();
        }

        Bitmap Thumbnail(Deck deck, Card card)
        {
            var path = library.CardPath(deck, card);
            Bitmap result;
            if (thumbnails.TryGetValue(path, out result)) return result;
            var size = thumbs.ImageSize;
            result = new Bitmap(size.Width, size.Height);
            using (var g = Graphics.FromImage(result))
            using (var image = Library.LoadImage(path))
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
            thumbnails[path] = result;
            return result;
        }

        // One list of cards. Given a deck to compare against, cards whose copies differ from it are marked.
        void Fill(ListView list, ImageList images, Deck deck, Deck against)
        {
            list.BeginUpdate();
            list.Items.Clear();
            list.Groups.Clear();
            images.Images.Clear();
            if (deck != null)
            {
                var term = filter.Text.Trim().ToLowerInvariant();
                var groups = new Dictionary<string, ListViewGroup>();
                var mine = DeckTools.Copies(deck);
                var theirs = against == null ? null : DeckTools.Copies(against);
                foreach (var card in DeckTools.Sorted(deck, SortBy))
                {
                    if (term.Length > 0 && !(card.name + " " + card.number).ToLowerInvariant().Contains(term)) continue;
                    ListViewGroup group;
                    if (!groups.TryGetValue(card.section ?? "", out group))
                    {
                        group = new ListViewGroup(card.section ?? "");
                        groups[card.section ?? ""] = group;
                        list.Groups.Add(group);
                    }
                    images.Images.Add(Thumbnail(deck, card));
                    var note = "";
                    var differs = false;
                    if (theirs != null)
                    {
                        int there;
                        var key = DeckTools.NameKey(card);
                        theirs.TryGetValue(key, out there);
                        var here = mine[key];
                        differs = there != here;
                        if (differs)
                        {
                            // Say the total too when this deck splits the card over several entries.
                            var total = here != card.count ? "×" + here + " in all" : "";
                            var elsewhere = there == 0 ? "only here" : "other ×" + there;
                            note = " (" + (total.Length > 0 ? total + ", " : "") + elsewhere + ")";
                        }
                    }
                    var item = new ListViewItem("×" + card.count + note + "  " + card.name, images.Images.Count - 1, group) {
                        Tag = card, ToolTipText = card.number + "  " + card.name + note };
                    if (differs) item.ForeColor = settings.Dark ? Color.Orange : Color.FromArgb(176, 84, 0);
                    list.Items.Add(item);
                }
            }
            list.EndUpdate();
        }

        void FillGrid()
        {
            if (filling) return;
            filling = true;
            Fill(grid, thumbs, Current, settings.highlight ? Compared : null);
            if (settings.compare) Fill(otherGrid, otherThumbs, Compared, settings.highlight ? Current : null);
            else { otherGrid.Items.Clear(); otherThumbs.Images.Clear(); }
            filling = false;
            if (active == otherGrid && otherGrid.Items.Count == 0) active = grid;
            if (active.Items.Count > 0) active.Items[0].Selected = true;
            ShowCard();
        }

        Card Selected { get { return active.SelectedItems.Count > 0 ? (Card)active.SelectedItems[0].Tag : null; } }

        string RotationKey(Card card) { return ActiveDeck.folder + "/" + card.file; }

        void ShowCard()
        {
            var old = picture.Image;
            picture.Image = null;
            if (old != null) old.Dispose();

            var card = Selected;
            var deck = ActiveDeck;
            previous.Enabled = next.Enabled = active.Items.Count > 1;
            rotate.Enabled = false;
            if (card == null || deck == null) { caption.Text = ""; return; }

            caption.Text = card.number + "   " + card.name + "   ×" + card.count;
            var image = Library.LoadImage(library.CardPath(deck, card));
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
            if (active.Items.Count == 0) return;
            // Step in the order shown on screen, which is by section.
            var shown = active.Groups.Cast<ListViewGroup>().SelectMany(g => g.Items.Cast<ListViewItem>()).ToList();
            var index = active.SelectedItems.Count > 0 ? shown.IndexOf(active.SelectedItems[0]) : 0;
            var item = shown[(index + by + shown.Count) % shown.Count];
            item.Selected = true;
            item.Focused = true;
            item.EnsureVisible();
        }

        void CopyList()
        {
            var deck = Current;
            if (deck == null) return;
            try
            {
                Clipboard.SetText(DeckTools.ListText(deck));
                Say("Copied the deck list of \"" + deck + "\".");
            }
            catch (ExternalException) { Say("Another program is using the clipboard. Try again.", true); }
        }

        void SaveDeckPicture()
        {
            var deck = Current;
            if (deck == null) return;
            var name = Regex.Replace((string.IsNullOrEmpty(deck.title) ? "deck" : deck.title) + " " + deck.folder,
                "[\\\\/:*?\"<>|\\x00-\\x1f]", "_");
            using (var dialog = new SaveFileDialog { Filter = "PNG picture|*.png", FileName = name + ".png", Title = "Save deck picture" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    UseWaitCursor = true;
                    using (var image = DeckTools.Picture(deck, DeckTools.Sorted(deck, SortBy),
                        card => Library.LoadImage(library.CardPath(deck, card)), settings.Dark))
                        image.Save(dialog.FileName, System.Drawing.Imaging.ImageFormat.Png);
                    Say("Saved " + dialog.FileName);
                }
                catch (Exception e) { Say("Could not save the picture: " + e.Message, true); }
                finally { UseWaitCursor = false; }
            }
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
