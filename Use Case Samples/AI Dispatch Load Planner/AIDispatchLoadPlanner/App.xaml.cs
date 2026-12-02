using AIDispatchLoadPlanner.Views;

namespace AIDispatchLoadPlanner;

public partial class App : Application
{
    private readonly AppHostPage _host;

    public App(AppHostPage host)
    {
        InitializeComponent();
        _host = host;
    }

    protected override Window CreateWindow(IActivationState? activationState) => new(_host) { Title = "AI Dispatch Load Planner" };
}
