// Names of the downloaded card images and tidying a deck folder after a re-import.
// Same rules as ..\Decklog Viewer OBS Plugin\cards.ps1: change both together (tests\check.ps1 compares them).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace DeckViewer
{
    public static class CardFiles
    {
        static string SafeName(string text)
        {
            var clean = Regex.Replace(text, "[\\\\/:*?\"<>|\\x00-\\x1f]", "_").Trim(' ', '.');
            return clean.Length > 60 ? clean.Substring(0, 60).Trim(' ', '.') : clean;
        }

        // "NUMBER Name (1a2b3c4d).png". The tag comes from the picture's address on the card site, so the
        // name stays the same when the deck is reordered, and two arts of one card never share a file.
        public static string Name(string number, string name, string image)
        {
            var ext = Path.GetExtension(image).ToLowerInvariant();
            if (!new[] { ".png", ".jpg", ".jpeg", ".webp", ".gif" }.Contains(ext)) ext = ".png";
            string tag;
            using (var sha = SHA1.Create())
                tag = string.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes(image)).Take(4).Select(b => b.ToString("x2")));
            return (SafeName(number + " " + name) + " (" + tag + ")" + ext).TrimStart();
        }

        // Called after a deck is read again. Only files the old list names are ever renamed or deleted:
        // anything else in the folder belongs to the user.
        public static void Update(string dir, IList<Card> previous, IList<Card> cards)
        {
            var keep = new HashSet<string>(cards.Select(c => c.file), StringComparer.OrdinalIgnoreCase);
            foreach (var card in cards)
            {
                var target = Path.Combine(dir, card.file);
                if (File.Exists(target)) continue;
                // Reuse a picture already downloaded under an older name.
                foreach (var old in previous.Where(o => o.url == card.url && o.file != null))
                {
                    var source = Path.Combine(dir, Path.GetFileName(old.file));
                    if (!File.Exists(source)) continue;
                    File.Move(source, target);
                    break;
                }
            }
            foreach (var old in previous.Where(o => !string.IsNullOrEmpty(o.file)))
            {
                var name = Path.GetFileName(old.file);
                if (string.Equals(name, "deck.json", StringComparison.OrdinalIgnoreCase) || keep.Contains(name)) continue;
                File.Delete(Path.Combine(dir, name));
                File.Delete(Path.Combine(dir, name + ".part"));
            }
        }
    }
}
