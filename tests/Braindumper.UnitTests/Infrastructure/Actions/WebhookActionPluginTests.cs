using System.Net;
using System.Text;
using Braindumper.Application.Abstractions;
using Braindumper.Application.Options;
using Braindumper.Domain.Actions;
using Braindumper.Domain.Common;
using Braindumper.Infrastructure.Actions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Braindumper.UnitTests.Infrastructure.Actions;

public sealed class WebhookActionPluginTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 8, 16, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ExecuteAsync_ShouldBlockWebhookOutsideAllowlistWithoutSendingHttpRequest()
    {
        using StubHttpMessageHandler handler = new((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)));
        using HttpClient httpClient = new(handler);
        IHttpClientFactory httpClientFactory = Substitute.For<IHttpClientFactory>();
        httpClientFactory.CreateClient(Arg.Any<string>()).Returns(httpClient);

        ActionPluginsOptions options = new();
        options.AllowedWebhooks["home-assistant"] = new WebhookEndpointOptions
        {
            Endpoint = "https://hooks.internal.test/ha",
            Method = "POST"
        };

        WebhookActionPlugin plugin = new(
            Options.Create(options),
            httpClientFactory,
            NullLogger<WebhookActionPlugin>.Instance);

        ActionProposal proposal = CreateWebhookProposal("{\"webhookName\":\"evil-ssrf\",\"url\":\"http://169.254.169.254/latest/meta-data\"}");

        ActionValidationResult validation = await plugin.ValidateAsync(proposal);
        Result<ActionExecutionResult> execution = await plugin.ExecuteAsync(proposal);

        Assert.False(validation.IsValid);
        Assert.True(execution.IsFailure);
        Assert.Equal(ErrorType.Forbidden, execution.Error.Type);
        Assert.Equal("webhook.not_allowlisted", execution.Error.Code);
        Assert.Empty(handler.CapturedRequests);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldSendAllowlistedWebhookWithAuthHeaderAndBody()
    {
        string tokenEnv = $"BRAINDUMPER_TEST_WEBHOOK_TOKEN_{Guid.NewGuid():N}";
        Environment.SetEnvironmentVariable(tokenEnv, "Bearer top-secret-token");
        try
        {
            using StubHttpMessageHandler handler = new((_, _) => Task.FromResult(
                new HttpResponseMessage(HttpStatusCode.Accepted)
                {
                    Content = new StringContent("{\"ok\":true}", Encoding.UTF8, "application/json")
                }));
            using HttpClient httpClient = new(handler);
            IHttpClientFactory httpClientFactory = Substitute.For<IHttpClientFactory>();
            httpClientFactory.CreateClient(WebhookActionPlugin.HttpClientName).Returns(httpClient);

            ActionPluginsOptions options = new();
            options.AllowedWebhooks["n8n-capture"] = new WebhookEndpointOptions
            {
                Endpoint = "https://automation.example.test/webhook/braindumper",
                Method = "POST",
                AuthHeaderName = "Authorization",
                AuthHeaderValueEnv = tokenEnv,
                TimeoutSeconds = 5
            };

            WebhookActionPlugin plugin = new(
                Options.Create(options),
                httpClientFactory,
                NullLogger<WebhookActionPlugin>.Instance);

            ActionProposal proposal = CreateWebhookProposal(
                "{\"webhookName\":\"n8n-capture\",\"body\":{\"task\":\"Order coffee beans\"}}");

            Result<ActionExecutionResult> result = await plugin.ExecuteAsync(proposal);

            Assert.True(result.IsSuccess);
            CapturedHttpRequest captured = Assert.Single(handler.CapturedRequests);
            Assert.Equal(HttpMethod.Post, captured.Method);
            Assert.Equal("https://automation.example.test/webhook/braindumper", captured.RequestUri?.AbsoluteUri);
            Assert.Equal("Bearer top-secret-token", captured.Headers["Authorization"]);
            Assert.Equal("{\"task\":\"Order coffee beans\"}", captured.Body);
        }
        finally
        {
            Environment.SetEnvironmentVariable(tokenEnv, null);
        }
    }

    private static ActionProposal CreateWebhookProposal(string payloadJson) =>
        ActionProposal.Create(
            ActionType.CallWebhook,
            AutonomyLevel.Auto,
            payloadJson,
            "Trigger named webhook",
            "User-approved automation.",
            FixedNow).Value;
}
