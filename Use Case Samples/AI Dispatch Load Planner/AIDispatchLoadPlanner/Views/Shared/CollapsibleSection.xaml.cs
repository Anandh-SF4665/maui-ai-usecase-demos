namespace AIDispatchLoadPlanner.Views.Shared;

/// <summary>Header plus body that expands on tap. State is view-only; it carries no business logic.</summary>
[ContentProperty(nameof(Body))]
public partial class CollapsibleSection : ContentView
{
    public static readonly BindableProperty TitleProperty =
        BindableProperty.Create(nameof(Title), typeof(string), typeof(CollapsibleSection), "",
            propertyChanged: (b, _, _) => ((CollapsibleSection)b).Render());

    public static readonly BindableProperty IsExpandedProperty =
        BindableProperty.Create(nameof(IsExpanded), typeof(bool), typeof(CollapsibleSection), false,
            propertyChanged: (b, _, _) => ((CollapsibleSection)b).Render());

    public static readonly BindableProperty ShowHeaderProperty =
        BindableProperty.Create(nameof(ShowHeader), typeof(bool), typeof(CollapsibleSection), true,
            propertyChanged: (b, _, _) => ((CollapsibleSection)b).Render());

    public static readonly BindableProperty BodyProperty =
        BindableProperty.Create(nameof(Body), typeof(View), typeof(CollapsibleSection), null,
            propertyChanged: (b, _, n) => ((CollapsibleSection)b).BodyHost.Content = n as View);

    public CollapsibleSection()
    {
        InitializeComponent();
        Render();
    }

    public string Title { get => (string)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    /// <summary>False keeps the body always visible without a header (used where space allows).</summary>
    public bool ShowHeader { get => (bool)GetValue(ShowHeaderProperty); set => SetValue(ShowHeaderProperty, value); }
    public bool IsExpanded { get => (bool)GetValue(IsExpandedProperty); set => SetValue(IsExpandedProperty, value); }
    public View? Body { get => (View?)GetValue(BodyProperty); set => SetValue(BodyProperty, value); }

    private void OnToggle(object? sender, EventArgs e) => IsExpanded = !IsExpanded;

    private void Render()
    {
        // Chevron glyph (expand_more / chevron_right) written out with the title so the state is never colour-only.
        HeaderButton.Text = $"{(IsExpanded ? "\u25BE" : "\u25B8")}  {Title}";
        HeaderButton.HorizontalOptions = LayoutOptions.Fill;
        HeaderButton.IsVisible = ShowHeader;
        BodyHost.IsVisible = !ShowHeader || IsExpanded;
        SemanticProperties.SetDescription(HeaderButton, $"{Title}, {(IsExpanded ? "expanded" : "collapsed")}");
    }
}
