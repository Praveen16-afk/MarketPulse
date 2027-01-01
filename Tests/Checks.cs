#!/usr/bin/env dotnet
#:include ../Models/MarketDigest.cs
#:include ../Models/StockHistory.cs
#:include ../Services/MarketDigestService.Calculations.cs
#:include ../Services/ReminderSchedule.cs

using MarketPulse.Models;
using MarketPulse.Services;

// Offline arithmetic fixtures only. This file is excluded from the Android app.
var checks = 0;
void Check(bool condition, string name)
{
	if (!condition) throw new InvalidOperationException(name);
	checks++;
}

var opening = DigestSchedule.All.Single(s => s.Type == DigestType.Opening);
var weekly = DigestSchedule.All.Single(s => s.Type == DigestType.Weekly);
var ist = TimeSpan.FromMinutes(330);
var due = new DateTimeOffset(2026, 12, 28, 9, 20, 0, ist);
Check(ReminderSchedule.Next(opening, due.AddDays(-4).ToUniversalTime()) == due, "Skip holiday and weekend");
Check(ReminderSchedule.Next(opening, due) == due.AddDays(1), "Successor must advance");
Check(ReminderSchedule.Next(weekly, due) == new DateTimeOffset(2027, 1, 2, 10, 0, 0, ist), "Saturday IST");
Check(!ReminderSchedule.Relevant(opening, due, due.AddSeconds(-1)), "Early worker");
Check(ReminderSchedule.Relevant(opening, due, due.AddMinutes(44)), "Within delivery window");
Check(!ReminderSchedule.Relevant(opening, due, due.AddMinutes(45)), "Expired delivery");
Check(ReminderSchedule.CanRun(false, true, "a/b", "a/b"), "Current work");
Check(!ReminderSchedule.CanRun(true, true, "a/b", "a/b"), "Worker stopped");
Check(!ReminderSchedule.CanRun(false, false, "a/b", "a/b"), "Preference disabled");
Check(!ReminderSchedule.CanRun(false, true, "a/b", "c/b"), "Master off then on");
Check(!ReminderSchedule.CanRun(false, true, "a/b", "a/c"), "Slot off then on");
Check(!ReminderSchedule.CanRun(false, true, null, "a/b"), "Obsolete worker");

var friday = new DateOnly(2026, 12, 25);
DailyPrice Price(int offset, decimal value) => new(friday.AddDays(offset), value, value, value, value, null);
var history = new StockHistory([Price(-7, 8), Price(-3, 6), Price(-1, 10), Price(3, 12)], null, due);
var row = MarketDigestService.WeeklyRow("TEST", history, friday);
Check(row is { Percent: 25, BaseClose: 8 } && row.TradingDay == friday.AddDays(-1), "Last two available closes");
Check(MarketDigestService.WeeklyRow("TEST", history with { Prices = [Price(-1, 10)] }, friday) == null, "Missing week");
Check(MarketDigestService.WeeklyRow("TEST", history with { Prices = [Price(-7, 0), Price(-1, 10)] }, friday) == null, "Zero denominator");

MarketDigest Snapshot(DigestSchedule slot, TimeSpan age, params DigestRow[] rows) =>
	MarketDigestService.Compose(slot, null, due, [new("Test", rows, "", Fetched: due - age)]);
var up = new DigestRow("A", 1, 1);
var daily = Snapshot(opening, TimeSpan.FromSeconds(299), up, new("B", 1, -1), new("C", 1, 0), new("D", null, null));
Check(daily.Summary.Contains("1 up, 1 down, 1 unchanged"), "Missing value excluded");
Check(daily.Status.Contains("Partial") && !daily.Status.Contains("Stale"), "Fresh partial digest");
Check(Snapshot(opening, TimeSpan.FromMinutes(5), up).Status.Contains("Stale"), "Daily expiry");
Check(!Snapshot(weekly, TimeSpan.FromHours(23), up).Status.Contains("Stale"), "Weekly freshness");
Check(Snapshot(weekly, TimeSpan.Zero, up with { Fetched = due.AddDays(-1) }).Status.Contains("Stale"), "Weekly row expiry");
try
{
	Snapshot(opening, TimeSpan.Zero);
	throw new InvalidOperationException("Accepted empty digest");
}
catch (InvalidDataException) { checks++; }
Console.WriteLine($"{checks} checks passed.");
