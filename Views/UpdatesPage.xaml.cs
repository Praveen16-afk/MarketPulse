using MarketPulse.Models;
using MarketPulse.ViewModels;

namespace MarketPulse.Views;

public partial class UpdatesPage : ContentPage
{
	private readonly UpdatesViewModel viewModel;
	private bool opening;

	public UpdatesPage(UpdatesViewModel viewModel)
	{
		InitializeComponent();
		this.viewModel = viewModel;
		BindingContext = viewModel;
	}

	protected override void OnAppearing()
	{
		base.OnAppearing();
		if (Window != null) Window.Stopped += OnStopped;
		viewModel.Reload();
	}

	protected override void OnDisappearing()
	{
		if (Window != null) Window.Stopped -= OnStopped;
		viewModel.Cancel();
		base.OnDisappearing();
	}

	private void OnStopped(object? sender, EventArgs args) => viewModel.Cancel();

	private async void OpenDigest(object? sender, EventArgs args)
	{
		if (opening || sender is not Button { CommandParameter: MarketDigest digest }) return;
		opening = true;
		try
		{
			await Shell.Current.GoToAsync(nameof(DigestDetailsPage),
				new ShellNavigationQueryParameters { ["DigestId"] = digest.Id });
		}
		finally { opening = false; }
	}
}
