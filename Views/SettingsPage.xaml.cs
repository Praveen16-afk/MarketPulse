using MarketPulse.Models;
using MarketPulse.Services;

namespace MarketPulse.Views;

public partial class SettingsPage : ContentPage
{
	private readonly MarketNotifications notifications;
	private readonly MarketCache cache;
	private readonly MarketDigestService digests;
	private bool syncing;
	private int statusVersion;
	private readonly IDispatcherTimer refreshStatus;

	public SettingsPage(MarketCache cache, MarketNotifications notifications, MarketDigestService digests)
	{
		InitializeComponent();
		this.notifications = notifications;
		this.cache = cache;
		this.digests = digests;
		refreshStatus = Dispatcher.CreateTimer();
		refreshStatus.IsRepeating = false;
		refreshStatus.Tick += (_, _) => UpdateStatus();
		Master.Toggled += (_, args) =>
		{
			if (!syncing) Apply(() => notifications.SetScheduling(args.Value));
		};
		Alerts.Toggled += ToggleNotifications;
		StopButton.Clicked += (_, _) => Apply(() =>
		{
			notifications.SetScheduling(false, stopAll: true);
			Message("Background tasks stopped. Your data is unchanged.");
		});
		SystemSettings.Clicked += (_, _) => Apply(MarketNotifications.OpenSettings);
		foreach (var slot in ReminderSchedule.Slots)
		{
			if (slot.Type == DigestType.Weekly)
				SlotRows.Add(new Label { Text = "Saturday", FontFamily = "OpenSansSemibold", Margin = new Thickness(0, 12, 0, 0) });
			var row = new Grid { ColumnDefinitions = new ColumnDefinitionCollection(
				new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)), ColumnSpacing = 8 };
			var label = $"{slot.Title} · {slot.Time:HH:mm}";
			var toggle = new Switch { IsToggled = notifications.Selected(slot), MinimumHeightRequest = 48 };
			SemanticProperties.SetDescription(toggle, label + " IST");
			toggle.Toggled += (_, args) => Apply(() => notifications.Select(slot, args.Value));
			row.Add(new Label { Text = label, VerticalOptions = LayoutOptions.Center, Style = (Style)Application.Current!.Resources["Caption"] });
			row.Add(toggle, 1);
			SlotRows.Add(row);
		}
		SendTest.Clicked += (_, _) => Apply(() => Message(notifications.SendTest()
			? "Test sent. Check your notifications." : "Check the daily channel in Android settings."));
		VersionLabel.Text = $"{AppInfo.Current.Name} · Version {AppInfo.Current.VersionString} ({AppInfo.Current.BuildString})";
		ClearButton.Clicked += async (_, _) => await ClearAsync(true);
		ClearHistory.Clicked += async (_, _) => await ClearAsync(false);
#if DEBUG
		var workerTest = new Button { Text = "Test worker in 20 seconds", Style = (Style)Application.Current!.Resources["SecondaryButton"] };
		workerTest.Clicked += (_, _) => Apply(() =>
		{
			Message(notifications.QueueTest() ? "Test queued. Android may delay delivery." : "Enable reminders first.");
		});
		SlotRows.Add(workerTest);
		var diagnostics = new Button { Text = "NSE MCP diagnostics", Style = workerTest.Style };
		diagnostics.Clicked += async (_, _) => await Shell.Current.GoToAsync(nameof(McpDiagnosticsPage));
		Sections.Add(diagnostics);
#endif
	}

	protected override void OnAppearing()
	{
		base.OnAppearing();
		MarkTheme();
		CacheStatus.IsVisible = false;
		UpdateStorage();
		if (Window != null) Window.Resumed += Refresh;
		Refresh(this, EventArgs.Empty);
	}

	protected override void OnDisappearing()
	{
		if (Window != null) Window.Resumed -= Refresh;
		statusVersion++;
		refreshStatus.Stop();
		base.OnDisappearing();
	}

	private void Refresh(object? sender, EventArgs e)
	{
		if (syncing) return;
		Apply(() =>
		{
			if (notifications.Enabled && !notifications.Allowed)
			{
				notifications.Enable(false);
				Message("Android has blocked notifications. Grant permission and enable notifications again.");
			}
		});
	}

	private async void ToggleNotifications(object? sender, ToggledEventArgs e)
	{
		if (syncing) return;
		syncing = true;
		Alerts.IsEnabled = Master.IsEnabled = StopButton.IsEnabled = false;
		try
		{
			if (e.Value && OperatingSystem.IsAndroidVersionAtLeast(33) && !notifications.Allowed)
				await Permissions.RequestAsync<Permissions.PostNotifications>();
			notifications.Enable(e.Value);
			if (e.Value && !notifications.Enabled)
				Message("Allow notifications in Android settings, then enable notifications again.");
			else Message(null);
		}
		catch (Exception) { Message("Couldn’t change reminders. Try again."); }
		finally
		{
			Alerts.IsEnabled = Master.IsEnabled = StopButton.IsEnabled = true;
			SyncControls();
		}
	}

	private void Apply(Action action)
	{
		Message(null);
		try { action(); }
		catch (Exception) { Message("Couldn’t update reminders. Check Android settings."); }
		SyncControls();
	}

	private void SyncControls()
	{
		syncing = true;
		Master.IsToggled = notifications.Scheduling;
		Alerts.IsToggled = SendTest.IsEnabled = notifications.Enabled && notifications.Allowed;
		Options.IsVisible = Master.IsToggled && Alerts.IsToggled;
		syncing = false;
		UpdateStatus();
	}

	private async void UpdateStatus()
	{
		refreshStatus.Stop();
		var version = ++statusVersion;
		try
		{
			var (text, next) = await notifications.StatusAsync();
			if (version != statusVersion) return;
			Status.Text = text;
			if (next > DateTimeOffset.UtcNow)
			{
				refreshStatus.Interval = next.Value - DateTimeOffset.UtcNow + TimeSpan.FromSeconds(2);
				refreshStatus.Start();
			}
		}
		catch (Exception)
		{
			if (version == statusVersion) Status.Text = "Unable to check scheduled jobs.";
		}
	}

	private void Message(string? text)
	{
		Notice.Text = text;
		Notice.IsVisible = text != null;
	}

	private void ChooseTheme(object? sender, EventArgs e)
	{
		if (sender is Button { CommandParameter: string name } && Application.Current is App app)
		{
			app.SetTheme(Enum.Parse<AppTheme>(name));
			MarkTheme();
		}
	}

	private void MarkTheme()
	{
		foreach (var button in Themes.Children.OfType<Button>())
		{
			var active = (string)button.CommandParameter == Application.Current!.UserAppTheme.ToString();
			button.Style = (Style)Resources[active ? "CurrentTheme" : "ThemeChoice"];
			SemanticProperties.SetDescription(button, active ? $"{button.Text} theme, selected" : $"{button.Text} theme");
		}
	}

	private void UpdateStorage()
	{
		var count = digests.GetHistory().Length;
		var entries = cache.Count;
		Storage.Text = $"In memory · {entries} cache {(entries == 1 ? "entry" : "entries")} · {count} {(count == 1 ? "digest" : "digests")}";
		ClearHistory.IsEnabled = count > 0;
	}

	private async Task ClearAsync(bool all)
	{
		var message = all ? "Remove cached prices, charts, search results and session digests?"
			: "Remove all digests from this session? Cached prices and charts will stay.";
		if (!await DisplayAlertAsync(all ? "Clear market cache?" : "Clear digest history?",
			message + " Your watchlist will stay.", "Clear", "Cancel")) return;
		if (all) cache.Clear();
		else digests.ClearHistory();
		UpdateStorage();
		CacheStatus.Text = all ? "Market cache cleared." : "Digest history cleared.";
		CacheStatus.IsVisible = true;
	}
}
