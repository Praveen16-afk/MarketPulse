using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using MarketPulse.Services;

namespace MarketPulse;

[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
	internal static bool OpeningReminder { get; private set; }
	private Guid? digestId;

	protected override void OnCreate(Bundle? savedInstanceState)
	{
		if (savedInstanceState == null) ReadReminder(Intent);
		base.OnCreate(savedInstanceState);
	}

	protected override void OnNewIntent(Intent? intent)
	{
		base.OnNewIntent(intent);
		ReadReminder(intent);
	}

	private void ReadReminder(Intent? intent)
	{
		if (intent?.Action != MarketNotifications.OpenAction || intent.Flags.HasFlag(ActivityFlags.LaunchedFromHistory))
			return;
		OpeningReminder = true;
		digestId = Guid.TryParse(intent.GetStringExtra(MarketNotifications.DigestKey), out var id) ? id : null;
	}

	protected override void OnPostResume()
	{
		base.OnPostResume();
		var services = IPlatformApplication.Current!.Services;
		try { services.GetRequiredService<MarketNotifications>().Reconcile(); }
		catch (Exception ex) { Android.Util.Log.Warn("MarketPulse", $"Schedule check failed ({ex.GetType().Name})."); }
		if (!OpeningReminder || Shell.Current is not AppShell shell) return;
		OpeningReminder = false;
		var id = digestId;
		shell.Dispatcher.Dispatch(async () =>
		{
			try
			{
				await shell.GoToAsync("//Main/Updates");
				if (id != null && services.GetRequiredService<MarketDigestService>().GetHistory().Any(d => d.Id == id))
					await shell.GoToAsync(nameof(Views.DigestDetailsPage),
						new ShellNavigationQueryParameters { ["DigestId"] = id.Value });
			}
			catch (Exception ex) { Android.Util.Log.Warn("MarketPulse", $"Reminder navigation failed ({ex.GetType().Name})."); }
		});
	}
}
