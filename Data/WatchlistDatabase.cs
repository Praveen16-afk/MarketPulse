using MarketPulse.Models;
using SQLite;

namespace MarketPulse.Data;

public sealed class WatchlistDatabase
{
	private readonly SemaphoreSlim gate = new(1, 1);
	private SQLiteAsyncConnection? connection;

	// Serialize initialization and edits so a returning page sees any just-saved change.
	private async Task<T> RunAsync<T>(Func<SQLiteAsyncConnection, Task<T>> operation)
	{
		await gate.WaitAsync();
		try
		{
			if (connection == null)
			{
				var db = new SQLiteAsyncConnection(Path.Combine(FileSystem.AppDataDirectory, "watchlist.db3"));
				await db.CreateTableAsync<WatchlistItem>();
				connection = db;
			}
			return await operation(connection);
		}
		finally
		{
			gate.Release();
		}
	}

	public Task<List<WatchlistItem>> GetAllAsync() =>
		RunAsync(db => db.Table<WatchlistItem>().OrderByDescending(item => item.AddedUtc).ToListAsync());

	public async Task<HashSet<string>> GetSavedSymbolsAsync()
	{
		// Optional row badges must never block market data or stock search.
		try
		{
			return (await GetAllAsync()).Select(item => item.Symbol).ToHashSet(StringComparer.OrdinalIgnoreCase);
		}
		catch (Exception)
		{
			return [];
		}
	}

	public Task<WatchlistItem?> FindAsync(string symbol) =>
		RunAsync<WatchlistItem?>(async db => await db.FindAsync<WatchlistItem>(Key(symbol)));

	public Task SaveAsync(string symbol, string? companyName) => RunAsync(async db =>
	{
		var key = Key(symbol);
		var item = await db.FindAsync<WatchlistItem>(key);
		if (item == null)
			return await db.InsertAsync(new WatchlistItem
			{
				Symbol = key, CompanyName = companyName, AddedUtc = DateTime.UtcNow
			});
		if (string.IsNullOrWhiteSpace(companyName) || companyName == item.CompanyName)
			return 0;
		item.CompanyName = companyName;
		return await db.UpdateAsync(item);
	});

	public Task RemoveAsync(string symbol) => RunAsync(db => db.DeleteAsync<WatchlistItem>(Key(symbol)));

	private static string Key(string symbol)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(symbol);
		return symbol.Trim().ToUpperInvariant();
	}
}
