using System;
using System.Collections.Generic;

namespace CardPayoffPlanner
{
    /// <summary>One credit card. Money is always whole cents, so nothing drifts from rounding.</summary>
    public sealed class Card
    {
        public string Name = "";
        public string Type = "Other";
        public long Limit = 1;
        public long Balance;
        public double Apr;
        public int Months = 12;
        public long Budget;
        public long Minimum;
        public string Region = "Canada";
        public string Bank = "";
        public string Mode = Planner.EvenSteps;
    }

    /// <summary>One month of a payoff plan, in cents.</summary>
    public sealed class PlanRow
    {
        public PlanRow(long start, long interest, long payment)
        {
            Start = start;
            Interest = interest;
            Payment = payment;
        }

        public long Start { get; }
        public long Interest { get; }
        public long Payment { get; }
        public long Principal => Payment - Interest;
        public long End => Start - Principal;
    }

    /// <summary>The payoff maths. The phone app follows the same rules.</summary>
    public static class Planner
    {
        public const int MaxMonths = 600;

        public const string EvenSteps = "Even steps";
        public const string SamePayment = "Same payment";
        public const string MyBudget = "My budget";

        /// <summary>Just a label for telling cards apart; it doesn't change the maths.</summary>
        public static readonly string[] CardTypes =
            { "Visa", "Mastercard", "American Express", "Discover", "Store card", "Other" };

        public static long InterestOn(long balance, double apr) => (long)(balance * apr / 1200 + 0.5);

        public static double Utilization(long balance, long limit) => limit > 0 ? balance * 100.0 / limit : 0;

        /// <summary>The month-by-month plan, or null if the payment never clears the card.</summary>
        public static List<PlanRow>? MakePlan(Card card)
        {
            if (card.Balance <= 0) return new List<PlanRow>();
            switch (card.Mode)
            {
                case EvenSteps: return Steps(card.Balance, card.Limit, card.Apr, card.Months);
                case SamePayment: return Level(card.Balance, card.Apr, card.Months);
                default: return Fixed(card.Balance, card.Apr, card.Budget);
            }
        }

        /// <summary>Drops the balance by a whole % of the limit where possible (100% / 12 -> 8%).</summary>
        private static List<PlanRow> Steps(long balance, long limit, double apr, int months)
        {
            long percent = (long)Math.Floor(balance * 100.0 / limit / months + 1e-9);
            long step = limit * percent / 100;
            if (step <= 0) step = Math.Max(1, balance / months);

            var rows = new List<PlanRow>();
            for (int month = 1; month <= months && balance > 0; month++)
            {
                long principal = month == months ? balance : Math.Min(step, balance);
                long interest = InterestOn(balance, apr);
                rows.Add(new PlanRow(balance, interest, principal + interest));
                balance -= principal;
            }
            return rows;
        }

        /// <summary>The smallest fixed payment that clears the card in the months given.</summary>
        private static List<PlanRow>? Level(long balance, double apr, int months)
        {
            long low = 1, high = balance + InterestOn(balance, apr);
            while (low < high)
            {
                long middle = (low + high) / 2;
                var rows = Fixed(balance, apr, middle);
                if (rows != null && rows.Count <= months) high = middle;
                else low = middle + 1;
            }
            return Fixed(balance, apr, low);
        }

        private static List<PlanRow>? Fixed(long balance, double apr, long payment)
        {
            var rows = new List<PlanRow>();
            while (balance > 0)
            {
                long interest = InterestOn(balance, apr);
                if (payment <= interest || rows.Count >= MaxMonths) return null;
                var row = new PlanRow(balance, interest, Math.Min(payment, balance + interest));
                rows.Add(row);
                balance = row.End;
            }
            return rows;
        }

        /// <summary>A name for a card saved without one, such as "TD Visa".</summary>
        public static string DefaultName(string bank, string type, int number)
        {
            string known = bank == BankRules.TypeItIn || bank.StartsWith(BankRules.NotListed) ? "" : bank;
            if (type == "Other" || known.Contains(type)) return known.Length > 0 ? known : $"Card {number}";
            return $"{known} {type}".Trim();
        }
    }
}
