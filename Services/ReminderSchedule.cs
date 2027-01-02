using MarketPulse.Models;

namespace MarketPulse.Services;

internal static class ReminderSchedule
{
	internal static readonly DigestSchedule[] Slots = DigestSchedule.All.Where(s => s.Time != null).ToArray();

	internal static bool CanRun(bool stopped, bool enabled, string? queuedGeneration, string currentGeneration) =>
		!stopped && enabled && queuedGeneration == currentGeneration;

	// NSE capital market circulars CMTR71775, CMTR72260 and CMTR78111. These are
	// exclusions for regular weekday reminders, never proof of a trading session.
	private static bool Holiday(DateTime day) => day.Year switch
	{
		2026 => day.Month * 100 + day.Day is 115 or 126 or 303 or 326 or 331 or 403 or 414
			or 501 or 528 or 626 or 914 or 1002 or 1020 or 1110 or 1124 or 1225,
		2027 => day.Month * 100 + day.Day is 126 or 310 or 322 or 326 or 414 or 415 or 419 or 517 or 616 or 1029,
		_ => false
	};

	private static bool Applies(DigestSchedule slot, DateTime day) => slot.Day is DayOfWeek specific
		? day.DayOfWeek == specific
		: day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && !Holiday(day);

	internal static DateTimeOffset Next(DigestSchedule slot, DateTimeOffset now)
	{
		var india = DigestSchedule.InIndia(now);
		var day = india.Date.Add(slot.Time!.Value.ToTimeSpan());
		while (day <= india.DateTime || !Applies(slot, day))
			day = day.AddDays(1);
		return new(day, india.Offset);
	}

	internal static bool Relevant(DigestSchedule slot, DateTimeOffset due, DateTimeOffset now)
	{
		var india = DigestSchedule.InIndia(now);
		var intended = DigestSchedule.InIndia(due);
		return now >= due && now - due < TimeSpan.FromMinutes(45) &&
			intended.Date == india.Date && Applies(slot, india.Date) &&
			intended.TimeOfDay == slot.Time!.Value.ToTimeSpan() &&
			!Slots.Any(s => Applies(s, india.Date) && s.Time > slot.Time && s.Time.Value.ToTimeSpan() <= india.TimeOfDay);
	}
}
