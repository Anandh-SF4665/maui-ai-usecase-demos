using AIDispatchLoadPlanner.Helpers;
using AIDispatchLoadPlanner.Services;
using AIDispatchLoadPlanner.Services.Ai;
using AIDispatchLoadPlanner.ViewModels;
using AIDispatchLoadPlanner.Views;
using Microsoft.Extensions.Logging;
using Syncfusion.Maui.Core.Hosting;

namespace AIDispatchLoadPlanner;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        SyncfusionLicense.Register();

        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .ConfigureSyncfusionCore()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
                fonts.AddFont("MaterialIcons-Regular.ttf", "MaterialIcons");
            });

        // Pure services: one in-memory session for the whole app.
        builder.Services.AddSingleton<EligibilityValidationService>();
        builder.Services.AddSingleton<CapacityCalculationService>();
        builder.Services.AddSingleton<TimingCalculationService>();
        builder.Services.AddSingleton<PlanValidationService>();
        builder.Services.AddSingleton<IDispatchDataService, DispatchDataService>();
        builder.Services.AddSingleton<DispatchSessionService>();
        builder.Services.AddSingleton<LayoutService>();
        builder.Services.AddSingleton<NavigationService>();
        builder.Services.AddSingleton<ModalService>();

        // AI: credentials live in SecureStorage only; the client is the single HTTP surface.
        builder.Services.AddSingleton<ISecretStore, MauiSecretStore>();
        builder.Services.AddSingleton<ISeedSource, MauiSeedSource>();
        builder.Services.AddSingleton<AiConfigurationService>();
        builder.Services.AddSingleton<HttpClient>();
        builder.Services.AddSingleton<IChatCompletionClient, AzureOpenAIChatClient>();
        builder.Services.AddSingleton<DispatchPlanningService>();

        builder.Services.AddSingleton<AppHostViewModel>();
        builder.Services.AddSingleton<AppHostPage>();

        ModalViewFactory.Register<ModalPreviewViewModel, ModalPreviewView>();

#if DEBUG
        builder.Logging.AddDebug();
#endif
        return builder.Build();
    }
}
