using Android.App;
using Android.Content;
using AndroidX.Core.App;
using AndroidX.Work;
using Java.Util.Concurrent;
using MarketPulse.Models;
using MarketPulse.Services;
using Application = Android.App.Application;

namespace MarketPulse;

public sealed class MarketNotifications(MarketDigestService digests)
{
	internal const string OpenAction = "com.marketpulse.app.OPEN_REMINDER";
	internal const string DigestKey = "digest-id";
	private const string Daily = "market-daily", Evening = "market-evening", Weekly = "market-weekly";
	private const string Prefix = "market-reminder-";
	private const string EnabledKey = Prefix + "enabled";
	private const int ReminderId = 510, TestId = 511;
	private readonly object gate = new();
	private static Context Context => Application.Context;
	private static NotificationManager Manager => (NotificationManager)Context.GetSystemService(Context.NotificationService)!;
	private static WorkManager Work => WorkManager.GetInstance(Context);

	public bool Enabled => Preferences.Default.Get(EnabledKey, false);
	public bool Allowed => (!OperatingSystem.IsAndroidVersionAtLeast(33) ||
		Context.CheckSelfPermission(Android.Manifest.Permission.PostNotifications) == Android.Content.PM.Permission.Granted)
		&& NotificationManagerCompat.From(Context)?.AreNotificationsEnabled() == true;
	public bool Selected(DigestSchedule slot) => Preferences.Default.Get(Prefix + slot.Type, true);

	private static void Channels()
	{
		if (!OperatingSystem.IsAndroidVersionAtLeast(26)) return;
		Manager.CreateNotificationChannels([
			new NotificationChannel(Daily, "Daily market updates", NotificationImportance.Default),
			new NotificationChannel(Evening, "End-of-day summaries", NotificationImportance.Default),
			new NotificationChannel(Weekly, "Weekly recaps", NotificationImportance.Default)
		]);
	}

	public void Enable(bool enable)
	{
		lock (gate)
		{
			Preferences.Default.Set(EnabledKey, enable && Allowed);
			if (!Enabled)
			{
				Work.CancelAllWorkByTag(Prefix);
				Manager.Cancel(ReminderId);
				Manager.Cancel(TestId);
				return;
			}
			Reconcile();
		}
	}

	public void Reconcile()
	{
		lock (gate)
		{
			if (!Enabled) return;
			if (!Allowed) { Enable(false); return; }
			Channels();
			foreach (var slot in ReminderSchedule.Slots.Where(Selected))
				Queue(slot, ReminderSchedule.Next(slot, DateTimeOffset.UtcNow));
		}
	}

	public void Select(DigestSchedule slot, bool selected)
	{
		lock (gate)
		{
			Preferences.Default.Set(Prefix + slot.Type, selected);
			if (!selected)
				Work.CancelAllWorkByTag(Prefix + slot.Type);
			else if (Enabled && Allowed)
				Queue(slot, ReminderSchedule.Next(slot, DateTimeOffset.UtcNow));
		}
	}

	[System.Diagnostics.CodeAnalysis.DynamicDependency(System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicConstructors, typeof(MarketDigestWorker))]
	private static IOperation Queue(DigestSchedule? slot, DateTimeOffset due)
	{
		var key = Prefix + (slot?.Type.ToString() ?? "debug");
		var millis = due.ToUnixTimeMilliseconds();
		var input = new AndroidX.Work.Data.Builder();
		input.PutLong("due", millis);
		input.PutInt("type", (int)(slot?.Type ?? DigestType.Manual));
		var builder = new OneTimeWorkRequest.Builder(Java.Lang.Class.FromType(typeof(MarketDigestWorker)));
		builder.AddTag(Prefix);
		builder.AddTag(key);
		builder.SetInputData(input.Build());
		builder.SetInitialDelay(Math.Max(0, millis - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()), TimeUnit.Milliseconds!);
		builder.SetBackoffCriteria(BackoffPolicy.Exponential!, 30, TimeUnit.Seconds!);
		// The successor has its own name. KEEP on the running request's name would discard it.
		return Work.EnqueueUniqueWork(slot == null ? key : $"{key}-{millis}", ExistingWorkPolicy.Keep!,
			(OneTimeWorkRequest)builder.Build());
	}

#if DEBUG
	public void QueueTest()
	{
		lock (gate)
			if (Enabled && Allowed) Queue(null, DateTimeOffset.UtcNow.AddSeconds(20));
	}
#endif

	internal void Run(DigestType type, long scheduled)
	{
		var due = DateTimeOffset.FromUnixTimeMilliseconds(scheduled);
		var slot = ReminderSchedule.Slots.FirstOrDefault(s => s.Type == type);
		IOperation? next = null;
		lock (gate)
		{
			if (!Enabled) return;
			if (!Allowed) { Enable(false); return; }
			if (slot != null)
			{
				if (!Selected(slot)) return;
				var now = DateTimeOffset.UtcNow;
				next = Queue(slot, ReminderSchedule.Next(slot, now > due ? now : due));
			}
#if DEBUG
			else if (type != DigestType.Manual) return;
#else
			else return;
#endif
		}

		// Only the worker thread waits for WorkManager to persist the next request.
		next?.Result.Get(10, TimeUnit.Seconds!);
		lock (gate)
		{
			if (!Enabled || !Allowed) return;
			var now = DateTimeOffset.UtcNow;
			if (slot != null && (!Selected(slot) || !ReminderSchedule.Relevant(slot, due, now))) return;
			if (slot == null && now - due > TimeSpan.FromMinutes(5)) return;
			var lastKey = Prefix + (slot == null ? "last-test" : "last-slot");
			if (Preferences.Default.Get(lastKey, 0L) >= scheduled) return;
			if (Post(slot))
				Preferences.Default.Set(lastKey, scheduled);
		}
	}

	public bool SendTest() => Enabled && Allowed && Post(null);

	private bool Post(DigestSchedule? slot)
	{
		Channels();
		var channel = slot?.Type switch
		{
			DigestType.EndOfDay => Evening,
			DigestType.Weekly => Weekly,
			_ => Daily
		};
		if (OperatingSystem.IsAndroidVersionAtLeast(26) &&
			Manager.GetNotificationChannel(channel)?.Importance == NotificationImportance.None) return false;

		// Never call GenerateAsync here. Even a cache-first request may contact NSE.
		var today = DigestSchedule.InIndia(DateTimeOffset.UtcNow).Date;
		var saved = digests.GetHistory().FirstOrDefault(d => slot == null ||
			(d.Generated.Date == today && (d.Schedule.Type == slot.Type ||
				(slot.Type != DigestType.Weekly && d.Schedule.Type == DigestType.Manual))));
		var id = slot == null ? TestId : ReminderId;
		var intent = new Intent(Context, typeof(MainActivity));
		intent.SetAction(OpenAction);
		intent.SetFlags(ActivityFlags.SingleTop | ActivityFlags.ClearTop);
		if (saved != null) intent.PutExtra(DigestKey, saved.Id.ToString());
		var flags = PendingIntentFlags.UpdateCurrent;
		if (OperatingSystem.IsAndroidVersionAtLeast(23)) flags |= PendingIntentFlags.Immutable;
		var tap = PendingIntent.GetActivity(Context, id, intent, flags);
		var title = slot == null ? "MarketPulse test reminder" : $"{slot.Title} reminder · {slot.Time:HH:mm} IST";
		var body = saved != null ? $"Review your saved {saved.Title.ToLowerInvariant()} from {saved.Stamp}. No new data fetched."
			: slot?.Type == DigestType.Weekly ? "Open Updates and select Weekly recap to compare your watchlist’s closing prices."
			: "Open Updates to generate a digest of indices, movers and your watchlist. No new data fetched.";
		var builder = new NotificationCompat.Builder(Context, channel);
		builder.SetSmallIcon(Resource.Drawable.ic_market_reminder);
		builder.SetContentTitle(title);
		builder.SetContentText(body);
		builder.SetStyle(new NotificationCompat.BigTextStyle().BigText(body));
		builder.SetContentIntent(tap);
		builder.SetAutoCancel(true);
		builder.SetTimeoutAfter((long)TimeSpan.FromMinutes(45).TotalMilliseconds);
		Manager.Notify(id, builder.Build());
		return true;
	}
}
