using CommunityToolkit.Mvvm.ComponentModel;

namespace AIDispatchLoadPlanner.ViewModels;

/// <summary>
/// Phase 3 demonstration content: proves one ViewModel renders as a centered dialog on desktop and a
/// bottom sheet on mobile. Real supporting screens (Package Details, Shipment Details, ...) replace it in Phase 4+.
/// </summary>
public sealed partial class ModalPreviewViewModel : ObservableObject
{
    [ObservableProperty]
    private string _note = "";

    public string Heading => "One ViewModel, two containers";
    public string Body => "On desktop this opens in a centered dialog. On mobile it opens as a bottom sheet. " +
                          "Resizing the window while it is open keeps what you typed.";
}
