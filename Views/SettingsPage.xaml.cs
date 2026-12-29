using MarketPulse.Models;
using MarketPulse.Services;

namespace MarketPulse.Views;

public partial class SettingsPage : ContentPage
{
	private readonly MarketNotifications notifications;
	private bool syncing;

	public SettingsPage(MarketCache cache, MarketNotifications notifications)
	{
		InitializeComponent();
		this.notifications = notifications;
		Master.Toggled += ToggleAll;
		SystemSettings.Clicked += (_, _) => AppInfo.ShowSettingsUI();
		foreach (var slot in ReminderSchedule.Slots)
		{
			if (slot.Type == DigestType.Weekly)
				SlotRows.Add(new Label { Text = "Saturday", FontFamily = "OpenSansSemibold", Margin = new Thickness(0, 12, 0, 0) });
			var row = new Grid { ColumnDefinitions = new ColumnDefinitionCollection(
				new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)), ColumnSpacing = 8 };
			var label = $"{slot.Title} · {slot.Time:HH:mm}";
			var toggle = new Switch { IsToggled = notifications.Selected(slot), MinimumHeightRequest = 48 };
			toggle.SetAppThemeColor(Switch.OnColorProperty, (Color)Application.Current!.Resources["AccentLight"],
				(Color)Application.Current.Resources["AccentDark"]);
			SemanticProperties.SetDescription(toggle, label + " IST");
			toggle.Toggled += (_, args) => Apply(() => notifications.Select(slot, args.Value));
			row.Add(new Label { Text = label, VerticalOptions = LayoutOptions.Center, Style = (Style)Application.Current.Resources["Caption"] });
			row.Add(toggle, 1);
			SlotRows.Add(row);
		}
		SendTest.Clicked += (_, _) => Apply(() => Message(notifications.SendTest()
			? "Test sent. Check your notifications." : "Check the daily notification channel in Android settings.", true));
		VersionLabel.Text = $"Version {AppInfo.Current.VersionString}";
		ClearButton.Clicked += (_, _) =>
		{
			cache.Clear();
			CacheStatus.Text = "Market cache cleared. Your watchlist is unchanged.";
			CacheStatus.IsVisible = true;
		};
#if DEBUG
		WorkerTest.IsVisible = true;
		WorkerTest.Clicked += (_, _) => Apply(() =>
		{
			notifications.QueueTest();
			Message("Test queued. Android may delay delivery.");
		});
		DiagnosticsButton.IsVisible = true;
		DiagnosticsButton.Clicked += async (_, _) => await Shell.Current.GoToAsync(nameof(McpDiagnosticsPage));
#endif
	}

	protected override void OnAppearing()
	{
		base.OnAppearing();
		if (Window != null) Window.Resumed += Refresh;
		Refresh(this, EventArgs.Empty);
	}

	protected override void OnDisappearing()
	{
		if (Window != null) Window.Resumed -= Refresh;
		base.OnDisappearing();
	}

	private void Refresh(object? sender, EventArgs e)
	{
		if (syncing) return;
		syncing = true;
		try
		{
			var blocked = notifications.Enabled && !notifications.Allowed;
			if (blocked) notifications.Enable(false);
			Options.IsVisible = Master.IsToggled = notifications.Enabled;
			if (blocked) Message("Notifications are blocked by Android. Allow them and enable reminders again.", true);
			else if (notifications.Allowed) Message(null);
		}
		finally { syncing = false; }
	}

	private async void ToggleAll(object? sender, ToggledEventArgs e)
	{
		if (syncing) return;
		syncing = true;
		Master.IsEnabled = false;
		try
		{
			if (e.Value && OperatingSystem.IsAndroidVersionAtLeast(33) && !notifications.Allowed)
				await Permissions.RequestAsync<Permissions.PostNotifications>();
			notifications.Enable(e.Value);
			if (e.Value && !notifications.Enabled)
				Message("Allow notifications in Android settings, then enable reminders again.", true);
			else Message(null);
		}
		catch (Exception) { Message("Couldn’t change reminders. Try again.", true); }
		finally
		{
			Options.IsVisible = Master.IsToggled = notifications.Enabled;
			Master.IsEnabled = true;
			syncing = false;
		}
	}

	private void Apply(Action action)
	{
		try { action(); }
		catch (Exception) { Message("Couldn’t update reminders. Check Android settings.", true); }
	}

	private void Message(string? text, bool settings = false)
	{
		Notice.Text = text;
		Notice.IsVisible = text != null;
		SystemSettings.IsVisible = settings;
	}
}
