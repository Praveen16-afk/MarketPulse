using MarketPulse.Models;
using MarketPulse.Services;

namespace MarketPulse.Views;

public partial class DigestDetailsPage : ContentPage, IQueryAttributable
{
	private readonly MarketDigestService service;
	private Guid id;

	public DigestDetailsPage(MarketDigestService service)
	{
		InitializeComponent();
		this.service = service;
	}

	public void ApplyQueryAttributes(IDictionary<string, object> query)
	{
		if (query.TryGetValue("DigestId", out var value) && value is Guid key)
			id = key;
	}

	protected override void OnAppearing()
	{
		base.OnAppearing();
		BindingContext = service.GetHistory().FirstOrDefault(d => d.Id == id);
		ContentStack.IsVisible = BindingContext != null;
		Missing.IsVisible = BindingContext == null;
	}

	private async void DeleteDigest(object? sender, EventArgs e)
	{
		if (BindingContext is MarketDigest digest &&
			await DisplayAlertAsync("Delete digest?", $"Remove {digest.Title} from this session?", "Delete", "Cancel"))
		{
			service.Delete(digest.Id);
			await Shell.Current.GoToAsync("..");
		}
	}
}
