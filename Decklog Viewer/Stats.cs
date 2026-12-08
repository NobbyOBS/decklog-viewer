// Deck statistics, calculated the way Deck Log's own deck page does it, and the window that draws them.
// Supported: Vanguard, Weiss Schwarz, Shadowverse: Evolve, hololive OFFICIAL CARD GAME.
//
// Every card from Deck Log carries "g_param" values g0..g9. g0 is the main chart (grade, colour,
// cost or bloom level) and g1..g5 are the per-category counts. The tables below come from Deck Log's
// /conf/const.js and its graph component.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace DeckViewer
{
    public class Count
    {
        public string label { get; set; }
        public int value { get; set; }
    }

    public class Chart
    {
        public string caption { get; set; }
        public List<Count> bars { get; set; }
    }

    public class DeckStats
    {
        public List<string> header { get; set; }
        public List<Chart> charts { get; set; }
        public List<Count> counts { get; set; }
        public int total { get; set; }
        public int max { get; set; }            // 0: no fixed size
        public List<Count> subCounts { get; set; }
        public int subTotal { get; set; }
        public int subMax { get; set; }

        public static bool Supports(string game)
        {
            return game == "VG" || game == "WS" || game == "SVE" || game == "HOCG";
        }

        // Plain text of everything the stats window shows, for pasting elsewhere.
        public string ToText(string title)
        {
            var text = new System.Text.StringBuilder();
            text.AppendLine(title);
            foreach (var line in header) text.AppendLine(line);
            foreach (var chart in charts)
            {
                text.AppendLine().AppendLine(chart.caption);
                foreach (var bar in chart.bars) text.AppendLine("  " + bar.label + ": " + bar.value);
            }
            Action<List<Count>, int, int> section = (lines, cards, limit) =>
            {
                text.AppendLine();
                foreach (var line in lines) text.AppendLine(line.label + ": " + line.value);
                text.AppendLine((limit > 0 ? cards + " / " + limit : cards.ToString()) + " pcs");
            };
            section(counts, total, max);
            if (subCounts.Count > 0) section(subCounts, subTotal, subMax);
            return text.ToString();
        }

        class Entry
        {
            public int Copies;
            public int Slot;
            public int[] G = new int[10];      // -1 when the card has no value
        }

        static string Text(IDictionary<string, object> map, string key)
        {
            object value;
            return map != null && map.TryGetValue(key, out value) && value != null ? Convert.ToString(value) : "";
        }

        static int Number(IDictionary<string, object> map, string key, int missing)
        {
            int result;
            return int.TryParse(Text(map, key), out result) ? result : missing;
        }

        static IDictionary<string, object> Map(IDictionary<string, object> map, string key)
        {
            object value;
            return map != null && map.TryGetValue(key, out value) ? value as IDictionary<string, object> : null;
        }

        static List<Entry> Entries(IDictionary<string, object> data, string key)
        {
            var result = new List<Entry>();
            object raw;
            if (!data.TryGetValue(key, out raw) || !(raw is IEnumerable)) return result;
            foreach (var item in ((IEnumerable)raw).OfType<IDictionary<string, object>>())
            {
                var entry = new Entry { Copies = Number(item, "num", 0), Slot = Number(item, "slot", 0) };
                var g = Map(item, "g_param");
                for (var i = 0; i < 10; i++) entry.G[i] = Number(g, "g" + i, -1);
                result.Add(entry);
            }
            return result;
        }

        // Sum of g_param[index] x copies.
        static int Sum(IEnumerable<Entry> cards, int index)
        {
            return cards.Where(c => c.G[index] > 0).Sum(c => c.G[index] * c.Copies);
        }

        // Copies of the cards that have g_param[index] set at all.
        static int Having(IEnumerable<Entry> cards, int index)
        {
            return cards.Where(c => c.G[index] > 0).Sum(c => c.Copies);
        }

        // One bar per label; a card counts towards the bar whose number is in any of the given fields.
        static Chart MakeChart(string caption, string[] labels, List<Entry> cards, params int[] fields)
        {
            var values = new int[labels.Length];
            foreach (var card in cards)
                foreach (var field in fields)
                    if (card.G[field] >= 0 && card.G[field] < labels.Length) values[card.G[field]] += card.Copies;
            return new Chart { caption = caption, bars = labels.Select((l, i) => new Count { label = l, value = values[i] }).ToList() };
        }

        static string Lookup(IDictionary<string, object> data, string table, string key)
        {
            var name = Text(Map(data, table), key);
            return name.Length > 0 ? name : key;
        }

        static string Rule(string code, string pairs)
        {
            foreach (var pair in pairs.Split(','))
            {
                var parts = pair.Split('=');
                if (parts[0] == code) return parts[1];
            }
            return code;
        }

        public static DeckStats Build(string game, IDictionary<string, object> data)
        {
            if (!Supports(game) || data == null) return null;

            var rule = Text(data, "deck_param1");
            var choice = Text(data, "deck_param2");
            var chosen = choice.Length > 0 && choice != "none";
            var main = Entries(data, "list");
            var sub = Entries(data, "sub_list");
            // Gloryfinder keeps the leader in the main list; Deck Log leaves it out of every number.
            if (game == "SVE" && rule == "G") main = main.Where(c => c.Slot != 1).ToList();

            var s = new DeckStats {
                header = new List<string>(), charts = new List<Chart>(), counts = new List<Count>(), subCounts = new List<Count>(),
                total = main.Sum(c => c.Copies), max = 50, subTotal = sub.Sum(c => c.Copies) };

            Action<string, int> count = (label, value) => s.counts.Add(new Count { label = label, value = value });
            Action<string, int> subCount = (label, value) => s.subCounts.Add(new Count { label = label, value = value });
            var both = main.Concat(sub).ToList();

            if (game == "VG")
            {
                s.header.Add("Regulation: " + Rule(rule, "D=Standard,V=V Premium,P=Premium,O=Other"));
                if (rule == "D") s.header.Add("Nation: " + Lookup(data, "s_list3", choice));
                else s.header.Add("Clan: " + (chosen ? Lookup(data, "s_list2", choice) : "Not specified"));
                s.charts.Add(MakeChart("Grade", new[] { "0", "1", "2", "3", "4+" }, main, 0));
                count("Normal Unit", Sum(main, 1));
                count("Trigger Unit", Sum(main, 2));
                count("Order", Sum(main, 3));
                if (sub.Count > 0)
                {
                    subCount("G Unit", Sum(main, 4) + Having(sub, 4));
                    s.subMax = 16;
                }
            }
            else if (game == "WS")
            {
                s.header.Add("Deck Construction Rules: " + Rule(rule, "N=Neo Standard,T=Title,S=Standard,O=Other"));
                s.header.Add("Neo-Standard Title: " + (chosen ? Lookup(data, "s_list2", choice) : "Not specified"));
                s.charts.Add(MakeChart("Color", new[] { "Yellow", "Green", "Red", "Blue" }, main, 0));
                count("Character", Sum(main, 1));
                count("Event", Sum(main, 2));
                count("Climax", Sum(main, 3));
                count("Number of Soul Trigger Icons", Sum(main, 4));
            }
            else if (game == "SVE")
            {
                s.header.Add("Format: " + Rule(rule, "N=Standard,G=Gloryfinder,O=Other"));
                if (chosen) s.header.Add("Deck Construction: " +Lookup(data, "s_list2", choice));
                s.charts.Add(MakeChart("Cost", new[] { "0", "1", "2", "3", "4", "5", "6", "7", "8+" }, main, 0));
                count("Follower", Sum(main, 1));
                count("Spell", Sum(main, 2));
                count("Amulet", Sum(main, 3));
                subCount("Evolved", Sum(main, 4) + Having(sub, 4));
                subCount("Advanced", Sum(main, 5) + Having(sub, 5));
                s.subMax = rule == "G" ? 20 : 10;
                if (rule == "O") { s.max = 0; s.subMax = 0; }
            }
            else   // HOCG
            {
                s.header.Add("Deck Construction Rules: " + Rule(rule, "S=Standard,O=Other"));
                s.charts.Add(MakeChart("Bloom Level", new[] { "Debut", "1st", "2nd", "Spot" }, main, 0));
                s.charts.Add(MakeChart("Color", new[] { "White", "Green", "Red", "Blue", "Purple", "Yellow", "Neutral" }, main, 9, 8));
                count("holomem", Sum(main, 1));
                count("└ Buzz holomem", Sum(main, 2));
                count("Support", Sum(main, 3));
                count("└ LIMITED", Sum(main, 4));
                subCount("Cheer", Sum(main, 5) + Having(sub, 5));
                s.subMax = 20;
            }
            return s;
        }
    }

    public class StatsForm : Form
    {
        readonly DeckStats stats;
        readonly bool dark;
        readonly float scale;
        readonly Panel canvas = new Panel { Dock = DockStyle.Fill, AutoScroll = true };

        readonly Button copy = new Button { Text = "Copy stats" };
        readonly Button copyImage = new Button { Text = "Copy picture" };
        readonly string copyText;

        const int PageWidth = 640;
        const int BarHeight = 40;     // strip under the page that holds the Copy buttons

        void CopyStats()
        {
            PutOnClipboard(copy, () => Clipboard.SetText(copyText));
        }

        void CopyPicture()
        {
            PutOnClipboard(copyImage, () => { using (var picture = RenderPicture()) Clipboard.SetImage(picture); });
        }

        static void PutOnClipboard(Button button, Action put)
        {
            try
            {
                put();
                button.Text = "Copied";
            }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                button.Text = "Try again";     // another program is holding the clipboard
            }
        }

        // The whole page at full width, including anything scrolled out of view, without the buttons.
        Bitmap RenderPicture()
        {
            var picture = new Bitmap((int)(PageWidth * scale), (int)(Height96() * scale));
            using (var g = Graphics.FromImage(picture))
            {
                g.Clear(dark ? Theme.DarkBack : Color.White);
                Draw(g, picture.Width, Point.Empty);
            }
            return picture;
        }

        public StatsForm(Deck deck, bool dark, float scale)
        {
            stats = deck.stats;
            this.dark = dark;
            this.scale = scale;
            Text = "Stats - " + deck;
            Font = new Font("Segoe UI", 9f);
            ShowInTaskbar = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            var area = Screen.PrimaryScreen.WorkingArea;
            ClientSize = new Size((int)((PageWidth + 20) * scale),
                Math.Min((int)((Height96() + 6 + BarHeight) * scale), area.Height - (int)(60 * scale)));
            MinimumSize = new Size((int)(420 * scale), (int)(300 * scale));

            // DoubleBuffered is protected on Panel; without it the chart flickers while resizing.
            typeof(Panel).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .SetValue(canvas, true, null);
            canvas.AutoScrollMinSize = new Size((int)(400 * scale), (int)(Height96() * scale));
            canvas.Paint += (s, e) => Draw(e.Graphics, canvas.ClientSize.Width, canvas.AutoScrollPosition);
            canvas.Resize += delegate { canvas.Invalidate(); };
            canvas.Scroll += delegate { canvas.Invalidate(); };
            copyText = stats.ToText(deck.ToString());
            var bar = new Panel { Dock = DockStyle.Bottom, Height = (int)(BarHeight * scale) };
            copy.Size = new Size((int)(110 * scale), (int)(28 * scale));
            copy.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            bar.Width = ClientSize.Width;      // set before placing, so the right anchor measures correctly
            copy.Location = new Point(bar.Width - copy.Width - (int)(20 * scale), (int)(6 * scale));
            copy.Click += delegate { CopyStats(); };
            bar.Controls.Add(copy);
            copyImage.Size = copy.Size;
            copyImage.Anchor = copy.Anchor;
            copyImage.Location = new Point(copy.Left - copyImage.Width - (int)(8 * scale), copy.Top);
            copyImage.Click += delegate { CopyPicture(); };
            bar.Controls.Add(copyImage);
            Controls.Add(canvas);
            Controls.Add(bar);
            Load += delegate { Theme.Apply(this, dark); };
            KeyPreview = true;
            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape) Close();
                if (e.Control && e.KeyCode == Keys.C) { CopyStats(); e.SuppressKeyPress = true; }
            };
        }

        // Height of the page at 96 dpi; must match what Draw lays out.
        int Height96()
        {
            var result = 12 + HeaderHeight() + stats.charts.Count * 196 + 12 + stats.counts.Count * 28 + 16;
            if (stats.subCounts.Count > 0) result += Math.Max(40, stats.subCounts.Count * 28) + 24;   // the pcs total needs 40
            return result;
        }

        int HeaderHeight() { return 20 + stats.header.Count * 28; }

        // viewWidth is in pixels; the page is centred in it.
        void Draw(Graphics g, int viewWidth, Point offset)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.TranslateTransform(offset.X, offset.Y);
            g.ScaleTransform(scale, scale);
            var width = Math.Max(400, Math.Min(PageWidth, viewWidth / scale));
            var left = Math.Max(0, (viewWidth / scale - width) / 2) + 20;
            var inner = width - 40;

            var text = dark ? Theme.DarkText : Color.FromArgb(34, 34, 34);
            var muted = dark ? Color.FromArgb(169, 173, 186) : Color.FromArgb(105, 105, 105);
            var plot = dark ? Theme.DarkField : Color.FromArgb(238, 238, 238);

            // Font sizes are in page units, so they scale with the rest of the drawing.
            using (var normal = new Font("Segoe UI", 15f, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var bold = new Font("Segoe UI", 15f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var small = new Font("Segoe UI", 13f, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var big = new Font("Segoe UI", 28f, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var centre = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center,
                       Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            using (var ink = new SolidBrush(text))
            using (var grey = new SolidBrush(muted))
            {
                var y = 12f;
                using (var navy = new SolidBrush(Color.FromArgb(22, 40, 90)))
                    Rounded(g, navy, new RectangleF(left, y, inner, HeaderHeight()), 14);
                for (var i = 0; i < stats.header.Count; i++)
                    g.DrawString(stats.header[i], normal, Brushes.White, new RectangleF(left + 8, y + 10 + i * 28, inner - 16, 28), centre);
                y += HeaderHeight();

                foreach (var chart in stats.charts)
                {
                    g.DrawString(chart.caption, bold, ink, new RectangleF(left, y + 8, inner, 24), centre);
                    var box = new RectangleF(left, y + 40, inner, 140);
                    using (var fill = new SolidBrush(plot)) g.FillRectangle(fill, box);
                    var slot = box.Width / chart.bars.Count;
                    var highest = Math.Max(20, chart.bars.Max(b => b.value));    // same scale rule as Deck Log
                    for (var i = 0; i < chart.bars.Count; i++)
                    {
                        var bar = chart.bars[i];
                        var middle = box.X + slot * (i + 0.5f);
                        var height = 88f * bar.value / highest;
                        using (var brush = new SolidBrush(BarColor(chart.caption, bar.label)))
                            g.FillRectangle(brush, middle - slot * 0.36f, box.Y + 112 - height, slot * 0.72f, height);
                        using (var pill = new SolidBrush(Color.FromArgb(89, 89, 89)))
                            Rounded(g, pill, new RectangleF(middle - 18, box.Y - 6, 36, 18), 9);
                        g.DrawString(bar.value.ToString(), small, Brushes.White, new RectangleF(middle - 20, box.Y - 6, 40, 18), centre);
                        g.DrawString(bar.label, small, grey, new RectangleF(middle - slot / 2, box.Y + 116, slot, 20), centre);
                    }
                    y += 196;
                }

                y += 12;
                y = Section(g, stats.counts, stats.total, stats.max, left, y, inner, normal, bold, big, ink, centre);
                if (stats.subCounts.Count > 0)
                {
                    using (var line = new Pen(Color.FromArgb(120, muted))) g.DrawLine(line, left, y + 10, left + inner, y + 10);
                    Section(g, stats.subCounts, stats.subTotal, stats.subMax, left, y + 24, inner, normal, bold, big, ink, centre);
                }
            }
        }

        // Category counts on the left, "50 / 50 pcs" on the right. Returns the bottom edge.
        static float Section(Graphics g, List<Count> counts, int total, int max, float left, float y, float width,
            Font normal, Font bold, Font big, Brush ink, StringFormat centre)
        {
            using (var accent = new SolidBrush(Color.FromArgb(255, 193, 7)))
                for (var i = 0; i < counts.Count; i++)
                {
                    var top = y + i * 28;
                    g.FillRectangle(accent, left + 8, top + 3, 3, 18);
                    var label = counts[i].label + " :";
                    g.DrawString(label, bold, ink, left + 18, top + 2);
                    g.DrawString(counts[i].value.ToString(), bold, ink, left + 28 + g.MeasureString(label, bold).Width, top + 2);
                }
            var height = counts.Count * 28;
            var summary = (max > 0 ? total + " / " + max : total.ToString()) + " pcs";
            g.DrawString(summary, big, ink, new RectangleF(left + width * 0.55f, y, width * 0.45f, Math.Max(40, height)), centre);
            return y + height;
        }

        static Color BarColor(string caption, string label)
        {
            if (caption == "Color")
            {
                switch (label)
                {
                    case "Yellow": return Color.FromArgb(250, 237, 0);
                    case "Green": return Color.FromArgb(37, 173, 71);
                    case "Red": return Color.FromArgb(231, 47, 30);
                    case "Blue": return Color.FromArgb(0, 145, 216);
                    case "White": return Color.FromArgb(200, 200, 210);
                    case "Purple": return Color.FromArgb(140, 80, 190);
                    case "Neutral": return Color.FromArgb(140, 140, 140);
                }
            }
            return Color.FromArgb(248, 121, 121);
        }

        static void Rounded(Graphics g, Brush brush, RectangleF r, float radius)
        {
            var d = radius * 2;
            using (var path = new GraphicsPath())
            {
                path.AddArc(r.X, r.Y, d, d, 180, 90);
                path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
                path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
                path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
                path.CloseFigure();
                g.FillPath(brush, path);
            }
        }
    }
}
