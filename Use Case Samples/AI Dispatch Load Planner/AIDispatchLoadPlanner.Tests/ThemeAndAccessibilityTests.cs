using System.Globalization;
using System.Text.RegularExpressions;
using AIDispatchLoadPlanner.Models;
using AIDispatchLoadPlanner.Services.Presentation;

namespace AIDispatchLoadPlanner.Tests;

/// <summary>
/// Static checks over the theme: every token exists in both themes, every key the code or XAML uses is defined,
/// and text and icon colour pairs meet WCAG contrast. This cannot replace looking at the real screens.
/// </summary>
public class ThemeAndAccessibilityTests
{
    private static readonly string AppDir = FindAppDir();
    private static readonly Dictionary<string, (double R, double G, double B)> Tokens = LoadTokens();

    private static string FindAppDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "AIDispatchLoadPlanner", "AIDispatchLoadPlanner.csproj");
            if (File.Exists(candidate)) return Path.GetDirectoryName(candidate)!;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not find the app project from " + AppContext.BaseDirectory);
    }

    private static Dictionary<string, (double R, double G, double B)> LoadTokens()
    {
        var xaml = File.ReadAllText(Path.Combine(AppDir, "Resources", "Styles", "Colors.xaml"));
        var map = new Dictionary<string, (double, double, double)>();
        foreach (Match m in Regex.Matches(xaml, @"<Color x:Key=""(\w+)"">#([0-9A-Fa-f]{6})</Color>"))
        {
            var hex = m.Groups[2].Value;
            map[m.Groups[1].Value] = (
                int.Parse(hex[..2], NumberStyles.HexNumber) / 255d,
                int.Parse(hex[2..4], NumberStyles.HexNumber) / 255d,
                int.Parse(hex[4..], NumberStyles.HexNumber) / 255d);
        }
        return map;
    }

    private static double Channel(double c) => c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);

    private static double Luminance((double R, double G, double B) c) =>
        0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);

    private static double Contrast(string foreground, string background, string theme)
    {
        var a = Luminance(Tokens[foreground + theme]);
        var b = Luminance(Tokens[background + theme]);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    private static IEnumerable<string> TokenNames() =>
        Tokens.Keys.Where(k => k.EndsWith("Light", StringComparison.Ordinal)).Select(k => k[..^5]);

    public static IEnumerable<object[]> Themes() => new[] { new object[] { "Light" }, new object[] { "Dark" } };

    [Fact]
    public void EveryToken_HasALightAndADarkValue()
    {
        Assert.NotEmpty(Tokens);
        foreach (var name in TokenNames()) Assert.True(Tokens.ContainsKey(name + "Dark"), $"{name} has no Dark value.");
        foreach (var key in Tokens.Keys.Where(k => k.EndsWith("Dark", StringComparison.Ordinal)))
            Assert.True(Tokens.ContainsKey(key[..^4] + "Light"), $"{key[..^4]} has no Light value.");
    }

    [Fact]
    public void EveryKeyUsedByXamlAndStyles_IsDefined()
    {
        var files = Directory.GetFiles(AppDir, "*.xaml", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") &&
                        !f.Contains($"{Path.DirectorySeparatorChar}Platforms{Path.DirectorySeparatorChar}") &&
                        !f.EndsWith("Colors.xaml", StringComparison.Ordinal));
        var missing = new List<string>();
        foreach (var file in files)
            foreach (Match m in Regex.Matches(File.ReadAllText(file), @"\{StaticResource (\w+(?:Light|Dark))\}"))
                if (!Tokens.ContainsKey(m.Groups[1].Value)) missing.Add($"{Path.GetFileName(file)}: {m.Groups[1].Value}");
        Assert.Empty(missing);
    }

    [Fact]
    public void EveryColourKeyFromStatePresentation_IsDefinedInBothThemes()
    {
        var keys = new List<string>();
        foreach (var s in Enum.GetValues<CapacityState>()) { var v = StatePresentation.ForCapacity(s); keys.Add(v.ColorKey); keys.Add(v.BackgroundKey); }
        foreach (var s in Enum.GetValues<AlertSeverity>()) { var v = StatePresentation.ForSeverity(s); keys.Add(v.ColorKey); keys.Add(v.BackgroundKey); }
        foreach (var s in Enum.GetValues<PackageType>()) { var v = StatePresentation.ForPackageType(s); keys.Add(v.ColorKey); keys.Add(v.BackgroundKey); }
        foreach (var s in Enum.GetValues<PlanState>()) { var v = StatePresentation.ForPlanState(s); keys.Add(v.ColorKey); keys.Add(v.BackgroundKey); }
        foreach (var s in Enum.GetValues<ExpressTiming>()) { var v = StatePresentation.ForExpressTiming(s); keys.Add(v.ColorKey); keys.Add(v.BackgroundKey); }
        keys.Add(StatePresentation.AiSuggestion.ColorKey);
        keys.Add(StatePresentation.AiSuggestion.BackgroundKey);
        foreach (var token in new[] { "Blue", "Teal", "Orange", "Purple", "", "Unknown" }) keys.Add(StatePresentation.VehicleColorKey(token));

        foreach (var key in keys.Where(k => !string.IsNullOrEmpty(k)).Distinct())
        {
            Assert.True(Tokens.ContainsKey(key + "Light"), $"{key}Light is not defined.");
            Assert.True(Tokens.ContainsKey(key + "Dark"), $"{key}Dark is not defined.");
        }
    }

    [Theory]
    [MemberData(nameof(Themes))]
    public void BodyText_MeetsAaOnEverySurface(string theme)
    {
        foreach (var text in new[] { "TextPrimary", "TextSecondary" })
            foreach (var surface in new[] { "Background", "Surface", "SurfaceAlt" })
                Assert.True(Contrast(text, surface, theme) >= 4.5, $"{text} on {surface} ({theme}) is {Contrast(text, surface, theme):0.00}:1");
    }

    [Theory]
    [MemberData(nameof(Themes))]
    public void ButtonAndStepText_MeetsAa(string theme)
    {
        Assert.True(Contrast("OnPrimary", "Primary", theme) >= 4.5, $"OnPrimary on Primary ({theme})");
        Assert.True(Contrast("OnPrimary", "StateGreen", theme) >= 4.5, $"OnPrimary on StateGreen ({theme})");
        Assert.True(Contrast("Primary", "Surface", theme) >= 4.5, $"Primary text on Surface ({theme})");
    }

    [Theory]
    [MemberData(nameof(Themes))]
    public void StateText_MeetsAaOnItsContainer(string theme)
    {
        var failures = new List<string>();
        foreach (var name in TokenNames().Where(n => (n.StartsWith("State") || n.StartsWith("Type")) && !n.EndsWith("Container")))
        {
            var ratio = Contrast(name, name + "Container", theme);
            if (ratio < 4.5) failures.Add($"{name} on {name}Container ({theme}) is {ratio:0.00}:1");
            var onSurface = Contrast(name, "Surface", theme);
            if (onSurface < 4.5) failures.Add($"{name} on Surface ({theme}) is {onSurface:0.00}:1");
        }
        Assert.Empty(failures);
    }

    [Theory]
    [MemberData(nameof(Themes))]
    public void VehicleColours_AreVisibleAgainstTheSurface(string theme)
    {
        // Vehicle colours are decoration next to the vehicle name, so the non-text minimum of 3:1 applies.
        foreach (var name in TokenNames().Where(n => n.StartsWith("Vehicle")))
            Assert.True(Contrast(name, "Surface", theme) >= 3.0, $"{name} on Surface ({theme}) is {Contrast(name, "Surface", theme):0.00}:1");
    }

    [Fact]
    public void EveryCapacitySeverityTypeAndPlanState_HasTextAndAnIcon()
    {
        var all = new List<StateVisual>();
        all.AddRange(Enum.GetValues<CapacityState>().Select(StatePresentation.ForCapacity));
        all.AddRange(Enum.GetValues<AlertSeverity>().Select(StatePresentation.ForSeverity));
        all.AddRange(Enum.GetValues<PackageType>().Select(StatePresentation.ForPackageType));
        all.AddRange(Enum.GetValues<PlanState>().Select(StatePresentation.ForPlanState));
        foreach (var v in all)
        {
            Assert.False(string.IsNullOrWhiteSpace(v.Text));
            Assert.False(string.IsNullOrWhiteSpace(v.Icon));
            Assert.False(string.IsNullOrWhiteSpace(v.AccessibleName));
        }
    }

    [Fact]
    public void EveryStaticResourceKey_UsedInXaml_IsDefined()
    {
        var appKeys = new HashSet<string>();
        foreach (var file in new[] { "Resources/Styles/Colors.xaml", "Resources/Styles/Styles.xaml", "App.xaml" })
            foreach (Match m in Regex.Matches(File.ReadAllText(Path.Combine(AppDir, file)), @"x:Key=""(\w+)"""))
                appKeys.Add(m.Groups[1].Value);

        var missing = new List<string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(AppDir, "Views"), "*.xaml", SearchOption.AllDirectories))
        {
            var xaml = File.ReadAllText(file);
            var local = Regex.Matches(xaml, @"x:Key=""(\w+)""").Select(m => m.Groups[1].Value).ToHashSet();
            foreach (Match m in Regex.Matches(xaml, @"\{StaticResource (\w+)\}"))
                if (!appKeys.Contains(m.Groups[1].Value) && !local.Contains(m.Groups[1].Value))
                    missing.Add($"{Path.GetFileName(file)}: {m.Groups[1].Value}");
        }
        Assert.Empty(missing);
    }

    [Fact]
    public void App_DoesNotTakeAPageInItsConstructor()
    {
        // A page injected here is built before App.InitializeComponent() loads the shared styles, so every
        // StaticResource lookup in it throws at start-up. The page must be resolved in CreateWindow instead.
        var source = File.ReadAllText(Path.Combine(AppDir, "App.xaml.cs"));
        Assert.DoesNotMatch(@"public\s+App\s*\([^)]*Page", source);
        Assert.Contains("GetRequiredService<AppHostPage>()", source);
    }
}
