using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace CardPayoffPlanner
{
    /// <summary>One part of a bank's rule. A card's minimum is the highest of its bank's parts.</summary>
    public sealed class RulePart
    {
        public long Flat;             // cents
        public long Percent;          // hundredths of a percent of the balance
        public bool Interest;         // add the month's interest

        public long Amount(PlanRow row) =>
            Flat + (row.Start * Percent + 5000) / 10000 + (Interest ? row.Interest : 0);

        public override string ToString()
        {
            var words = new List<string>();
            if (Flat > 0) words.Add("$" + (Flat / 100m).ToString("0.##", CultureInfo.InvariantCulture));
            if (Percent > 0) words.Add((Percent / 100m).ToString("0.##", CultureInfo.InvariantCulture) + "% of the balance");
            if (Interest) words.Add("interest");
            return string.Join(" + ", words);
        }
    }

    /// <summary>
    /// How each bank works out a card's minimum payment. The rules live in docs/bank_rules.json on
    /// GitHub: a copy is built into the program, and the newest one is fetched each time it opens.
    /// Fees and past-due amounts are extra, and banks change their rules, so it's always an estimate.
    /// </summary>
    public sealed class BankRules
    {
        public const string TypeItIn = "I'll type it in";
        public const string NotListed = "Not listed";
        public static readonly string[] RegionNames = { "Canada", "Quebec", "United States" };

        private const string Url =
            "https://raw.githubusercontent.com/" + Updates.Repo + "/HEAD/docs/bank_rules.json";

        private readonly Dictionary<string, List<KeyValuePair<string, RulePart[]>>> regions =
            new Dictionary<string, List<KeyValuePair<string, RulePart[]>>>();

        /// <summary>When the rules were last changed, as yyyy-MM-dd.</summary>
        public string Date { get; private set; } = "";

        public IEnumerable<string> Banks(string region) => regions[region].Select(b => b.Key);

        public string DefaultBank(string region) => Banks(region).First(b => b.StartsWith(NotListed));

        /// <summary>The minimum for one month of a plan, in cents. Null if it isn't known.</summary>
        public long? MinimumFor(Card card, PlanRow row, int month)
        {
            long owed = row.Start + row.Interest;
            if (card.Bank == TypeItIn)  // a typed amount only fits the current statement
                return month == 1 && card.Minimum > 0 ? Math.Min(card.Minimum, owed) : (long?)null;
            return Math.Min(owed, PartsFor(card).Max(p => p.Amount(row)));
        }

        /// <summary>The bank's rule in words, such as "$10 + interest".</summary>
        public string Describe(Card card)
        {
            var parts = PartsFor(card).Select(p => p.ToString()).ToList();
            if (parts.Count == 1) return parts[0];
            return (parts.Count == 2 ? "the higher of " : "the highest of ")
                + string.Join(", ", parts.Take(parts.Count - 1)) + " or " + parts.Last();
        }

        /// <summary>The card's rule, or the region's usual one if its bank has left the list.</summary>
        private RulePart[] PartsFor(Card card)
        {
            var banks = regions[card.Region];
            return banks.FirstOrDefault(b => b.Key == card.Bank).Value
                ?? banks.First(b => b.Key.StartsWith(NotListed)).Value;
        }

        /// <summary>Reads and checks a rules file. Throws FormatException if anything looks wrong.</summary>
        public static BankRules Parse(string json)
        {
            var file = Json.ParseObject(json);
            var rules = new BankRules { Date = Json.Get(file, "updated") as string ?? "" };
            if (!Regex.IsMatch(rules.Date, @"^\d{4}-\d\d-\d\d\z")) throw new FormatException("bad date");

            var regions = Json.Object(Json.Get(file, "regions"));
            foreach (string region in RegionNames)
            {
                var banks = new List<KeyValuePair<string, RulePart[]>>();
                foreach (var bank in Json.Object(Json.Get(regions, region)))
                {
                    var parts = Json.List(bank.Value).Select(ReadPart).ToArray();
                    if (bank.Key.Length == 0 || bank.Key.Length > 60 ||
                        !parts.Any(p => p.Flat > 0 || p.Percent > 0 || p.Interest))
                        throw new FormatException("bad rule");
                    banks.Add(new KeyValuePair<string, RulePart[]>(bank.Key, parts));
                }
                if (!banks.Any(b => b.Key.StartsWith(NotListed))) throw new FormatException("no usual rule");
                rules.regions[region] = banks;
            }
            return rules;
        }

        private static RulePart ReadPart(object? item)
        {
            var part = Json.Object(item);
            decimal Number(string key, decimal most)
            {
                if (!part.TryGetValue(key, out object? value)) return 0;
                if (!(value is double number)) throw new FormatException("not a number");
                if (number < 0 || number > (double)most) throw new FormatException("number out of range");
                return (decimal)number;
            }
            return new RulePart
            {
                Flat = (long)Math.Round(Number("flat", 1000) * 100),
                Percent = (long)Math.Round(Number("percent", 100) * 100),
                Interest = part.TryGetValue("interest", out object? add) && add is bool yes && yes,
            };
        }

        /// <summary>The newest rules on this computer: the last download, or the built-in copy.</summary>
        public static BankRules Load(string savedPath)
        {
            BankRules builtIn;
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("bank_rules.json"))
            using (var reader = new StreamReader(stream))
                builtIn = Parse(reader.ReadToEnd());
            try
            {
                if (File.Exists(savedPath))
                {
                    var saved = Parse(File.ReadAllText(savedPath));
                    if (!saved.IsOlderThan(builtIn)) return saved;
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is FormatException)
            {
                // The built-in rules are used instead.
            }
            return builtIn;
        }

        /// <summary>Gets the newest rules from GitHub. Null when offline, or if the file has a mistake.</summary>
        public static async Task<BankRules?> DownloadAsync(string savedPath, BankRules current)
        {
            try
            {
                string json = await Updates.Http.GetStringAsync(Url);
                var rules = Parse(json);
                if (rules.IsOlderThan(current)) return null;
                try { File.WriteAllText(savedPath, json); }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
                return rules;
            }
            catch (Exception e) when (e is HttpRequestException || e is TaskCanceledException || e is FormatException)
            {
                return null;
            }
        }

        private bool IsOlderThan(BankRules other) => string.CompareOrdinal(Date, other.Date) < 0;
    }
}
