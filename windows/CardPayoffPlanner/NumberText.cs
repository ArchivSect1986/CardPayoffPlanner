using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace CardPayoffPlanner
{
    /// <summary>Turns what people type into numbers, and cents into text.</summary>
    public static class NumberText
    {
        private static readonly CultureInfo Plain = CultureInfo.InvariantCulture;

        public static string Money(long cents) => "$" + (cents / 100m).ToString("N2", Plain);

        /// <summary>Whole dollars rounded up, or thousands when it's large, to fit a chart box.</summary>
        public static string Short(long cents) => cents >= 10_000_000
            ? "$" + (Math.Ceiling(cents / 10_000m) / 10).ToString("#,0.#", Plain) + "k"
            : "$" + Math.Ceiling(cents / 100m).ToString("N0", Plain);

        public static string Percent(double percent) =>
            percent > 0 && percent < 1 ? "<1%" : Math.Round(percent).ToString("0", Plain) + "%";

        /// <summary>
        /// Accepts "5000", "$5,000.50", "28%", and "5 000,50" as it's often written in Quebec.
        /// Throws FormatException with a message to show the user.
        /// </summary>
        public static decimal Parse(string text, string label, decimal least, decimal most)
        {
            string cleaned = new string(text.Where(c => !char.IsWhiteSpace(c) && c != '$' && c != '%').ToArray());
            if (Regex.IsMatch(cleaned, @"^\d*,\d{1,2}$")) cleaned = cleaned.Replace(',', '.');
            cleaned = cleaned.Replace(",", "");
            if (!decimal.TryParse(cleaned, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, Plain, out decimal value))
                throw new FormatException($"{label} needs to be a number.");
            if (value < least || value > most)
                throw new FormatException($"{label} needs to be between {least.ToString("#,0", Plain)} and {most.ToString("#,0", Plain)}.");
            return value;
        }

        public static long Cents(string text, string label, decimal least, decimal most) =>
            (long)Math.Round(Parse(text, label, least, most) * 100);
    }
}
