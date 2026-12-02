using AIDispatchLoadPlanner.Views;

namespace AIDispatchLoadPlanner;

public partial class App : Application
{
    private readonly IServiceProvider _services;

    // The page is not injected here on purpose. Resolving it as a constructor parameter would build every view
    // before InitializeComponent() has loaded Colors.xaml and Styles.xaml, and each StaticResource lookup would fail.
    public App(IServiceProvider services)
    {
        InitializeComponent();
        _services = services;
    }

    protected override Window CreateWindow(IActivationState? activationState) =>
        new(_services.GetRequiredService<AppHostPage>()) { Title = "AI Dispatch Load Planner" };
}
