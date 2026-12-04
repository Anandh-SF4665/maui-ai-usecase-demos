using AIDispatchLoadPlanner.Helpers;
using AIDispatchLoadPlanner.Services;
using AIDispatchLoadPlanner.ViewModels;
using AIDispatchLoadPlanner.Views.Approved;
using AIDispatchLoadPlanner.Views.Intake;
using AIDispatchLoadPlanner.Views.Review;
using Syncfusion.Maui.BottomSheet;

namespace AIDispatchLoadPlanner.Views;

/// <summary>Shell for the three workflow pages. Code-behind is view plumbing only.</summary>
public partial class AppHostPage : ContentPage
{
    private readonly AppHostViewModel _viewModel;
    private readonly AiEnvironmentImporter _environmentImporter;

    public AppHostPage(
     AppHostViewModel viewModel,
     PackageIntakeView intake,
     DispatchPlanReviewView review,
     ApprovedDispatchPlanView approved,
     AiEnvironmentImporter environmentImporter)
    {
        InitializeComponent();

        BindingContext = _viewModel = viewModel;
        _environmentImporter = environmentImporter;

        IntakeHost.Content = intake;
        ReviewHost.Content = review;
        ApprovedHost.Content = approved;
    }

    private async void OnLoaded(object? sender, EventArgs e)
    {
        await _environmentImporter.ImportAsync();
        await _viewModel.InitializeAsync();
    }

    private void OnSizeChanged(object? sender, EventArgs e) => _viewModel.UpdateWidth(Width);

    private void OnDialogClosed(object? sender, EventArgs e) => _viewModel.OnContainerClosed(ModalPresentation.Dialog);

    private void OnSheetStateChanged(object? sender, StateChangedEventArgs e)
    {
        if (Sheet.State == BottomSheetState.Hidden) _viewModel.OnContainerClosed(ModalPresentation.BottomSheet);
    }
}
