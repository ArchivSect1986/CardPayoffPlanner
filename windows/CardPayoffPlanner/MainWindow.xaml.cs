using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace CardPayoffPlanner
{
    public partial class MainWindow : Window
    {
        private const string AppName = "Card Payoff Planner";
        private const string InspiredBy = "AshAllAboutMoney on TikTok (@ashallaboutmoney)";

        private readonly List<Card> cards;
        private BankRules rules;
        private int selected = -1;               // -1 while adding a new card
        private List<PlanRow> plan = new List<PlanRow>();

        public MainWindow()
        {
            InitializeComponent();
            // Fit small or zoomed-in screens
            Width = Math.Max(MinWidth, Math.Min(Width, SystemParameters.WorkArea.Width - 20));
            Height = Math.Max(MinHeight, Math.Min(Height, SystemParameters.WorkArea.Height - 20));

            rules = BankRules.Load(CardStore.RulesPath);
            cards = LoadCards();
            TypeBox.ItemsSource = Planner.CardTypes;
            RegionBox.ItemsSource = BankRules.RegionNames;
            foreach (var box in new[] { TypeBox, RegionBox, BankBox }) box.PreviewMouseWheel += ComboBox_Wheel;

            if (cards.Count > 0) SelectCard(0);
            else StartNewCard();

            SourceInitialized += (s, e) => UseDarkTitleBar();
            Loaded += async (s, e) => await FetchRulesAsync();
        }

        // ---------------------------------------------------------------- saving

        private static List<Card> LoadCards()
        {
            try
            {
                return CardStore.Load(CardStore.CardsPath, BankRules.Load(CardStore.RulesPath));
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is FormatException)
            {
                string note = "It could not be renamed.";
                try
                {
                    string kept = CardStore.CardsPath + ".bad";
                    File.Delete(kept);
                    File.Move(CardStore.CardsPath, kept);
                    note = "It was kept as card_payoff_data.json.bad.";
                }
                catch (Exception e2) when (e2 is IOException || e2 is UnauthorizedAccessException) { }
                MessageBox.Show("The saved card file couldn't be read. " + note, AppName, MessageBoxButton.OK, MessageBoxImage.Warning);
                return new List<Card>();
            }
        }

        private void SaveCards()
        {
            try
            {
                CardStore.Save(CardStore.CardsPath, cards);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                MessageBox.Show(this, "Couldn't save your cards:\n" + e.Message, AppName, MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // ---------------------------------------------------------------- the form

        private string SelectedMode => LevelMode.IsChecked == true ? Planner.SamePayment
            : BudgetMode.IsChecked == true ? Planner.MyBudget : Planner.EvenSteps;

        private void StartNewCard()
        {
            selected = -1;
            string region = cards.Count > 0 ? cards[cards.Count - 1].Region : "Canada";
            FillForm(new Card { Type = "Visa", Region = region, Bank = rules.DefaultBank(region) });
            LimitBox.Text = "";
            BalanceBox.Text = "";
            AprBox.Text = "";
            DeleteButton.IsEnabled = false;
            NameBox.Focus();
            DrawAll();
        }

        private void SelectCard(int index)
        {
            selected = index;
            FillForm(cards[index]);
            DeleteButton.IsEnabled = true;
            DrawAll();
        }

        private void FillForm(Card card)
        {
            string Amount(long cents) => (cents / 100m).ToString("0.00", CultureInfo.InvariantCulture);
            NameBox.Text = card.Name;
            TypeBox.SelectedItem = card.Type;
            LimitBox.Text = Amount(card.Limit);
            BalanceBox.Text = Amount(card.Balance);
            AprBox.Text = card.Apr.ToString("0.####", CultureInfo.InvariantCulture);
            RegionBox.SelectedItem = card.Region;
            ListBanks(card.Region, card.Bank);
            MinimumBox.Text = card.Minimum > 0 ? Amount(card.Minimum) : "";
            MonthsBox.Text = card.Months.ToString(CultureInfo.InvariantCulture);
            BudgetBox.Text = card.Budget > 0 ? Amount(card.Budget) : "";
            (card.Mode == Planner.SamePayment ? LevelMode : card.Mode == Planner.MyBudget ? BudgetMode : StepsMode).IsChecked = true;
            ShowError("");
        }

        private void ListBanks(string region, string? wanted)
        {
            var banks = rules.Banks(region).Concat(new[] { BankRules.TypeItIn }).ToList();
            BankBox.ItemsSource = banks;
            BankBox.SelectedItem = wanted != null && banks.Contains(wanted) ? wanted : rules.DefaultBank(region);
        }

        private void Region_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (RegionBox.SelectedItem is string region) ListBanks(region, BankBox.SelectedItem as string);
        }

        private void Bank_Changed(object sender, SelectionChangedEventArgs e) =>
            MinimumRow.Visibility = Show(BankBox.SelectedItem as string == BankRules.TypeItIn);

        private void Mode_Changed(object sender, RoutedEventArgs e)
        {
            if (BudgetRow == null) return;  // still loading
            string mode = SelectedMode;
            ModeHelp.Text = mode == Planner.EvenSteps
                ? "Drops the balance by the same amount each month, plus interest. Payments start higher and shrink; the last month clears what's left."
                : mode == Planner.SamePayment
                ? "One payment amount, the same every month until it's gone."
                : "Enter what you can pay each month and see how long it takes.";
            MonthsRow.Visibility = Show(mode != Planner.MyBudget);
            BudgetRow.Visibility = Show(mode == Planner.MyBudget);
        }

        private void ShowError(string message)
        {
            ErrorText.Text = message;
            ErrorText.Visibility = Show(message.Length > 0);
        }

        private static Visibility Show(bool yes) => yes ? Visibility.Visible : Visibility.Collapsed;

        /// <summary>Scrolls the panel instead of quietly changing a closed list's choice.</summary>
        private void ComboBox_Wheel(object sender, MouseWheelEventArgs e)
        {
            var box = (ComboBox)sender;
            if (box.IsDropDownOpen) return;
            e.Handled = true;
            ((UIElement)box.Parent).RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent });
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            var old = selected >= 0 ? cards[selected] : new Card();
            TextBox reading = LimitBox;
            long Cents(TextBox box, string label, decimal least)
            {
                reading = box;
                return NumberText.Cents(box.Text, label, least, 10_000_000);
            }

            var card = new Card
            {
                Type = (string)TypeBox.SelectedItem,
                Region = (string)RegionBox.SelectedItem,
                Bank = (string)BankBox.SelectedItem,
                Mode = SelectedMode,
                Months = old.Months,
                Budget = old.Budget,
            };
            try
            {
                card.Limit = Cents(LimitBox, "Limit", 1);
                card.Balance = Cents(BalanceBox, "Balance", 0);
                reading = AprBox;
                card.Apr = (double)NumberText.Parse(AprBox.Text, "Interest rate", 0, 100);
                if (card.Bank == BankRules.TypeItIn && MinimumBox.Text.Trim().Length > 0)
                    card.Minimum = Cents(MinimumBox, "Minimum payment", 0);
                if (card.Mode == Planner.MyBudget)
                {
                    card.Budget = Cents(BudgetBox, "Monthly payment", 1);
                }
                else
                {
                    reading = MonthsBox;
                    decimal months = NumberText.Parse(MonthsBox.Text, "Months", 1, Planner.MaxMonths);
                    if (months != Math.Floor(months)) throw new FormatException("Months needs to be a whole number.");
                    card.Months = (int)months;
                }
            }
            catch (FormatException problem)
            {
                ShowError(problem.Message);
                reading.Focus();
                reading.SelectAll();
                return;
            }

            card.Name = NameBox.Text.Trim();
            if (card.Name.Length == 0) card.Name = Planner.DefaultName(card.Bank, card.Type, cards.Count + 1);
            if (selected < 0)
            {
                cards.Add(card);
                selected = cards.Count - 1;
            }
            else
            {
                cards[selected] = card;
            }
            SaveCards();
            SelectCard(selected);
        }

        private void New_Click(object sender, RoutedEventArgs e) => StartNewCard();

        private void Delete_Click(object sender, RoutedEventArgs e)
        {
            if (selected < 0) return;
            if (MessageBox.Show(this, $"Delete {cards[selected].Name} and its plan?", "Delete card",
                    MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            cards.RemoveAt(selected);
            SaveCards();
            if (cards.Count > 0) SelectCard(0);
            else StartNewCard();
        }

        // ---------------------------------------------------------------- drawing

        private void View_Changed(object sender, RoutedEventArgs e)
        {
            if (ChartView == null) return;  // still loading
            PlanView.Visibility = Show(PlanTab.IsChecked == true);
            ChartView.Visibility = Show(ChartTab.IsChecked == true);
        }

        private void DrawAll()
        {
            DrawCardList();
            DrawPlan();
            DrawChart();
        }

        private static string TypeTag(Card card) =>
            card.Type == "Other" || card.Name.IndexOf(card.Type, StringComparison.OrdinalIgnoreCase) >= 0 ? "" : $"  ({card.Type})";

        private void DrawCardList()
        {
            CardList.Children.Clear();
            for (int i = 0; i < cards.Count; i++)
            {
                int index = i;
                var card = cards[i];
                double used = Planner.Utilization(card.Balance, card.Limit);
                var band = Band.For(used);
                var badge = new Border
                {
                    Background = band.Back, CornerRadius = new CornerRadius(6), Width = 52, Margin = new Thickness(5, 0, 0, 0),
                    Child = new TextBlock
                    {
                        Text = NumberText.Percent(used), Foreground = band.Fore, FontWeight = FontWeights.Bold,
                        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                    },
                };
                DockPanel.SetDock(badge, Dock.Right);
                var button = new Button
                {
                    Content = new TextBlock { Text = card.Name + TypeTag(card), TextTrimming = TextTrimming.CharacterEllipsis },
                    HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(10, 9, 10, 9),
                };
                if (i == selected)
                {
                    button.Background = (Brush)FindResource("Blue");
                    button.Foreground = Brushes.White;
                }
                AutomationProperties.SetName(button, $"{card.Name}{TypeTag(card)}, {NumberText.Percent(used)} used");
                button.Click += (s, e) => SelectCard(index);
                CardList.Children.Add(new DockPanel { Margin = new Thickness(0, 2, 0, 2), Children = { badge, button } });
            }
        }

        private void DrawPlan()
        {
            plan = new List<PlanRow>();
            PlanRows.ItemsSource = null;
            WarningBox.Visibility = Visibility.Collapsed;
            ExportButton.IsEnabled = false;
            MinimumHeader.Text = "Minimum";

            if (selected < 0)
            {
                Headline.Text = "Add a card to get its payoff plan";
                Summary.Text = "Fill in the limit, balance, interest rate and how many months you want, then press Save and calculate.";
                return;
            }
            var card = cards[selected];
            var rows = Planner.MakePlan(card);
            if (rows == null)
            {
                Headline.Text = "That payment won't clear the card";
                Summary.Text = $"Interest alone is about {NumberText.Money(Planner.InterestOn(card.Balance, card.Apr))} a month. "
                    + "Your payment has to be comfortably above that.";
                return;
            }
            if (rows.Count == 0)
            {
                Headline.Text = card.Name + " is paid off";
                Summary.Text = "There's no balance left on this card.";
                return;
            }

            plan = rows;
            ExportButton.IsEnabled = true;
            bool estimated = card.Bank != BankRules.TypeItIn;
            MinimumHeader.Text = estimated ? "Est. min." : "Minimum";
            var minimums = rows.Select((row, i) => rules.MinimumFor(card, row, i + 1)).ToList();
            var first = rows[0];

            Headline.Text = $"Pay {NumberText.Money(first.Payment)} this month";
            string text = $"{NumberText.Money(first.Principal)} off the balance + {NumberText.Money(first.Interest)} interest. "
                + $"Paid off in {rows.Count} month{(rows.Count == 1 ? "" : "s")}, with {NumberText.Money(rows.Sum(r => r.Interest))} interest in total.";
            if (minimums[0] is long least)
                text += estimated
                    ? $"\nMinimum this month: about {NumberText.Money(least)}, using {rules.Describe(card)}. Your statement has the exact amount."
                    : $"\nThe card's minimum this month is {NumberText.Money(least)}.";
            Summary.Text = text;

            int low = Enumerable.Range(0, rows.Count).Where(i => rows[i].Payment < minimums[i]).DefaultIfEmpty(-1).First();
            if (low >= 0)
            {
                WarningText.Text = $"In month {low + 1}, this plan pays less than the card's {(estimated ? "estimated " : "")}"
                    + $"{NumberText.Money(minimums[low]!.Value)} minimum. Pay at least the minimum to avoid late fees, or choose a faster plan.";
                WarningBox.Visibility = Visibility.Visible;
            }
            PlanRows.ItemsSource = rows.Select((row, i) => new PlanLine(i + 1, row, minimums[i], card.Limit)).ToList();
        }

        private void DrawChart()
        {
            ChartGrid.Children.Clear();
            ChartGrid.RowDefinitions.Clear();
            ChartGrid.ColumnDefinitions.Clear();
            if (cards.Count == 0)
            {
                ChartHeadline.Text = "Your cards will show up here";
                ChartSummary.Text = "Add your cards to see them all together, and what to pay to bring each one down.";
                return;
            }
            long balance = cards.Sum(c => c.Balance), limit = cards.Sum(c => c.Limit);
            ChartHeadline.Text = $"{NumberText.Percent(Planner.Utilization(balance, limit))} of your credit used";
            ChartSummary.Text = $"{NumberText.Money(balance)} of {NumberText.Money(limit)}. Each % column shows what to pay to get down to it.";

            int[] targets = { 90, 80, 70, 60, 50, 40, 30, 20, 10, 0 };
            var plain = new Band((Brush)FindResource("Panel"), (Brush)FindResource("Ink"));
            var quiet = new Band(plain.Back, (Brush)FindResource("Muted"));
            var header = new Band((Brush)FindResource("Field"), plain.Fore);

            ChartGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2.4, GridUnitType.Star) });
            for (int i = 0; i < 4 + targets.Length; i++) ChartGrid.ColumnDefinitions.Add(new ColumnDefinition());

            void AddRow(params (string Text, Band Band, bool Bold)[] cells)
            {
                int row = ChartGrid.RowDefinitions.Count;
                ChartGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                for (int column = 0; column < cells.Length; column++)
                {
                    var (cellText, band, bold) = cells[column];
                    var cell = new Border
                    {
                        Background = band.Back, Margin = new Thickness(1), Padding = new Thickness(column == 0 ? 10 : 2, 9, 2, 9),
                        Child = new TextBlock
                        {
                            Text = cellText, Foreground = band.Fore, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
                            TextTrimming = TextTrimming.CharacterEllipsis,
                            HorizontalAlignment = column == 0 ? HorizontalAlignment.Left : HorizontalAlignment.Center,
                        },
                    };
                    Grid.SetRow(cell, row);
                    Grid.SetColumn(cell, column);
                    ChartGrid.Children.Add(cell);
                }
            }

            AddRow(new[] { "Card", "Balance", "Limit", "Rate", "Now" }.Select(t => (t, header, true))
                .Concat(targets.Select(t => (t + "%", Band.For(t), true))).ToArray());
            foreach (var card in cards)
            {
                double used = Planner.Utilization(card.Balance, card.Limit);
                AddRow(new[]
                {
                    (card.Name + TypeTag(card), plain, false),
                    (NumberText.Short(card.Balance), plain, false),
                    (NumberText.Short(card.Limit), plain, false),
                    (card.Apr.ToString("0.##", CultureInfo.InvariantCulture) + "%", plain, false),
                    (NumberText.Percent(used), Band.For(used), true),
                }.Concat(targets.Select(t =>
                {
                    long need = card.Balance - card.Limit * t / 100;
                    return need > 0 ? (NumberText.Short(need), Band.For(t), false) : ("✓", quiet, false);
                })).ToArray());
            }
        }

        // ---------------------------------------------------------------- export, updates, about

        private void Export_Click(object sender, RoutedEventArgs e)
        {
            var card = cards[selected];
            string safe = string.Concat(card.Name.Where(c => char.IsLetterOrDigit(c) || " _-".IndexOf(c) >= 0)).Trim();
            var dialog = new SaveFileDialog
            {
                FileName = $"{(safe.Length > 0 ? safe : "card")} payoff plan.csv",
                DefaultExt = ".csv",
                Filter = "CSV file|*.csv",
            };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                File.WriteAllText(dialog.FileName, MakeCsv(card, plan, rules), new UTF8Encoding(true));
            }
            catch (Exception problem) when (problem is IOException || problem is UnauthorizedAccessException)
            {
                MessageBox.Show(this, "Couldn't save the file:\n" + problem.Message, "Export CSV", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        public static string MakeCsv(Card card, List<PlanRow> rows, BankRules rules)
        {
            string Amount(long cents) => (cents / 100m).ToString("0.00", CultureInfo.InvariantCulture);
            var text = new StringBuilder("Month,Balance,Payment,Minimum,Interest,Off the balance,Balance left,Utilization %\r\n");
            for (int i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                long? minimum = rules.MinimumFor(card, row, i + 1);
                text.Append(string.Join(",", i + 1, Amount(row.Start), Amount(row.Payment), minimum is long m ? Amount(m) : "",
                    Amount(row.Interest), Amount(row.Principal), Amount(row.End),
                    Planner.Utilization(row.End, card.Limit).ToString("0.0", CultureInfo.InvariantCulture))).Append("\r\n");
            }
            return text.ToString();
        }

        /// <summary>Gets the newest bank rules in the background; quietly skips it offline.</summary>
        private async Task FetchRulesAsync()
        {
            var newest = await BankRules.DownloadAsync(CardStore.RulesPath, rules);
            if (newest == null) return;
            rules = newest;
            ListBanks((string)RegionBox.SelectedItem, BankBox.SelectedItem as string);
            DrawPlan();
        }

        private async void Update_Click(object sender, RoutedEventArgs e)
        {
            UpdateButton.IsEnabled = false;
            UpdateButton.Content = "Checking...";
            var result = await Updates.CheckAsync();
            UpdateButton.Content = "Check for updates";
            UpdateButton.IsEnabled = true;
            switch (result.Status)
            {
                case UpdateStatus.New:
                    if (MessageBox.Show(this, $"Version {result.Detail} is out. You have {Updates.CurrentVersion}.\n\nOpen the download page?",
                            "Update available", MessageBoxButton.YesNo, MessageBoxImage.Information) == MessageBoxResult.Yes)
                        Process.Start(new ProcessStartInfo(Updates.DownloadPage) { UseShellExecute = true });
                    break;
                case UpdateStatus.Current:
                    MessageBox.Show(this, $"You have the latest version ({Updates.CurrentVersion}).", "Updates", MessageBoxButton.OK, MessageBoxImage.Information);
                    break;
                case UpdateStatus.NoReleases:
                    MessageBox.Show(this, "No releases have been published yet.", "Updates", MessageBoxButton.OK, MessageBoxImage.Information);
                    break;
                default:
                    MessageBox.Show(this, "Couldn't check for updates.\n" + result.Detail, "Updates", MessageBoxButton.OK, MessageBoxImage.Warning);
                    break;
            }
        }

        private void About_Click(object sender, RoutedEventArgs e) =>
            MessageBox.Show(this,
                $"{AppName} {Updates.CurrentVersion}\nMade by ArchivSect1986\nInspired by {InspiredBy}\n\n"
                + $"Free to use. Results are estimates, not financial advice.\nBank rules last updated: {rules.Date}\n\n"
                + $"Your card details stay on this computer:\n{CardStore.CardsPath}",
                "About " + AppName, MessageBoxButton.OK, MessageBoxImage.Information);

        // ---------------------------------------------------------------- dark title bar

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        private void UseDarkTitleBar()
        {
            int on = 1;
            // 20 = dark title bar. Older Windows 10 versions ignore it.
            DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 20, ref on, sizeof(int));
        }
    }

    /// <summary>The background and text colour for a utilization %.</summary>
    public sealed class Band
    {
        private static readonly Band Red = Make("#C93A3A", "#FFFFFF");
        private static readonly Band Orange = Make("#E08A2B", "#1A1206");
        private static readonly Band Yellow = Make("#ECD04A", "#1D1903");
        private static readonly Band Green = Make("#43B75D", "#06180B");

        public Band(Brush back, Brush fore)
        {
            Back = back;
            Fore = fore;
        }

        public Brush Back { get; }
        public Brush Fore { get; }

        public static Band For(double percent) => percent >= 50 ? Red : percent >= 30 ? Orange : percent >= 10 ? Yellow : Green;

        private static Band Make(string back, string fore)
        {
            Brush Solid(string colour)
            {
                var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(colour));
                brush.Freeze();
                return brush;
            }
            return new Band(Solid(back), Solid(fore));
        }
    }

    /// <summary>One row of the plan table, as text.</summary>
    public sealed class PlanLine
    {
        public PlanLine(int month, PlanRow row, long? minimum, long limit)
        {
            double used = Planner.Utilization(row.End, limit);
            var band = Band.For(used);
            Back = band.Back;
            Fore = band.Fore;
            Month = month.ToString(CultureInfo.InvariantCulture);
            Balance = NumberText.Money(row.Start);
            Payment = NumberText.Money(row.Payment);
            Minimum = minimum is long m ? NumberText.Money(m) : "-";
            Interest = NumberText.Money(row.Interest);
            Principal = NumberText.Money(row.Principal);
            Left = row.End == 0 ? "ZERO" : NumberText.Money(row.End);
            Used = NumberText.Percent(used);
        }

        public Brush Back { get; }
        public Brush Fore { get; }
        public string Month { get; }
        public string Balance { get; }
        public string Payment { get; }
        public string Minimum { get; }
        public string Interest { get; }
        public string Principal { get; }
        public string Left { get; }
        public string Used { get; }
        public string Spoken => $"Month {Month}: pay {Payment}, {Left} left, {Used} used";
    }
}
