using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace CardPayoffPlanner
{
    /// <summary>Saves the cards in the user's own AppData folder. Version 1.0.0 used the same file.</summary>
    public static class CardStore
    {
        public static readonly string Folder = Path.Combine(
            Environment.GetEnvironmentVariable("APPDATA")
                ?? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "CardPayoffPlanner");

        public static readonly string CardsPath = Path.Combine(Folder, "card_payoff_data.json");
        public static readonly string RulesPath = Path.Combine(Folder, "bank_rules.json");

        /// <summary>Throws FormatException if the file isn't a card file.</summary>
        public static List<Card> Load(string path, BankRules rules)
        {
            if (!File.Exists(path)) return new List<Card>();
            var file = Json.ParseObject(File.ReadAllText(path));
            return Json.List(Json.Get(file, "cards")).Select(c => Read(Json.Object(c), rules)).ToList();
        }

        private static Card Read(Dictionary<string, object?> raw, BankRules rules)
        {
            string Text(string key) => raw.TryGetValue(key, out object? v) && v is string s ? s : "";
            double Number(string key) => Json.Get(raw, key) is double number ? number : throw new FormatException("not a number");
            long Cents(string key, long least) => raw.ContainsKey(key) ? (long)Math.Min(1e12, Math.Max(least, Number(key))) : least;

            var card = new Card
            {
                Name = Text("name"),
                Type = Planner.CardTypes.Contains(Text("type")) ? Text("type") : "Other",
                Balance = Cents("balance", 0),
                Limit = Cents("limit", 1),
                Apr = Math.Min(100, Math.Max(0, Number("apr"))),
                Months = (int)Math.Min(Planner.MaxMonths, Math.Max(1, Number("months"))),
                Budget = Cents("budget", 0),
                Minimum = Cents("minimum", 0),
                Region = BankRules.RegionNames.Contains(Text("region")) ? Text("region") : "Canada",
                Bank = Text("bank"),
                Mode = Text("mode") == Planner.SamePayment || Text("mode") == Planner.MyBudget
                    ? Text("mode") : Planner.EvenSteps,
            };
            if (card.Bank.Length == 0)
                card.Bank = card.Minimum > 0 ? BankRules.TypeItIn : rules.DefaultBank(card.Region);
            return card;
        }

        public static void Save(string path, IEnumerable<Card> cards)
        {
            string Line(string key, object value) => $"      \"{key}\": "
                + (value is string words ? Json.Quote(words) : Convert.ToString(value, CultureInfo.InvariantCulture));
            var items = cards.Select(c => "    {\n" + string.Join(",\n",
                Line("name", c.Name), Line("type", c.Type), Line("limit", c.Limit), Line("balance", c.Balance),
                Line("apr", c.Apr), Line("months", c.Months), Line("budget", c.Budget), Line("minimum", c.Minimum),
                Line("region", c.Region), Line("bank", c.Bank), Line("mode", c.Mode)) + "\n    }");
            string text = "{\n  \"cards\": [\n" + string.Join(",\n", items) + "\n  ]\n}\n";

            // Written to a second file first, so a crash can't leave half a card file behind.
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string temp = path + ".tmp";
            File.WriteAllText(temp, text, new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }
    }
}
