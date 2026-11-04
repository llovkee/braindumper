using OllamaSharp;
using Domain;
using Server.Infrastructure;
using Server.Application;

var builder = WebApplication.CreateBuilder(args);

// Rejestracja infrastruktury
builder.Services.AddSingleton<IStorageRouter, LocalMarkdownStorageRouter>();
builder.Services.AddScoped<SemanticMemoryAgent>();

// Rejestracja OllamaSharp z ustawionym modelem domyślnym
builder.Services.AddSingleton<IOllamaApiClient>(sp => 
{
    var client = new OllamaApiClient(new Uri("http://localhost:11434"));
    client.SelectedModel = "gemma4:e4b";
    return client;
});

var app = builder.Build();

app.MapPost("/api/flush", async (BrainDumpRequest request, SemanticMemoryAgent agent, CancellationToken ct) =>
{
    try
    {
        await agent.ProcessDumpAsync(request, ct);
        return Results.Ok(new BrainDumpResponse(true, "Myśli skompilowane."));
    }
    catch (Exception ex)
    {
        return Results.Problem("Agent failed to process the dump: " + ex.Message);
    }
});

app.Run("http://localhost:5000");