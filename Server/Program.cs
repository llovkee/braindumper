using OllamaSharp;
using Domain;
using Server.Application;
using Server.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton<IVaultFileSystem, SandboxVaultFileSystem>();
builder.Services.AddSingleton<ISkillRegistry, FileSkillRegistry>();
builder.Services.AddScoped<SemanticMemoryAgent>();

builder.Services.AddSingleton<IOllamaApiClient>(sp =>
{
    var client = new OllamaApiClient(new Uri("http://localhost:11434"));
    client.SelectedModel = "gemma4:e4b";
    return client;
});

var app = builder.Build();

var vault = app.Services.GetRequiredService<IVaultFileSystem>();
await VaultInitializer.EnsureInitializedAsync(vault);

var skillRegistry = app.Services.GetRequiredService<ISkillRegistry>();
skillRegistry.Reload();
Console.WriteLine($"[SYSTEM] Załadowano skille ({skillRegistry.GetAllSkills().Count}): {string.Join(", ", skillRegistry.GetAllSkills().Select(s => s.Name))}");

app.MapPost("/api/flush", async (BrainDumpRequest request, SemanticMemoryAgent agent, CancellationToken ct) =>
{
    try
    {
        await agent.ProcessDumpAsync(request, ct);
        return Results.Ok(new BrainDumpResponse(true, "Myśli skompilowane."));
    }
    catch (Exception ex)
    {
        return Results.Problem("Błąd przetwarzania: " + ex.Message);
    }
});

app.Run("http://localhost:5000");