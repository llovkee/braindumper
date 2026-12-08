using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using Braindumper.Api.Infrastructure;
using Braindumper.Api.Realtime;
using Braindumper.Application.Abstractions;
using Braindumper.Infrastructure;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;
using SystemIpNetwork = System.Net.IPNetwork;

namespace Braindumper.Api.Configuration;

internal static class WebApplicationBuilderExtensions
{
    public static WebApplicationBuilder AddBraindumperApi(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services.ConfigureHttpJsonOptions(options =>
        {
            options.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
            options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
        });

        builder.Services.AddProblemDetails(options =>
        {
            options.CustomizeProblemDetails = context =>
            {
                context.ProblemDetails.Instance ??= context.HttpContext.Request.Path;
                context.ProblemDetails.Extensions["traceId"] = context.HttpContext.TraceIdentifier;
            };
        });
        builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

        builder.Services.AddOptions<ApiCorsOptions>()
            .Bind(builder.Configuration.GetSection(ApiCorsOptions.SectionName));
        builder.Services.AddOptions<ReverseProxyOptions>()
            .Bind(builder.Configuration.GetSection(ReverseProxyOptions.SectionName));

        ConfigureCors(builder);
        ConfigureForwardedHeaders(builder);

        builder.Services.AddSingleton<SseRealtimeEventPublisher>();
        builder.Services.AddSingleton<IRealtimeEventPublisher>(
            sp => sp.GetRequiredService<SseRealtimeEventPublisher>());

        builder.Services.AddHostedService<BraindumperStartupInitializer>();
        builder.Services.AddBraindumperApplication();
        builder.Services.AddBraindumperInfrastructure(builder.Configuration);

        return builder;
    }

    public static WebApplication UseBraindumperMiddleware(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        ReverseProxyOptions proxyOptions = app.Services.GetRequiredService<IOptions<ReverseProxyOptions>>().Value;
        if (proxyOptions.Enabled)
        {
            app.UseForwardedHeaders();
        }

        app.UseExceptionHandler();
        app.UseStatusCodePages();

        ApiCorsOptions corsOptions = app.Services.GetRequiredService<IOptions<ApiCorsOptions>>().Value;
        if (corsOptions.AllowedOrigins.Count > 0)
        {
            app.UseCors(ApiCorsOptions.PolicyName);
        }

        app.UseDefaultFiles();
        app.UseStaticFiles();

        return app;
    }

    private static void ConfigureCors(WebApplicationBuilder builder)
    {
        ApiCorsOptions corsOptions = new();
        builder.Configuration.GetSection(ApiCorsOptions.SectionName).Bind(corsOptions);

        string[] origins = corsOptions.AllowedOrigins
            .Where(origin => !string.IsNullOrWhiteSpace(origin))
            .Select(origin => origin.Trim().TrimEnd('/'))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        builder.Services.AddCors(options =>
        {
            options.AddPolicy(ApiCorsOptions.PolicyName, policy =>
            {
                if (origins.Length == 0)
                {
                    return;
                }

                policy.WithOrigins(origins)
                    .AllowAnyHeader()
                    .AllowAnyMethod();

                if (corsOptions.AllowCredentials)
                {
                    policy.AllowCredentials();
                }
            });
        });
    }

    private static void ConfigureForwardedHeaders(WebApplicationBuilder builder)
    {
        ReverseProxyOptions proxyOptions = new();
        builder.Configuration.GetSection(ReverseProxyOptions.SectionName).Bind(proxyOptions);

        builder.Services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor
                | ForwardedHeaders.XForwardedProto
                | ForwardedHeaders.XForwardedHost;
            options.ForwardLimit = Math.Clamp(proxyOptions.ForwardLimit, 1, 10);

            foreach (string proxyEntry in proxyOptions.KnownProxies)
            {
                if (IPAddress.TryParse(proxyEntry.Trim(), out IPAddress? address))
                {
                    options.KnownProxies.Add(address);
                }
            }

            foreach (string networkEntry in proxyOptions.KnownNetworks)
            {
                if (!string.IsNullOrWhiteSpace(networkEntry)
                    && SystemIpNetwork.TryParse(networkEntry.Trim(), out SystemIpNetwork network))
                {
                    options.KnownIPNetworks.Add(network);
                }
            }
        });
    }
}
