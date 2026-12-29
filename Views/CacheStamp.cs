namespace MarketPulse.Views;

// A one-shot UI update changes only the text. Expiry never triggers a data request.
public sealed class CacheStamp : Label
{
	public static readonly BindableProperty FetchedProperty = BindableProperty.Create(
		nameof(Fetched), typeof(DateTimeOffset?), typeof(CacheStamp), null,
		propertyChanged: (view, _, _) => ((CacheStamp)view).UpdateStamp());

	private IDispatcherTimer? expiry;
	private Window? host;
	public DateTimeOffset? Fetched
	{
		get => (DateTimeOffset?)GetValue(FetchedProperty);
		set => SetValue(FetchedProperty, value);
	}
	public static readonly BindableProperty HistoricalProperty = BindableProperty.Create(
		nameof(Historical), typeof(bool), typeof(CacheStamp), false,
		propertyChanged: (view, _, _) => ((CacheStamp)view).UpdateStamp());
	public bool Historical
	{
		get => (bool)GetValue(HistoricalProperty);
		set => SetValue(HistoricalProperty, value);
	}

	public CacheStamp()
	{
		Loaded += (_, _) =>
		{
			host = Window;
			if (host != null)
				host.Resumed += OnResume;
			UpdateStamp();
		};
		Unloaded += (_, _) =>
		{
			expiry?.Stop();
			if (host != null)
				host.Resumed -= OnResume;
			host = null;
		};
	}

	private void OnResume(object? sender, EventArgs e) => UpdateStamp();

	private void UpdateStamp()
	{
		expiry?.Stop();
		IsVisible = Fetched.HasValue;
		if (Fetched is not DateTimeOffset fetched)
			return;

		var remaining = fetched + (Historical ? TimeSpan.FromHours(24) : TimeSpan.FromMinutes(5)) - DateTimeOffset.UtcNow;
		var stale = remaining <= TimeSpan.Zero;
		var time = fetched.ToOffset(TimeSpan.FromMinutes(330));
		Text = $"{(stale ? "Stale" : "Cached")} · Fetched {time:dd MMM yyyy, HH:mm:ss} IST";
		if (stale || !IsLoaded)
			return;
		if (expiry == null)
		{
			expiry = Dispatcher.CreateTimer();
			expiry.IsRepeating = false;
			expiry.Tick += (_, _) => UpdateStamp();
		}
		expiry.Interval = remaining + TimeSpan.FromMilliseconds(100);
		expiry.Start();
	}
}
