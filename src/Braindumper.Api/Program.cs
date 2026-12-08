using Braindumper.Api.Configuration;
using Braindumper.Api.Endpoints;
using Braindumper.Api.Infrastructure;
using Braindumper.Domain.Common;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.AddBraindumperApi();

WebApplication app = builder.Build();
app.UseBraindumperMiddleware();

app.MapDumpEndpoints();
app.MapSurfaceEndpoints();
app.MapActionEndpoints();
app.MapProfileEndpoints();
app.MapVaultEndpoints();
app.MapEventsEndpoints();

app.MapFallback(
    "/api/{**path}",
    () => ApiResultMapper.ToProblem(
        Error.NotFound("api.endpoint_not_found", "The requested API endpoint does not exist.")));
app.MapFallbackToFile("index.html");

app.Run();

public partial class Program;
