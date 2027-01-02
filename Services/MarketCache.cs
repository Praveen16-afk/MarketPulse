namespace MarketPulse.Services;

public sealed record Cached<T>(T Value, DateTimeOffset Fetched) where T : class;

// One process only. No market response is serialized to the watchlist database.
public sealed class MarketCache
{
	private readonly Dictionary<(Type Kind, string Key), (object Entry, long Order)> entries = [];
	private readonly WeakEventManager events = new();
	private long order;
	private int generation;

	public int Generation => Volatile.Read(ref generation);
	public int Count { get { lock (entries) return entries.Count; } }
	public event EventHandler Cleared
	{
		add => events.AddEventHandler(value);
		remove => events.RemoveEventHandler(value);
	}

	public Cached<T>? Get<T>(string key) where T : class
	{
		lock (entries)
			return entries.GetValueOrDefault((typeof(T), key)).Entry as Cached<T>;
	}

	public Cached<T> Put<T>(string key, T value, int expectedGeneration, int limit,
		DateTimeOffset? fetched = null) where T : class
	{
		lock (entries)
		{
			if (expectedGeneration != generation)
				throw new OperationCanceledException("Market cache cleared.");
			var item = new Cached<T>(value, fetched ?? DateTimeOffset.UtcNow);
			entries[(typeof(T), key)] = (item, ++order);
			var group = entries.Where(pair => pair.Key.Kind == typeof(T));
			if (group.Count() > limit)
				entries.Remove(group.MinBy(pair => pair.Value.Order).Key);
			return item;
		}
	}

	public void Clear()
	{
		lock (entries)
		{
			Interlocked.Increment(ref generation);
			entries.Clear();
		}
		events.HandleEvent(this, EventArgs.Empty, nameof(Cleared));
	}
}
