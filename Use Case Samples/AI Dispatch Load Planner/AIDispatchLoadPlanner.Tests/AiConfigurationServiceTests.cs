using AIDispatchLoadPlanner.Services.Ai;

namespace AIDispatchLoadPlanner.Tests;

public class AiConfigurationServiceTests
{
    private readonly InMemorySecretStore _store = new();
    private AiConfigurationService Svc() => new(_store);

    [Fact]
    public async Task Empty_IsNotConfigured_AndDoesNotThrow()
    {
        Assert.Null(await Svc().GetAsync());
        Assert.False(await Svc().IsConfiguredAsync());
    }

    [Fact]
    public async Task Save_RoundTrips_TrimsAndRemovesTrailingSlash()
    {
        var result = await Svc().SaveAsync(" https://x.example.com/openai/v1/ ", " secret ", " gpt ");
        Assert.True(result.IsSuccess);
        var cfg = await Svc().GetAsync();
        Assert.Equal(new AiConfiguration("https://x.example.com/openai/v1", "secret", "gpt"), cfg);
    }

    [Theory]
    [InlineData("http://evil.example.com")]
    [InlineData("ftp://x.example.com")]
    [InlineData("not a url")]
    [InlineData("")]
    public async Task Save_RejectsNonHttpsEndpoints(string endpoint)
    {
        var result = await Svc().SaveAsync(endpoint, "k", "d");
        Assert.False(result.IsSuccess);
        Assert.Empty(_store.Values);
    }

    [Theory]
    [InlineData("http://localhost:5000/v1")]
    [InlineData("http://127.0.0.1:8080")]
    public async Task Save_AllowsHttpForLoopback(string endpoint) =>
        Assert.True((await Svc().SaveAsync(endpoint, "k", "d")).IsSuccess);

    [Fact]
    public async Task Save_RequiresKeyAndDeployment()
    {
        var result = await Svc().SaveAsync("https://x.example.com", " ", null);
        Assert.False(result.IsSuccess);
        Assert.Equal(2, result.Errors.Count);
    }

    [Fact]
    public async Task UnavailableStore_ReportsNotConfigured_AndSaveFailsGracefully()
    {
        _store.Throws = true;
        Assert.False(await Svc().IsConfiguredAsync());
        Assert.False((await Svc().SaveAsync("https://x.example.com", "k", "d")).IsSuccess);
    }

    [Fact]
    public async Task ImportFromEnvironment_ImportsOnlyWhenNothingStored()
    {
        var env = new Dictionary<string, string?>
        {
            [AiConfigurationService.EnvEndpoint] = "https://env.example.com",
            [AiConfigurationService.EnvApiKey] = "envkey",
            [AiConfigurationService.EnvDeployment] = "envdep"
        };
        Assert.True(await Svc().ImportFromEnvironmentAsync(k => env.GetValueOrDefault(k)));
        Assert.Equal("envkey", (await Svc().GetAsync())!.ApiKey);

        env[AiConfigurationService.EnvApiKey] = "other";
        Assert.False(await Svc().ImportFromEnvironmentAsync(k => env.GetValueOrDefault(k)));
        Assert.Equal("envkey", (await Svc().GetAsync())!.ApiKey);
    }

    [Fact]
    public async Task ImportFromEnvironment_WithMissingVariables_DoesNothing()
    {
        Assert.False(await Svc().ImportFromEnvironmentAsync(_ => null));
        Assert.False(await Svc().IsConfiguredAsync());
    }

    [Fact]
    public async Task Clear_RemovesEverything()
    {
        await Svc().SaveAsync("https://x.example.com", "k", "d");
        Svc().Clear();
        Assert.False(await Svc().IsConfiguredAsync());
    }

    [Fact]
    public async Task Changed_IsRaised_OnSaveAndClear_ButNotOnAFailedSave()
    {
        var store = new InMemorySecretStore();
        var config = new AiConfigurationService(store);
        var raised = 0;
        config.Changed += (_, _) => raised++;

        Assert.False((await config.SaveAsync("http://example.test", "key", "dep")).IsSuccess);
        Assert.Equal(0, raised);
        Assert.True((await config.SaveAsync("https://example.test/openai/v1", "key", "dep")).IsSuccess);
        Assert.Equal(1, raised);
        config.Clear();
        Assert.Equal(2, raised);
    }
}
