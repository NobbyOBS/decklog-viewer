// Sorting, comparing, the deck list as text and the whole deck as one picture.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace DeckViewer
{
    public static class DeckTools
    {
        public const string DeckOrder = "Deck order";
        public const string ByGrade = "Grade";
        public const string ByLevel = "Level";
        public const string ByBloom = "Bloom level";
        public const string ByCost = "Cost";
        public const string ByColour = "Colour";
        public const string ByClass = "Class";
        public const string ByCount = "Count";

        // Only what Deck Log actually records for that game.
        public static string[] SortsFor(string game)
        {
            switch (game)
            {
                case "VG": return new[] { DeckOrder, ByGrade, ByCount };
                case "WS": return new[] { DeckOrder, ByLevel, ByCost, ByColour, ByCount };
                case "SVE": return new[] { DeckOrder, ByCost, ByClass, ByCount };
                case "HOCG": return new[] { DeckOrder, ByBloom, ByColour, ByCount };
                default: return new[] { DeckOrder, ByCount };
            }
        }

        static string Text(IDictionary<string, object> map, string key)
        {
            object value;
            return map != null && map.TryGetValue(key, out value) && value != null ? Convert.ToString(value) : "";
        }

        static int Number(IDictionary<string, object> map, string key)
        {
            int result;
            return int.TryParse(Text(map, key), out result) ? result : -1;
        }

        static readonly string[] SchwarzColours = { "yellow", "green", "red", "blue" };
        static readonly string[] HololiveColours = { "White", "Green", "Red", "Blue", "Purple", "Yellow", "Neutral" };

        // Fills in the values used for sorting from one card of Deck Log's reply.
        public static void ReadSortValues(Card card, string game, IDictionary<string, object> item)
        {
            object raw;
            var g = item.TryGetValue("g_param", out raw) ? raw as IDictionary<string, object> : null;
            card.grade = card.cost = card.colour = -1;
            card.colourName = "";
            if (game == "VG") card.grade = Number(item, "grade");
            else if (game == "WS")
            {
                card.grade = Number(item, "level");
                card.cost = Number(item, "cost");
                // The colour arrives as a picture tag, for example <img src='../partimages/blue.gif' />.
                var match = Regex.Match(Text(item, "color"), "(yellow|green|red|blue)", RegexOptions.IgnoreCase);
                if (match.Success) card.colour = Array.IndexOf(SchwarzColours, match.Value.ToLowerInvariant());
            }
            else if (game == "SVE")
            {
                card.cost = Number(item, "cost");
                card.colourName = Text(item, "affiliation");
                if (card.colourName.Length == 0 && item.TryGetValue("custom_param", out raw))
                    card.colourName = Text(raw as IDictionary<string, object>, "class_name");
            }
            else if (game == "HOCG")
            {
                card.grade = Number(g, "g0");
                foreach (var field in new[] { "g9", "g8" })
                {
                    var colour = Number(g, field);
                    if (colour >= 0 && colour < HololiveColours.Length) { card.colour = colour; break; }
                }
            }
        }

        // Sorted within each section; cards without a value go last and ties keep the deck's order.
        public static List<Card> Sorted(Deck deck, string by)
        {
            if (by == DeckOrder || by == null) return deck.cards.ToList();
            Func<int, int> last = v => v < 0 ? int.MaxValue : v;
            var sections = deck.cards.Select(c => c.section).Distinct().ToList();
            var ordered = deck.cards.OrderBy(c => sections.IndexOf(c.section));
            if (by == ByCount) return ordered.ThenByDescending(c => c.count).ToList();
            if (by == ByCost) return ordered.ThenBy(c => last(c.cost)).ToList();
            if (by == ByClass)
                return ordered.ThenBy(c => string.IsNullOrEmpty(c.colourName) ? 1 : 0).ThenBy(c => c.colourName).ToList();
            if (by == ByColour) return ordered.ThenBy(c => last(c.colour)).ToList();
            return ordered.ThenBy(c => last(c.grade)).ToList();
        }

        // Copies of each card name in a deck: every printing and every section counts together.
        public static Dictionary<string, int> Copies(Deck deck)
        {
            return deck.cards.GroupBy(NameKey, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.Sum(c => c.count), StringComparer.OrdinalIgnoreCase);
        }

        // What makes two cards "the same" when comparing decks. The card number differs between printings.
        public static string NameKey(Card card) { return (card.name ?? "").Trim(); }

        public static string ListText(Deck deck)
        {
            var text = new StringBuilder();
            text.AppendLine(string.IsNullOrEmpty(deck.title) ? "Untitled" : deck.title);
            text.AppendLine("Deck code: " + deck.code + " (" + deck.game + ")");
            foreach (var section in deck.cards.GroupBy(c => c.section))
            {
                text.AppendLine().AppendLine(section.Key + " (" + section.Sum(c => c.count) + ")");
                // Two arts of one card are one line.
                foreach (var card in section.GroupBy(c => new { c.number, c.name }))
                    text.AppendLine(card.Sum(c => c.count) + "x " + card.Key.number + " " + card.Key.name);
            }
            return text.ToString();
        }

        // The whole deck as one picture. load gives a card's image, or null if it is not downloaded.
        public static Bitmap Picture(Deck deck, List<Card> cards, Func<Card, Bitmap> load, bool dark)
        {
            const int columns = 10, width = 200, height = 280, gap = 10, pad = 24, title = 70, heading = 46;
            var sections = cards.GroupBy(c => c.section).Select(s => s.ToList()).ToList();
            var total = pad * 2 + title + sections.Sum(s => heading + (s.Count + columns - 1) / columns * (height + gap));
            var picture = new Bitmap(pad * 2 + columns * width + (columns - 1) * gap, total);

            using (var g = Graphics.FromImage(picture))
            using (var big = new Font("Segoe UI", 34f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var medium = new Font("Segoe UI", 24f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var small = new Font("Segoe UI", 16f, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var ink = new SolidBrush(dark ? Theme.DarkText : Color.FromArgb(34, 34, 34)))
            using (var navy = new SolidBrush(Color.FromArgb(22, 40, 90)))
            using (var badge = new SolidBrush(Color.FromArgb(220, 0, 0, 0)))
            using (var missing = new SolidBrush(Color.FromArgb(140, 140, 140)))
            using (var centre = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center,
                       Trimming = StringTrimming.EllipsisCharacter })
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                g.Clear(dark ? Theme.DarkBack : Color.White);
                g.FillRectangle(navy, pad, pad, picture.Width - 2 * pad, title - 14);
                g.DrawString(string.IsNullOrEmpty(deck.title) ? deck.code : deck.title, big, Brushes.White,
                    new RectangleF(pad, pad, picture.Width - 2 * pad, title - 14), centre);

                var y = pad + title;
                foreach (var section in sections)
                {
                    g.DrawString(section[0].section + " (" + section.Sum(c => c.count) + ")", medium, ink, pad, y + 6);
                    y += heading;
                    for (var i = 0; i < section.Count; i++)
                    {
                        var card = section[i];
                        var cell = new Rectangle(pad + i % columns * (width + gap), y + i / columns * (height + gap), width, height);
                        using (var image = load(card))
                        {
                            if (image == null)
                            {
                                g.FillRectangle(missing, cell);
                                g.DrawString(card.name, small, Brushes.White, cell, centre);
                            }
                            else
                            {
                                var fit = Math.Min((float)width / image.Width, (float)height / image.Height);
                                var w = image.Width * fit;
                                var h = image.Height * fit;
                                g.DrawImage(image, cell.X + (width - w) / 2, cell.Y + (height - h) / 2, w, h);
                            }
                        }
                        var label = new Rectangle(cell.Right - 62, cell.Bottom - 40, 58, 36);
                        g.FillRectangle(badge, label);
                        g.DrawString("×" + card.count, medium, Brushes.White, label, centre);
                    }
                    y += (section.Count + columns - 1) / columns * (height + gap);
                }
            }
            return picture;
        }
    }
}
