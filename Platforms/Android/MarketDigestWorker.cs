using Android.Content;
using Android.Runtime;
using AndroidX.Work;
using MarketPulse.Models;

namespace MarketPulse;

// WorkManager recreates this Java class by name, including after process death and upgrades.
[Register("com/marketpulse/app/MarketDigestWorker")]
public sealed class MarketDigestWorker(Context context, WorkerParameters parameters) : Worker(context, parameters)
{
	public override Result DoWork()
	{
		try
		{
			var notifications = IPlatformApplication.Current!.Services.GetRequiredService<MarketNotifications>();
			if (!IsStopped && notifications.Scheduling && notifications.Enabled)
				notifications.Run((DigestType)InputData.GetInt("type", -1), InputData.GetLong("due", 0),
					InputData.GetString("generation"), () => IsStopped);
			return Result.InvokeSuccess();
		}
		catch (Exception ex)
		{
			Android.Util.Log.Warn("MarketPulse", $"Reminder attempt {RunAttemptCount + 1} failed ({ex.GetType().Name}).");
			return !IsStopped && MarketNotifications.CanSchedule && RunAttemptCount < 2
				? Result.InvokeRetry() : Result.InvokeFailure();
		}
	}
}
