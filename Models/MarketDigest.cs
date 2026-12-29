namespace MarketPulse.Models;

public enum DigestType { Manual, Opening, Morning, Midday, PreClosing, Closing, EndOfDay, Weekly }

public sealed record DigestSchedule(DigestType Type, string Title, TimeOnly? Time, DayOfWeek? Day = null)
{
	public static readonly IReadOnlyList<DigestSchedule> All =
	[
		new(DigestType.Manual, "Manual digest", null),
		new(DigestType.Opening, "Market opening", new(9, 20)),
		new(DigestType.Morning, "Morning update", new(11, 0)),
		new(DigestType.Midday, "Midday update", new(13, 0)),
		new(DigestType.PreClosing, "Pre-closing update", new(15, 0)),
		new(DigestType.Closing, "Closing summary", new(15, 45)),
		new(DigestType.EndOfDay, "End-of-day recap", new(20, 0)),
		new(DigestType.Weekly, "Weekly recap", new(10, 0), DayOfWeek.Saturday)
	];

	// All current Indian trading dates and slots use Asia/Kolkata (UTC+05:30).
	public static DateTimeOffset InIndia(DateTimeOffset time) => time.ToOffset(TimeSpan.FromMinutes(330));
}

public sealed record DigestRow(string Name, decimal? Value, decimal? Percent,
	DateOnly? TradingDay = null, DateTimeOffset? Fetched = null, DateOnly? From = null, decimal? BaseClose = null)
{
	public string Price => Value?.ToString("N2") ?? "N/A";
	public string Change => Percent is decimal p ? $"{p:+0.00;-0.00;0.00}%" : "N/A";
	public int Direction => Math.Sign(Percent ?? 0);
	public bool HasDate => TradingDay.HasValue;
	public string Dates => From == null ? $"Close · {TradingDay:dd MMM yyyy}"
		: $"₹{BaseClose:N2} on {From:dd MMM yyyy} → {TradingDay:dd MMM yyyy}";
	public bool Historical => From.HasValue;
}

public sealed record DigestSection(string Title, IReadOnlyList<DigestRow> Rows, string Note,
	DateTimeOffset? Source = null, DateTimeOffset? Fetched = null, bool Incomplete = false)
{
	public bool HasNote => Note.Length > 0;
	public bool HasSource => Source.HasValue;
	public string SourceLabel => $"NSE · {Source:dd MMM yyyy, HH:mm:ss} IST";
}

public sealed record MarketDigest(Guid Id, DigestSchedule Schedule, DateOnly? SlotDate,
	DateTimeOffset Generated, string Summary, string Status, IReadOnlyList<DigestSection> Sections)
{
	public string Title => Schedule.Title;
	public string Time => $"{Generated:HH:mm:ss} IST";
	public string Stamp => $"{Generated:dd MMM yyyy · HH:mm:ss} IST";
	public IReadOnlyList<DigestRow> Highlights => Sections[0].Rows.Where(r => r.Percent.HasValue).Take(2).ToArray();
}
