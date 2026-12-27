"""
Card Payoff Planner
Works out a month-by-month plan to pay off a credit card by a chosen date,
stepping the credit utilization % down each month.

Setup:  pip install customtkinter
Run:    python card_payoff_planner.py
Exe:    double-click "Build EXE.bat"
"""

import csv
import json
import math
import os
import re
import shutil
import sys
import threading
import tkinter as tk
import urllib.error
import urllib.request
import webbrowser
from tkinter import filedialog, messagebox, ttk

APP_NAME = "Card Payoff Planner"
VERSION = "1.0.0"
AUTHOR = "ArchivSect1986"
INSPIRED_BY = "AshAllAboutMoney on TikTok (@ashallaboutmoney)"
# The GitHub repo the update button checks. Change this if your repo has another name.
GITHUB_REPO = "ArchivSect1986/CardPayoffPlanner"

# The newest bank rules, fetched each time the program opens.
RULES_URL = f"https://raw.githubusercontent.com/{GITHUB_REPO}/HEAD/docs/bank_rules.json"

MAX_MONTHS = 600

MODE_STEPS = "Even steps"
MODE_LEVEL = "Same payment"
MODE_BUDGET = "My budget"
MODES = [MODE_STEPS, MODE_LEVEL, MODE_BUDGET]
MODE_HELP = {
    MODE_STEPS: "Drops the balance by the same amount each month, plus interest. "
                "Payments start higher and shrink; the last month clears what's left.",
    MODE_LEVEL: "One payment amount, the same every month until it's gone.",
    MODE_BUDGET: "Enter what you can pay each month and see how long it takes.",
}


# Just a label for telling cards apart; it doesn't change the maths.
CARD_TYPES = ["Visa", "Mastercard", "American Express", "Discover", "Store card", "Other"]

# The built-in copy of docs/bank_rules.json, for when there's no internet.
# Each bank's minimum payment rule, checked December 2026 against card agreements
# and published comparisons. Every rule is a list of [flat cents, hundredths of a
# percent of the balance, 1 if the month's interest is added]; the minimum is the
# highest one. Fees and past-due amounts are extra. Banks change these, so the
# result is always shown as an estimate.
MIN_OWN = "I'll type it in"
RULES_DATE = "2026-12-27"
BANK_RULES = {
    "Canada": {
        "American Express": [[1000, 0, 1]],
        "BMO": [[1000, 0, 1]],
        "Brim Financial": [[1000, 0, 1]],
        "Canadian Tire Bank": [[1000, 0, 1]],
        "Capital One": [[1000, 0, 0], [0, 100, 1]],
        "CIBC": [[1000, 0, 1]],
        "Desjardins": [[1000, 0, 0], [0, 500, 0]],
        "Home Trust": [[1000, 0, 0], [0, 300, 0]],
        "MBNA": [[1000, 0, 1]],
        "National Bank": [[1000, 0, 0], [0, 250, 0]],
        "Neo Financial": [[1000, 0, 1]],
        "PC Financial": [[1000, 0, 0], [0, 220, 0], [100, 0, 1]],
        "RBC": [[1000, 0, 1]],
        "Rogers Bank": [[1000, 0, 1], [0, 200, 0]],
        "Scotiabank": [[1000, 0, 1]],
        "Simplii Financial": [[1000, 0, 1]],
        "Tangerine": [[1000, 0, 1]],
        "TD": [[1000, 0, 1]],
        "Not listed: $10 + interest": [[1000, 0, 1]],
        "Not listed: 3% of balance": [[1000, 0, 0], [0, 300, 0]],
    },
    "Quebec": {
        "American Express": [[1000, 0, 0], [0, 500, 0]],
        "BMO": [[1000, 0, 0], [0, 500, 0]],
        "Brim Financial": [[1000, 0, 0], [0, 500, 0]],
        "Canadian Tire Bank": [[1000, 0, 1], [0, 500, 0]],
        "Capital One": [[1500, 0, 0], [0, 500, 0]],
        "CIBC": [[1000, 0, 0], [0, 500, 0]],
        "Desjardins": [[1000, 0, 0], [0, 500, 0]],
        "Home Trust": [[1000, 0, 0], [0, 500, 0]],
        "MBNA": [[1000, 0, 0], [0, 500, 0]],
        "National Bank": [[1000, 0, 0], [0, 500, 0]],
        "Neo Financial": [[1000, 0, 0], [0, 500, 0]],
        "PC Financial": [[1000, 0, 0], [0, 500, 0], [100, 0, 1]],
        "RBC": [[1000, 0, 0], [0, 500, 0]],
        "Rogers Bank": [[1000, 0, 1], [0, 500, 0]],
        "Scotiabank": [[1000, 0, 0], [0, 500, 0]],
        "Tangerine": [[1000, 0, 0], [0, 500, 0]],
        "TD": [[1000, 0, 0], [0, 500, 0]],
        "Not listed: 5% of balance": [[1000, 0, 0], [0, 500, 0]],
    },
    "United States": {
        "Amazon Store Card": [[2900, 0, 0], [0, 100, 1]],
        "American Express": [[4000, 0, 0], [0, 200, 0], [0, 100, 1]],
        "Bank of America": [[3500, 0, 0], [0, 100, 1]],
        "Barclays": [[3000, 0, 0], [0, 100, 1]],
        "Capital One": [[2500, 0, 0], [0, 100, 1]],
        "CareCredit": [[3000, 0, 0], [0, 325, 0], [0, 100, 1]],
        "Chase": [[4000, 0, 0], [0, 100, 1]],
        "Citi": [[4100, 0, 0], [0, 100, 1]],
        "Discover": [[3500, 0, 0], [0, 200, 0], [0, 100, 1]],
        "U.S. Bank": [[4000, 0, 1], [0, 100, 1]],
        "Wells Fargo": [[2500, 0, 0], [0, 100, 1]],
        "Not listed: 1% + interest": [[4000, 0, 0], [0, 100, 1]],
    },
}


def default_bank(region):
    return next(b for b in BANK_RULES[region] if b.startswith("Not listed"))


def rules_for(card):
    """The card's rule, or the region's usual one if its bank has left the list."""
    banks = BANK_RULES[card["region"]]
    return banks.get(card["bank"]) or banks[default_bank(card["region"])]


def parse_rules(text):
    """Checks a bank_rules.json file. Returns (date, rules) or raises ValueError."""
    try:
        data = json.loads(text)
        date, rules = data["updated"], {}
        if not re.fullmatch(r"\d{4}-\d\d-\d\d", date):
            raise ValueError("bad date")
        for region in BANK_RULES:
            rules[region] = {}
            for bank, items in data["regions"][region].items():
                legs = []
                for item in items:
                    flat, part = item.get("flat", 0), item.get("percent", 0)
                    if not (0 <= flat <= 1000 and 0 <= part <= 100):
                        raise ValueError("number out of range")
                    legs.append([round(flat * 100), round(part * 100),
                                 1 if item.get("interest") is True else 0])
                if not 0 < len(bank) <= 60 or not legs or not any(map(any, legs)):
                    raise ValueError("bad rule")
                rules[region][bank] = legs
            if not any(b.startswith("Not listed") for b in rules[region]):
                raise ValueError("no usual rule")
    except (KeyError, TypeError, AttributeError) as e:
        raise ValueError(f"bad rules file: {e!r}") from e
    return date, rules


def use_rules(text):
    """Switches to these rules unless they're older than the ones in use."""
    global RULES_DATE, BANK_RULES
    date, rules = parse_rules(text)
    if date < RULES_DATE:
        return False
    RULES_DATE, BANK_RULES = date, rules
    return True


def download_rules():
    """The newest rules file as text, or None if it can't be reached."""
    try:
        request = urllib.request.Request(RULES_URL, headers={"User-Agent": "CardPayoffPlanner"})
        with urllib.request.urlopen(request, timeout=10) as reply:
            return reply.read(500_000).decode("utf-8")
    except (OSError, ValueError):
        return None


# ---------------------------------------------------------------- maths
# All money is whole cents, so nothing drifts from rounding.

def month_interest(balance, apr):
    return int(balance * apr / 1200 + 0.5)


def run_fixed(balance, apr, payment):
    """Pay a fixed amount monthly. Returns rows, or None if it never pays off."""
    rows = []
    while balance > 0:
        interest = month_interest(balance, apr)
        if payment <= interest or len(rows) >= MAX_MONTHS:
            return None
        pay = min(payment, balance + interest)
        after = balance + interest - pay
        rows.append({"start": balance, "interest": interest, "payment": pay,
                     "principal": balance - after, "end": after})
        balance = after
    return rows


def step_size(balance, limit, months):
    """Monthly drop: whole % of the limit where possible (100% / 12 -> 8%)."""
    pct = math.floor(balance * 100 / limit / months + 1e-9)
    step = limit * pct // 100
    return step if step > 0 else max(1, balance // months)


def plan_steps(balance, limit, apr, months):
    step = step_size(balance, limit, months)
    rows = []
    for m in range(months):
        if balance <= 0:
            break
        principal = balance if m == months - 1 else min(step, balance)
        interest = month_interest(balance, apr)
        rows.append({"start": balance, "interest": interest,
                     "payment": principal + interest,
                     "principal": principal, "end": balance - principal})
        balance -= principal
    return rows


def plan_level(balance, apr, months):
    """Smallest fixed payment that clears the card within the months given."""
    low, high = 1, balance + month_interest(balance, apr)
    while low < high:
        mid = (low + high) // 2
        rows = run_fixed(balance, apr, mid)
        if rows is not None and len(rows) <= months:
            high = mid
        else:
            low = mid + 1
    return run_fixed(balance, apr, low)


def make_plan(card):
    if card["balance"] <= 0:
        return []
    if card["mode"] == MODE_STEPS:
        return plan_steps(card["balance"], card["limit"], card["apr"], card["months"])
    if card["mode"] == MODE_LEVEL:
        return plan_level(card["balance"], card["apr"], card["months"])
    return run_fixed(card["balance"], card["apr"], card["budget"])


def minimum_for(card, row, month):
    """The minimum payment for one month of the plan, in cents. None if not known."""
    owed = row["start"] + row["interest"]
    if card["bank"] == MIN_OWN:  # a typed amount only fits the current statement
        return min(card["minimum"], owed) if month == 1 and card["minimum"] else None
    legs = rules_for(card)
    return min(owed, max(flat + (row["start"] * part + 5000) // 10000 + row["interest"] * plus
                         for flat, part, plus in legs))


def rule_text(card):
    """The bank's rule in words, such as "$10 + interest"."""
    parts = []
    for flat, part, plus in rules_for(card):
        words = [f"${flat // 100}"] if flat else []
        words += [f"{part / 100:g}% of the balance"] if part else []
        parts.append(" + ".join(words + ["interest"] * plus))
    if len(parts) == 1:
        return parts[0]
    return ("the higher of " if len(parts) == 2 else "the highest of ") + (
        ", ".join(parts[:-1]) + " or " + parts[-1])


def default_name(bank, kind, number):
    """A name for a card saved without one, such as "TD Visa"."""
    known = "" if bank == MIN_OWN or bank.startswith("Not listed") else bank
    if kind == "Other" or kind in known:
        return known or f"Card {number}"
    return f"{known} {kind}".strip()


def utilization(balance, limit):
    return balance * 100 / limit if limit else 0.0


def money(cents):
    return f"${cents / 100:,.2f}"


def parse_number(text, label, low, high):
    cleaned = text.replace("$", "").replace(",", "").replace("%", "").strip()
    try:
        value = float(cleaned)
    except ValueError:
        raise ValueError(f"{label} needs to be a number.")
    if not math.isfinite(value) or not low <= value <= high:
        raise ValueError(f"{label} needs to be between {low:,g} and {high:,g}.")
    return value


# ---------------------------------------------------------------- saving

DATA_FILE = "card_payoff_data.json"


def program_folder():
    base = sys.executable if getattr(sys, "frozen", False) else os.path.abspath(__file__)
    return os.path.dirname(base)


def resource(name):
    """A file shipped with the program (PyInstaller unpacks these to _MEIPASS)."""
    return os.path.join(getattr(sys, "_MEIPASS", program_folder()), name)


def data_path():
    """Cards live in the user's own folder. Early versions saved beside the program."""
    base = os.environ.get("APPDATA") or os.path.join(os.path.expanduser("~"), ".config")
    folder = os.path.join(base, "CardPayoffPlanner")
    path = os.path.join(folder, DATA_FILE)
    old = os.path.join(program_folder(), DATA_FILE)
    try:
        os.makedirs(folder, exist_ok=True)
        if not os.path.exists(path) and os.path.exists(old):
            shutil.copy2(old, path)
    except OSError:
        pass  # saving will report the problem if the folder can't be used
    return path


def below_minimum(card, rows):
    """First month that pays less than the minimum, as (month, minimum), or None."""
    for month, row in enumerate(rows, 1):
        minimum = minimum_for(card, row, month)
        if minimum is not None and row["payment"] < minimum:
            return month, minimum
    return None


# ---------------------------------------------------------------- updates

def version_tuple(text):
    parts = []
    for piece in text.strip().lstrip("vV").split("-")[0].split("."):
        if not piece.isdigit():
            return None
        parts.append(int(piece))
    while parts and parts[-1] == 0:
        parts.pop()
    return tuple(parts)


def check_update():
    """Returns (status, detail); status is new, current, none or error."""
    request = urllib.request.Request(
        f"https://api.github.com/repos/{GITHUB_REPO}/releases/latest",
        headers={"Accept": "application/vnd.github+json", "User-Agent": "CardPayoffPlanner"})
    try:
        with urllib.request.urlopen(request, timeout=10) as reply:
            tag = str(json.load(reply)["tag_name"])
    except urllib.error.HTTPError as e:
        return ("none", "") if e.code == 404 else ("error", f"GitHub answered with error {e.code}.")
    except (OSError, ValueError, KeyError, TypeError):
        return "error", "Check your internet connection and try again."
    latest = version_tuple(tag)
    if latest is None:
        return "error", f"The latest release has an unusual version name: {tag}"
    return ("new", tag) if latest > version_tuple(VERSION) else ("current", tag)


def clean_card(raw):
    mode = raw.get("mode")
    typed = max(0, int(raw.get("minimum", 0)))
    region, bank = raw.get("region"), raw.get("bank")
    if region not in BANK_RULES:  # saved by an older version
        old = raw.get("min_rule", "own" if typed else "")
        region = {"qc5": "Quebec", "us1": "United States"}.get(old, "Canada")
        bank = {"own": MIN_OWN, "ca3": "Not listed: 3% of balance"}.get(old)
    if not isinstance(bank, str) or not bank:
        bank = default_bank(region)
    return {
        "name": str(raw["name"]),
        "type": raw.get("type") if raw.get("type") in CARD_TYPES else "Other",
        "balance": max(0, int(raw["balance"])),
        "limit": max(1, int(raw["limit"])),
        "apr": min(100.0, max(0.0, float(raw["apr"]))),
        "months": min(MAX_MONTHS, max(1, int(raw["months"]))),
        "budget": max(0, int(raw.get("budget", 0))),
        "minimum": typed,
        "region": region,
        "bank": bank,
        "mode": mode if mode in MODES else MODE_STEPS,
    }


def load_cards(path):
    if not os.path.exists(path):
        return []
    with open(path, encoding="utf-8") as f:
        return [clean_card(c) for c in json.load(f)["cards"]]


def save_cards(path, cards):
    temp = path + ".tmp"
    with open(temp, "w", encoding="utf-8") as f:
        json.dump({"cards": cards}, f, indent=2)
    os.replace(temp, path)


# ---------------------------------------------------------------- window

BG, PANEL, FIELD = "#10151f", "#182030", "#212c40"
TEXT, MUTED = "#e8edf6", "#9aa7bd"
BLUE, BLUE_DARK = "#2f7df6", "#1f62c9"


def band(pct):
    """Background and text colour for a utilization %."""
    if pct >= 50:
        return "#c93a3a", "#ffffff"
    if pct >= 30:
        return "#e08a2b", "#1a1206"
    if pct >= 10:
        return "#ecd04a", "#1d1903"
    return "#43b75d", "#06180b"


def build_app():
    import customtkinter as ctk

    ctk.set_appearance_mode("dark")
    ctk.set_default_color_theme("blue")

    class App(ctk.CTk):
        def __init__(self):
            super().__init__(fg_color=BG)
            self.title(APP_NAME)
            self.scale = ctk.ScalingTracker.get_widget_scaling(self)
            win = ctk.ScalingTracker.get_window_scaling(self)
            wide = min(1280, int(self.winfo_screenwidth() / win) - 40)
            tall = min(780, int(self.winfo_screenheight() / win) - 100)
            self.geometry(f"{max(wide, 960)}x{max(tall, 500)}+16+16")
            self.minsize(960, 500)
            try:
                self.iconbitmap(resource("icon.ico"))
            except tk.TclError:
                pass  # no icon file, or not on Windows
            self.path = data_path()
            self.rules_path = os.path.join(os.path.dirname(self.path), "bank_rules.json")
            try:
                with open(self.rules_path, encoding="utf-8") as f:
                    use_rules(f.read())
            except (OSError, ValueError):
                pass  # none saved yet: the built-in rules are used
            self.selected = None
            self.rows = []
            self.cards = self.load()

            self.grid_columnconfigure(1, weight=1)
            self.grid_rowconfigure(0, weight=1)
            self.build_left()
            self.build_right()
            if self.cards:
                self.select(0)
            else:
                self.new_card()
            self.refresh()
            self.bind("<Configure>", self.check_scale)
            self.fetch_rules()

        def px(self, size):
            """Plain tk widgets don't follow Windows display scaling, so do it here."""
            return max(1, round(size * self.scale))

        def check_scale(self, event):
            if event.widget is self:
                now = ctk.ScalingTracker.get_widget_scaling(self)
                if now != self.scale:
                    self.scale = now
                    self.style_table()
                    self.draw_chart()

        def load(self):
            try:
                return load_cards(self.path)
            except (OSError, ValueError, KeyError, TypeError, AttributeError):
                try:
                    os.replace(self.path, self.path + ".bad")
                    note = "It was kept as card_payoff_data.json.bad."
                except OSError:
                    note = "It could not be renamed."
                messagebox.showwarning(APP_NAME,
                                       f"The saved card file couldn't be read. {note}")
                return []

        def save(self):
            try:
                save_cards(self.path, self.cards)
            except OSError as e:
                messagebox.showerror(APP_NAME, f"Couldn't save your cards:\n{e}")

        # ---- left side
        def build_left(self):
            left = ctk.CTkFrame(self, fg_color=PANEL, corner_radius=0, width=310)
            left.grid(row=0, column=0, sticky="ns")
            left.grid_propagate(False)
            left.grid_columnconfigure(0, weight=1)
            left.grid_rowconfigure(0, weight=1)
            body = ctk.CTkScrollableFrame(left, fg_color="transparent", corner_radius=0)
            body.grid(row=0, column=0, sticky="nsew")
            body.grid_columnconfigure(0, weight=1)

            top = ctk.CTkFrame(body, fg_color="transparent")
            top.grid(row=0, column=0, sticky="ew", padx=(10, 4), pady=(10, 6))
            ctk.CTkLabel(top, text="My cards", text_color=TEXT,
                         font=("Segoe UI", 18, "bold")).pack(side="left")
            ctk.CTkButton(top, text="+ New card", width=96, fg_color=FIELD,
                          hover_color=BLUE_DARK, command=self.new_card).pack(side="right")

            self.card_list = ctk.CTkFrame(body, fg_color="transparent")
            self.card_list.grid(row=1, column=0, sticky="ew", padx=(10, 4))

            form = ctk.CTkFrame(body, fg_color="transparent")
            form.grid(row=2, column=0, sticky="ew", padx=(10, 4), pady=(14, 6))
            form.grid_columnconfigure(1, weight=1)
            self.fields, self.field_labels = {}, {}
            for i, (key, label) in enumerate([
                    ("name", "Card name"), ("limit", "Limit ($)"),
                    ("balance", "Balance ($)"), ("apr", "Interest rate (%)"),
                    ("months", "Pay off in (months)"), ("budget", "I can pay ($/month)"),
                    ("minimum", "Minimum ($)")]):
                # pickers sit under the name and above the minimum
                i += (key != "name") + 2 * (key == "minimum")
                lab = ctk.CTkLabel(form, text=label, text_color=MUTED, anchor="w")
                lab.grid(row=i, column=0, sticky="w", pady=3, padx=(0, 10))
                entry = ctk.CTkEntry(form, fg_color=FIELD, border_width=0, text_color=TEXT)
                entry.grid(row=i, column=1, sticky="ew", pady=3)
                entry.bind("<Return>", lambda _e: self.submit())
                self.fields[key], self.field_labels[key] = entry, lab


            def picker(row, label, values, command=None):
                ctk.CTkLabel(form, text=label, text_color=MUTED, anchor="w").grid(
                    row=row, column=0, sticky="w", pady=3, padx=(0, 10))
                menu = ctk.CTkOptionMenu(form, values=values, width=140, fg_color=FIELD,
                                         button_color=FIELD, button_hover_color=BLUE_DARK,
                                         text_color=TEXT, dynamic_resizing=False,
                                         font=("Segoe UI", 12), command=command)
                menu.grid(row=row, column=1, sticky="ew", pady=3)
                return menu
            self.card_type = picker(1, "Card type", CARD_TYPES)
            self.region = picker(7, "Where you live", list(BANK_RULES), self.region_changed)
            self.bank = picker(8, "Card's bank", [MIN_OWN], self.bank_changed)

            self.mode = ctk.CTkSegmentedButton(form, values=MODES, command=self.mode_changed,
                                               selected_color=BLUE, selected_hover_color=BLUE_DARK)
            self.mode.grid(row=10, column=0, columnspan=2, sticky="ew", pady=(10, 4))
            self.mode_help = ctk.CTkLabel(form, text="", text_color=MUTED, justify="left",
                                          anchor="nw", wraplength=255, height=50,
                                          font=("Segoe UI", 12))
            self.mode_help.grid(row=11, column=0, columnspan=2, sticky="ew")
            self.delete_btn = ctk.CTkButton(form, text="Delete this card", fg_color="transparent",
                                            text_color=MUTED, hover_color=FIELD,
                                            command=self.delete)
            self.delete_btn.grid(row=12, column=0, columnspan=2, sticky="ew")

            # Always visible, however short the window is
            foot = ctk.CTkFrame(left, fg_color="transparent")
            foot.grid(row=1, column=0, sticky="ew", padx=16, pady=(4, 10))
            foot.grid_columnconfigure((0, 1), weight=1)
            self.error = ctk.CTkLabel(foot, text="", text_color="#ff8a8a", wraplength=270,
                                      justify="left", anchor="w", height=18)
            self.error.grid(row=0, column=0, columnspan=2, sticky="ew")
            ctk.CTkButton(foot, text="Save and calculate", height=38, fg_color=BLUE,
                          hover_color=BLUE_DARK, font=("Segoe UI", 14, "bold"),
                          command=self.submit).grid(row=1, column=0, columnspan=2,
                                                    sticky="ew", pady=(4, 6))
            self.update_btn = ctk.CTkButton(foot, text="Check for updates", width=130,
                                            fg_color=FIELD, hover_color=BLUE_DARK,
                                            command=self.start_update_check)
            self.update_btn.grid(row=2, column=0, sticky="ew", padx=(0, 4))
            ctk.CTkButton(foot, text="About", width=100, fg_color=FIELD, hover_color=BLUE_DARK,
                          command=self.about).grid(row=2, column=1, sticky="ew", padx=(4, 0))

        # ---- right side
        def build_right(self):
            self.tabs = ctk.CTkTabview(self, fg_color=BG, segmented_button_selected_color=BLUE,
                                       segmented_button_selected_hover_color=BLUE_DARK)
            self.tabs.grid(row=0, column=1, sticky="nsew", padx=16, pady=(6, 16))
            plan = self.tabs.add("Payoff plan")
            chart = self.tabs.add("Utilization chart")

            plan.grid_columnconfigure(0, weight=1)
            plan.grid_rowconfigure(3, weight=1)
            self.headline = ctk.CTkLabel(plan, text="", text_color=TEXT, anchor="w",
                                         justify="left", font=("Segoe UI", 24, "bold"))
            self.headline.grid(row=0, column=0, sticky="ew", pady=(8, 0))
            self.subline = ctk.CTkLabel(plan, text="", text_color=MUTED, anchor="w",
                                        justify="left", wraplength=800, font=("Segoe UI", 14))
            self.subline.grid(row=1, column=0, sticky="ew", pady=(2, 4))
            self.warning = ctk.CTkLabel(plan, text="", text_color="#1a1206", fg_color="#ecb04a",
                                        corner_radius=6, anchor="w", justify="left",
                                        wraplength=800, font=("Segoe UI", 13, "bold"))
            self.warning.grid(row=2, column=0, sticky="ew", pady=(4, 8), ipady=4)
            self.warning.grid_remove()

            box = tk.Frame(plan, bg=PANEL)
            box.grid(row=3, column=0, sticky="nsew")
            box.grid_columnconfigure(0, weight=1)
            box.grid_rowconfigure(0, weight=1)
            cols = [("month", "Month"), ("start", "Balance"), ("payment", "Pay this"),
                    ("minimum", "Minimum"), ("interest", "Interest"), ("principal", "Off balance"),
                    ("end", "Balance left"), ("util", "Utilization")]
            self.table = ttk.Treeview(box, columns=[c[0] for c in cols], show="headings",
                                      style="Plan.Treeview", selectmode="none")
            for key, label in cols:
                self.table.heading(key, text=label)
            for name, pct in (("red", 50), ("orange", 30), ("yellow", 10), ("green", 0)):
                back, fore = band(pct)
                self.table.tag_configure(name, background=back, foreground=fore)
            self.columns = [c[0] for c in cols]
            self.style_table()
            self.table.grid(row=0, column=0, sticky="nsew")
            bar = ctk.CTkScrollbar(box, command=self.table.yview)
            bar.grid(row=0, column=1, sticky="ns")
            self.table.configure(yscrollcommand=bar.set)

            foot = ctk.CTkFrame(plan, fg_color="transparent")
            foot.grid(row=4, column=0, sticky="ew", pady=(10, 0))
            self.export_btn = ctk.CTkButton(foot, text="Export CSV", width=100, fg_color=FIELD,
                                            hover_color=BLUE_DARK, command=self.export)
            self.export_btn.pack(side="right", padx=(10, 0))
            note = ctk.CTkLabel(foot, text="Estimate only, not financial advice. Assumes no new "
                                           "purchases or fees. Always pay at least the minimum "
                                           "on your statement.",
                                text_color=MUTED, justify="left", anchor="w", wraplength=700,
                                font=("Segoe UI", 12))
            note.pack(side="left", fill="x", expand=True)

            def wrap(event):
                width = int(event.width / self.scale)
                self.subline.configure(wraplength=max(200, width - 10))
                self.warning.configure(wraplength=max(200, width - 30))
                note.configure(wraplength=max(200, width - 130))
            box.bind("<Configure>", wrap)

            chart.grid_columnconfigure(0, weight=1)
            chart.grid_rowconfigure(1, weight=1)
            self.chart_head = ctk.CTkLabel(chart, text="", text_color=TEXT, anchor="w",
                                           justify="left", font=("Segoe UI", 16, "bold"))
            self.chart_head.grid(row=0, column=0, sticky="ew", pady=(8, 8))
            area = tk.Frame(chart, bg=PANEL)
            area.grid(row=1, column=0, sticky="nsew")
            area.grid_columnconfigure(0, weight=1)
            area.grid_rowconfigure(0, weight=1)
            self.canvas = tk.Canvas(area, bg=PANEL, highlightthickness=0)
            self.canvas.grid(row=0, column=0, sticky="nsew")
            down = ctk.CTkScrollbar(area, command=self.canvas.yview)
            down.grid(row=0, column=1, sticky="ns")
            across = ctk.CTkScrollbar(area, orientation="horizontal", command=self.canvas.xview)
            across.grid(row=1, column=0, sticky="ew")
            self.canvas.configure(yscrollcommand=down.set, xscrollcommand=across.set)
            self.chart = tk.Frame(self.canvas, bg=PANEL)
            self.chart_item = self.canvas.create_window(0, 0, window=self.chart, anchor="nw")
            self.canvas.bind("<Configure>", lambda _e: self.fit_chart())
            for w in (self.canvas, self.chart):
                w.bind("<MouseWheel>", self.wheel)

        def wheel(self, event):
            if self.canvas.yview() != (0.0, 1.0):
                self.canvas.yview_scroll(-1 if event.delta > 0 else 1, "units")

        def fit_chart(self):
            self.chart.update_idletasks()
            width = max(self.chart.winfo_reqwidth(), self.canvas.winfo_width())
            self.canvas.itemconfigure(self.chart_item, width=width)
            self.canvas.configure(scrollregion=(0, 0, width, self.chart.winfo_reqheight()))

        def style_table(self):
            style = ttk.Style(self)
            style.theme_use("clam")
            style.configure("Plan.Treeview", background=PANEL, fieldbackground=PANEL,
                            foreground=TEXT, rowheight=self.px(32), borderwidth=0,
                            bordercolor=PANEL, lightcolor=PANEL, darkcolor=PANEL,
                            font=("Segoe UI", -self.px(14)))
            style.configure("Plan.Treeview.Heading", background=FIELD, foreground=TEXT,
                            relief="flat", padding=self.px(6),
                            font=("Segoe UI", -self.px(13), "bold"))
            style.map("Plan.Treeview.Heading", background=[("active", FIELD)])
            for key in self.columns:
                self.table.column(key, anchor="center", minwidth=self.px(40),
                                  width=self.px(50 if key == "month" else 72))

        # ---- about and updates
        def fetch_rules(self):
            """Gets the newest bank rules in the background; quietly skips it offline."""
            result = []
            threading.Thread(target=lambda: result.append(download_rules()), daemon=True).start()

            def poll():
                if not result:
                    self.after(200, poll)
                    return
                try:
                    if result[0] is None or not use_rules(result[0]):
                        return
                    with open(self.rules_path, "w", encoding="utf-8") as f:
                        f.write(result[0])
                except (OSError, ValueError):
                    pass
                self.region_changed(self.region.get())
                self.draw_plan()
            poll()

        def about(self):
            messagebox.showinfo(f"About {APP_NAME}",
                                f"{APP_NAME} {VERSION}\nMade by {AUTHOR}\n"
                                f"Inspired by {INSPIRED_BY}\n\n"
                                "Free to use. Results are estimates, not financial advice.\n"
                                f"Bank rules last updated: {RULES_DATE}\n\n"
                                "Your card details stay on this computer:\n"
                                f"{self.path}")

        def start_update_check(self):
            self.update_btn.configure(state="disabled", text="Checking...")
            result = []
            threading.Thread(target=lambda: result.append(check_update()), daemon=True).start()

            def poll():
                if not result:
                    self.after(100, poll)
                    return
                self.update_btn.configure(state="normal", text="Check for updates")
                self.show_update(*result[0])
            poll()

        def show_update(self, status, detail):
            if status == "new":
                if messagebox.askyesno("Update available",
                                       f"Version {detail.lstrip('vV')} is out. You have {VERSION}."
                                       "\n\nOpen the download page?"):
                    webbrowser.open(f"https://github.com/{GITHUB_REPO}/releases/latest")
            elif status == "current":
                messagebox.showinfo("Updates", f"You have the latest version ({VERSION}).")
            elif status == "none":
                messagebox.showinfo("Updates", "No releases have been published yet.")
            else:
                messagebox.showwarning("Updates", f"Couldn't check for updates.\n{detail}")

        # ---- actions
        def mode_changed(self, mode):
            self.mode_help.configure(text=MODE_HELP[mode])
            shown, hidden = ("budget", "months") if mode == MODE_BUDGET else ("months", "budget")
            self.fields[hidden].grid_remove()
            self.field_labels[hidden].grid_remove()
            self.fields[shown].grid()
            self.field_labels[shown].grid()

        def region_changed(self, region):
            banks = list(BANK_RULES[region]) + [MIN_OWN]
            self.bank.configure(values=banks)
            if self.bank.get() not in banks:
                self.bank.set(default_bank(region))
            self.bank_changed(self.bank.get())

        def bank_changed(self, bank):
            for w in (self.fields["minimum"], self.field_labels["minimum"]):
                if bank == MIN_OWN:
                    w.grid()
                else:
                    w.grid_remove()

        def fill(self, values, mode, region="Canada", bank=None, card_type="Visa"):
            self.card_type.set(card_type)
            self.region.set(region)
            self.bank.set(bank or default_bank(region))
            self.region_changed(region)
            for key, entry in self.fields.items():
                entry.delete(0, "end")
                if values.get(key):
                    entry.insert(0, values[key])
            self.focus()
            self.mode.set(mode)
            self.mode_changed(mode)
            self.error.configure(text="")

        def new_card(self):
            self.selected = None
            region = self.cards[-1]["region"] if self.cards else "Canada"
            self.fill({"months": "12"}, MODE_STEPS, region)
            self.delete_btn.configure(state="disabled")
            self.fields["name"].focus()
            self.refresh()

        def select(self, index):
            self.selected = index
            c = self.cards[index]
            self.fill({"name": c["name"], "limit": f"{c['limit'] / 100:.2f}",
                       "balance": f"{c['balance'] / 100:.2f}", "apr": f"{c['apr']:g}",
                       "months": str(c["months"]),
                       "minimum": f"{c['minimum'] / 100:.2f}" if c["minimum"] else "",
                       "budget": f"{c['budget'] / 100:.2f}" if c["budget"] else ""},
                      c["mode"], c["region"], c["bank"], c["type"])
            self.delete_btn.configure(state="normal")
            self.refresh()

        def submit(self):
            get = {k: e.get() for k, e in self.fields.items()}
            mode = self.mode.get()
            bank, kind = self.bank.get(), self.card_type.get()
            old = self.cards[self.selected] if self.selected is not None else {}
            try:
                card = {
                    "name": get["name"].strip() or default_name(bank, kind, len(self.cards) + 1),
                    "type": kind,
                    "limit": round(parse_number(get["limit"], "Limit", 1, 10_000_000) * 100),
                    "balance": round(parse_number(get["balance"], "Balance", 0, 10_000_000) * 100),
                    "apr": parse_number(get["apr"], "Interest rate", 0, 100),
                    "months": old.get("months", 12), "budget": old.get("budget", 0),
                    "minimum": 0, "region": self.region.get(), "bank": bank, "mode": mode,
                }
                if bank == MIN_OWN and get["minimum"].strip():
                    card["minimum"] = round(parse_number(get["minimum"], "Minimum payment",
                                                         0, 10_000_000) * 100)
                if mode == MODE_BUDGET:
                    card["budget"] = round(parse_number(get["budget"], "Monthly payment",
                                                        1, 10_000_000) * 100)
                else:
                    months = parse_number(get["months"], "Months", 1, MAX_MONTHS)
                    if months != int(months):
                        raise ValueError("Months needs to be a whole number.")
                    card["months"] = int(months)
            except ValueError as e:
                self.error.configure(text=str(e))
                return
            if self.selected is None:
                self.cards.append(card)
                self.selected = len(self.cards) - 1
            else:
                self.cards[self.selected] = card
            self.save()
            self.select(self.selected)

        def delete(self):
            if self.selected is None:
                return
            name = self.cards[self.selected]["name"]
            if not messagebox.askyesno("Delete card", f"Delete {name} and its plan?"):
                return
            del self.cards[self.selected]
            self.save()
            if self.cards:
                self.select(0)
            else:
                self.new_card()

        def export(self):
            card = self.cards[self.selected]
            safe = "".join(ch for ch in card["name"] if ch.isalnum() or ch in " _-").strip()
            path = filedialog.asksaveasfilename(defaultextension=".csv",
                                                filetypes=[("CSV file", "*.csv")],
                                                initialfile=f"{safe or 'card'} payoff plan.csv")
            if not path:
                return
            try:
                with open(path, "w", newline="", encoding="utf-8-sig") as f:
                    out = csv.writer(f)
                    out.writerow(["Month", "Balance", "Payment", "Minimum", "Interest",
                                  "Off the balance", "Balance left", "Utilization %"])
                    for i, r in enumerate(self.rows, 1):
                        least = minimum_for(card, r, i)
                        out.writerow([i, f"{r['start'] / 100:.2f}", f"{r['payment'] / 100:.2f}",
                                      "" if least is None else f"{least / 100:.2f}"]
                                     + [f"{r[k] / 100:.2f}" for k in
                                        ("interest", "principal", "end")]
                                     + [f"{utilization(r['end'], card['limit']):.1f}"])
            except OSError as e:
                messagebox.showerror("Export CSV", f"Couldn't save the file:\n{e}")

        # ---- drawing
        def refresh(self):
            for w in self.card_list.winfo_children():
                w.destroy()
            if self.cards:
                self.card_list.grid()
            else:
                self.card_list.grid_remove()
            for i, c in enumerate(self.cards):
                pct = utilization(c["balance"], c["limit"])
                back, fore = band(pct)
                row = ctk.CTkFrame(self.card_list, fg_color="transparent")
                row.pack(fill="x", pady=2)
                ctk.CTkLabel(row, text=f"{pct:.0f}%", width=52, height=36, corner_radius=6,
                             fg_color=back, text_color=fore,
                             font=("Segoe UI", 13, "bold")).pack(side="right", padx=(4, 0))
                label = c["name"]
                if c["type"] != "Other" and c["type"].lower() not in label.lower():
                    label += f"  ({c['type']})"
                if len(label) > 32:
                    label = label[:31] + "…"
                ctk.CTkButton(row, text=label, anchor="w", height=36,
                              fg_color=BLUE if i == self.selected else FIELD,
                              hover_color=BLUE_DARK,
                              command=lambda i=i: self.select(i)).pack(
                                  side="left", fill="x", expand=True)
            self.draw_plan()
            self.draw_chart()

        def draw_plan(self):
            self.table.delete(*self.table.get_children())
            self.rows = []
            self.warning.grid_remove()
            self.export_btn.configure(state="disabled")
            if self.selected is None:
                self.headline.configure(text="Add a card to get its payoff plan")
                self.subline.configure(text="Fill in the limit, balance, interest rate and how "
                                            "many months you want, then press Save and calculate.")
                return
            card = self.cards[self.selected]
            rows = make_plan(card)
            if rows is None:
                interest = month_interest(card["balance"], card["apr"])
                self.headline.configure(text="That payment won't clear the card")
                self.subline.configure(text=f"Interest alone is about {money(interest)} a month. "
                                            f"Your payment has to be comfortably above that.")
                return
            if not rows:
                self.headline.configure(text=f"{card['name']} is paid off")
                self.subline.configure(text="There's no balance left on this card.")
                return
            self.rows = rows
            self.export_btn.configure(state="normal")
            first, n = rows[0], len(rows)
            total = sum(r["interest"] for r in rows)
            self.headline.configure(text=f"Pay {money(first['payment'])} this month")
            estimated = card["bank"] != MIN_OWN
            least = minimum_for(card, first, 1)
            self.table.heading("minimum", text="Est. min." if estimated else "Minimum")
            extra = "" if least is None else (
                f"\nMinimum this month: about {money(least)}, using {rule_text(card)}. "
                "Your statement has the exact amount." if estimated
                else f"\nThe card's minimum this month is {money(least)}.")
            self.subline.configure(
                text=f"{money(first['principal'])} off the balance + {money(first['interest'])} "
                     f"interest. Paid off in {n} month{'' if n == 1 else 's'}, "
                     f"with {money(total)} interest in total.{extra}")
            low = below_minimum(card, rows)
            if low:
                self.warning.configure(
                    text=f"In month {low[0]}, this plan pays less than the card's "
                         f"{'estimated ' if estimated else ''}{money(low[1])} minimum. "
                         f"Pay at least the minimum to avoid late fees, or choose a faster plan.")
                self.warning.grid()
            for i, r in enumerate(rows, 1):
                least = minimum_for(card, r, i)
                pct = utilization(r["end"], card["limit"])
                tag = ("red" if pct >= 50 else "orange" if pct >= 30
                       else "yellow" if pct >= 10 else "green")
                self.table.insert("", "end", tags=(tag,), values=(
                    i, money(r["start"]), money(r["payment"]),
                    "-" if least is None else money(least), money(r["interest"]),
                    money(r["principal"]), "ZERO" if r["end"] == 0 else money(r["end"]),
                    f"{pct:.0f}%" if pct == 0 or pct >= 1 else "<1%"))

        def draw_chart(self):
            for w in self.chart.winfo_children():
                w.destroy()
            if not self.cards:
                self.chart_head.configure(text="Your cards will show up here")
                return
            balance = sum(c["balance"] for c in self.cards)
            limit = sum(c["limit"] for c in self.cards)
            self.chart_head.configure(
                text=f"Overall: {money(balance)} of {money(limit)} used "
                     f"({utilization(balance, limit):.0f}%).\n"
                     f"Each % column shows what to pay to get down to it.")
            steps = [90, 80, 70, 60, 50, 40, 30, 20, 10, 0]

            def cell(r, c, text, back=FIELD, fore=TEXT, bold=False, anchor="center"):
                tk.Label(self.chart, text=text, bg=back, fg=fore, anchor=anchor,
                         padx=self.px(5), pady=self.px(8),
                         font=("Segoe UI", -self.px(13), "bold" if bold else "normal")).grid(
                             row=r, column=c, sticky="nsew", padx=1, pady=1)

            for c, text in enumerate(["Card", "Balance", "Limit", "Rate", "Now"]):
                cell(0, c, text, bold=True)
            for c, pct in enumerate(steps, 5):
                cell(0, c, f"{pct}%", *band(pct), bold=True)
            for c in range(5 + len(steps)):
                self.chart.grid_columnconfigure(c, weight=3 if c == 0 else 1,
                                                minsize=self.px(140) if c == 0 else 0)
            for r, card in enumerate(self.cards, 1):
                pct = utilization(card["balance"], card["limit"])
                name = card["name"] if len(card["name"]) <= 18 else card["name"][:17] + "…"
                cell(r, 0, name, PANEL, anchor="w")
                cell(r, 1, f"${card['balance'] / 100:,.0f}", PANEL)
                cell(r, 2, f"${card['limit'] / 100:,.0f}", PANEL)
                cell(r, 3, f"{card['apr']:g}%", PANEL)
                cell(r, 4, f"{pct:.0f}%", *band(pct), bold=True)
                for c, target in enumerate(steps, 5):
                    need = card["balance"] - card["limit"] * target // 100
                    if need > 0:
                        cell(r, c, f"${math.ceil(need / 100):,}", *band(target))
                    else:
                        cell(r, c, "✓", PANEL, MUTED)
            self.fit_chart()

    return App()


if __name__ == "__main__":
    try:
        app = build_app()
    except ModuleNotFoundError as err:
        if err.name != "customtkinter":
            raise
        print("This program needs customtkinter. Run:  pip install customtkinter")
        input("Press Enter to close.")
        sys.exit(1)
    app.mainloop()
