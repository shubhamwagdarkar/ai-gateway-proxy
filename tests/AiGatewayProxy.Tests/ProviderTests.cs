using AiGatewayProxy.Providers;
using FluentAssertions;

namespace AiGatewayProxy.Tests;

/// <summary>
/// Tests the non-HTTP contract of each provider (name, model support).
/// Real HTTP calls are covered by the GatewayRouter integration-style tests via mocks.
/// </summary>
public class ProviderTests
{
    // --- AnthropicProvider ---

    [Fact]
    public void AnthropicProvider_ProviderName_IsAnthopic()
    {
        var p = new AnthropicProvider(new HttpClient(), "fake-key");
        p.ProviderName.Should().Be("anthropic");
    }

    [Theory]
    [InlineData("claude-opus-4-6")]
    [InlineData("claude-sonnet-4-6")]
    [InlineData("claude-haiku-4-5")]
    public void AnthropicProvider_SupportsModel_KnownModels(string model)
    {
        var p = new AnthropicProvider(new HttpClient(), "fake-key");
        p.SupportsModel(model).Should().BeTrue();
    }

    [Theory]
    [InlineData("gpt-4o")]
    [InlineData("unknown-model")]
    [InlineData("")]
    public void AnthropicProvider_SupportsModel_UnknownModels_ReturnsFalse(string model)
    {
        var p = new AnthropicProvider(new HttpClient(), "fake-key");
        p.SupportsModel(model).Should().BeFalse();
    }

    [Fact]
    public void AnthropicProvider_SupportedModels_HasThreeEntries()
    {
        var p = new AnthropicProvider(new HttpClient(), "fake-key");
        p.SupportedModels.Should().HaveCount(3);
    }

    // --- OpenAiProvider ---

    [Fact]
    public void OpenAiProvider_ProviderName_IsOpenai()
    {
        var p = new OpenAiProvider(new HttpClient(), "fake-key");
        p.ProviderName.Should().Be("openai");
    }

    [Theory]
    [InlineData("gpt-4o")]
    [InlineData("gpt-4o-mini")]
    [InlineData("gpt-4-turbo")]
    public void OpenAiProvider_SupportsModel_KnownModels(string model)
    {
        var p = new OpenAiProvider(new HttpClient(), "fake-key");
        p.SupportsModel(model).Should().BeTrue();
    }

    [Theory]
    [InlineData("claude-sonnet-4-6")]
    [InlineData("unknown-model")]
    public void OpenAiProvider_SupportsModel_UnknownModels_ReturnsFalse(string model)
    {
        var p = new OpenAiProvider(new HttpClient(), "fake-key");
        p.SupportsModel(model).Should().BeFalse();
    }

    [Fact]
    public void OpenAiProvider_SupportedModels_HasThreeEntries()
    {
        var p = new OpenAiProvider(new HttpClient(), "fake-key");
        p.SupportedModels.Should().HaveCount(3);
    }

    // --- AzureOpenAiProvider ---

    [Fact]
    public void AzureOpenAiProvider_ProviderName_IsAzureOpenai()
    {
        var p = new AzureOpenAiProvider(new HttpClient(), "fake-key", "https://my.openai.azure.com");
        p.ProviderName.Should().Be("azure-openai");
    }

    [Theory]
    [InlineData("gpt-4o")]
    [InlineData("gpt-4o-mini")]
    [InlineData("gpt-4-turbo")]
    public void AzureOpenAiProvider_SupportsModel_KnownModels(string model)
    {
        var p = new AzureOpenAiProvider(new HttpClient(), "fake-key", "https://my.openai.azure.com");
        p.SupportsModel(model).Should().BeTrue();
    }

    [Fact]
    public void AzureOpenAiProvider_SupportsModel_UnknownModel_ReturnsFalse()
    {
        var p = new AzureOpenAiProvider(new HttpClient(), "fake-key", "https://my.openai.azure.com");
        p.SupportsModel("claude-sonnet-4-6").Should().BeFalse();
    }

    [Fact]
    public void AzureOpenAiProvider_SupportedModels_HasThreeEntries()
    {
        var p = new AzureOpenAiProvider(new HttpClient(), "fake-key", "https://my.openai.azure.com");
        p.SupportedModels.Should().HaveCount(3);
    }

    // --- Cross-provider ---

    [Fact]
    public void AllProviders_HaveUniqueNames()
    {
        var providers = new ILlmProvider[]
        {
            new AnthropicProvider(new HttpClient(), "k"),
            new OpenAiProvider(new HttpClient(), "k"),
            new AzureOpenAiProvider(new HttpClient(), "k", "https://endpoint"),
        };

        providers.Select(p => p.ProviderName).Distinct().Should().HaveCount(3);
    }

    [Fact]
    public void AnthropicAndOpenAi_DoNotShareModels()
    {
        var anthropic = new AnthropicProvider(new HttpClient(), "k");
        var openai    = new OpenAiProvider(new HttpClient(), "k");

        var shared = anthropic.SupportedModels.Intersect(openai.SupportedModels);
        shared.Should().BeEmpty();
    }
}
