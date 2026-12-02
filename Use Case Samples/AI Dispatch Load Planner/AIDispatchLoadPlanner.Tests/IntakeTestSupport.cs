using AIDispatchLoadPlanner.Models;
using AIDispatchLoadPlanner.Services;
using AIDispatchLoadPlanner.Services.Ai;
using AIDispatchLoadPlanner.ViewModels.Intake;

namespace AIDispatchLoadPlanner.Tests;

/// <summary>Holds a client call open until released or cancelled, to observe the "generating" state.</summary>
internal sealed class GatedChatClient : IChatCompletionClient
{
    private readonly TaskCompletionSource<AiResult<string>> _gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public void Release(AiResult<string> result) => _gate.TrySetResult(result);

    public async Task<AiResult<string>> CompleteJsonAsync(string systemPrompt, string userPrompt, CancellationToken cancellationToken)
    {
        Started.TrySetResult();
        try { return await _gate.Task.WaitAsync(cancellationToken); }
        catch (OperationCanceledException) { return AiResult<string>.Fail(AiFailureKind.Cancelled, "Cancelled."); }
    }
}

internal sealed class IntakeFixture
{
    public SeedData Seed { get; } = TestData.Seed();
    public DispatchSessionService Session { get; }
    public NavigationService Navigation { get; }
    public ModalService Modal { get; }
    public LayoutService Layout { get; } = new();
    public InMemorySecretStore Store { get; } = new();
    public AiConfigurationService Config { get; }
    public EligibilityValidationService Eligibility { get; } = new();
    public PackageIntakeViewModel Vm { get; private set; } = null!;
    public IChatCompletionClient Client { get; }

    public IntakeFixture(IChatCompletionClient? client = null, bool configured = true)
    {
        Session = TestData.NewSession();
        Navigation = new NavigationService(Session);
        Modal = new ModalService(Layout);
        Config = new AiConfigurationService(Store);
        Client = client ?? new FakeChatCompletionClient();
        if (configured)
        {
            Store.Values[AiConfigurationService.EndpointKey] = "https://example.test/openai/v1";
            Store.Values[AiConfigurationService.ApiKeyKey] = "test-key";
            Store.Values[AiConfigurationService.DeploymentKey] = "dep";
        }
        Vm = new PackageIntakeViewModel(Session, Navigation, new DispatchPlanningService(Client), Config, Eligibility, Modal, Layout);
    }

    public FakeChatCompletionClient Fake => (FakeChatCompletionClient)Client;

    public string ValidResponse() => AiTestData.ResponseJson(AiTestData.Typical(Seed));
    public PackageEditorViewModel PackageEditor(string? id) =>
        new(Session, Modal, Eligibility, id is null ? null : Session.Session.Packages.Single(p => p.Id == id));
    public VehicleEditorViewModel VehicleEditor(string? id) =>
        new(Session, Modal, id is null ? null : Session.Session.Vehicles.Single(v => v.Id == id));

    /// <summary>Shows an editor in the modal host so closing it can be observed.</summary>
    public Task<ModalResult> Show(object content) => Modal.ShowAsync(new ModalRequest { Title = "t", Content = content });
}
