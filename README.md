# Card Payoff Planner

A free Windows program that works out a month-by-month plan to pay off a credit card. Made by ArchivSect1986.

## Download

Get the Windows program from the Releases page, unzip it and run `CardPayoffPlanner.exe`. There is nothing to install.

Windows may say the publisher is unknown, because the program isn't code-signed. If you downloaded it from this page and want to run it, choose **More info**, then **Run anyway**.

## How to use it

1. Name the card, choose its type (Visa, Mastercard and so on; it's just a label), then enter its limit, balance and interest rate. Then pick where you live and the card's bank, and the program estimates the minimum payment for every month and warns you if a plan pays less. If you know the exact amount, choose **I'll type it in**.
2. Choose a plan type:
   - **Even steps:** the balance drops by the same amount each month, plus interest.
   - **Same payment:** one fixed payment until the card is paid off.
   - **My budget:** enter what you can pay and see how long it takes.
3. Press **Save and calculate**.

The **Utilization chart** tab shows all your cards and what to pay to bring each one down to 90%, 80% and so on to 0%.

## Good to know

- Results are estimates, not financial advice. Interest is worked out monthly, but most cards charge it daily, so your statement will differ a little.
- Minimum payments are estimates. They use each bank's usual rule, without fees or past-due amounts. Banks can change their rules and some cards differ, so check your statement.
- Plans assume no new purchases or fees. Always pay at least the minimum on your statement.
- Your card details stay on your computer, in `%APPDATA%\CardPayoffPlanner`. The program never asks for a card number. It goes online for two things, both from this GitHub page: the newest bank rules when it opens, and the latest version number when you press **Check for updates**. Nothing about your cards is ever sent.

## Phone version

Open https://archivsect1986.github.io/CardPayoffPlanner/ on an iPhone or Android phone and add it to the home screen.

## Updating the bank rules

Edit `docs/bank_rules.json` here on GitHub, change the `updated` date and commit. The Windows and phone versions both pick it up the next time they're opened with internet. No new release is needed.

## Inspired by

The idea came from [AshAllAboutMoney on TikTok](https://www.tiktok.com/@ashallaboutmoney), who works out card payoff plans by hand in a notebook. This is an independent program; she did not make it and is not affiliated with it.

## Build it from source

The Windows program is C# (WPF) on .NET Framework 4.8, which is part of Windows 10 and 11.

Open `windows/CardPayoffPlanner.sln` in Visual Studio and build **Release**, or double-click `windows/Build Release.bat`, which also makes the zip for a GitHub release. The phone app is in `docs`.

Version 1.0.0 was written in Python. Its code is under the `v1.0.0` tag.
