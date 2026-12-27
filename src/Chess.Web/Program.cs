using System.Text.Json;
using System.Text.Json.Serialization;
using Chess.Web;
using Chess.Web.Data;
using Chess.Web.Games;
using Microsoft.EntityFrameworkCore;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

string connectionString = builder.Configuration.GetConnectionString("Chess")
    ?? throw new InvalidOperationException("ConnectionStrings:Chess is not set");
builder.Services.AddDbContextFactory<ChessDbContext>(o => o.UseSqlite(connectionString));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<GameFeed>();
builder.Services.AddSingleton<ComputerQueue>();
builder.Services.AddSingleton<GameService>();
builder.Services.AddHostedService<ComputerOpponent>();

builder.Services.ConfigureHttpJsonOptions(o =>
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false)));
builder.Services.AddRateLimiter(o =>
    (builder.Configuration.GetSection(RateLimits.Section).Get<RateLimits>() ?? new RateLimits()).Configure(o));
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();

WebApplication app = builder.Build();

await using (ChessDbContext db = await app.Services.GetRequiredService<IDbContextFactory<ChessDbContext>>().CreateDbContextAsync())
{
    await db.Database.MigrateAsync();
}

app.UseExceptionHandler(new ExceptionHandlerOptions
{
    // A body that does not parse is the client's mistake, not a 500.
    StatusCodeSelector = ex => ex is BadHttpRequestException bad ? bad.StatusCode : StatusCodes.Status500InternalServerError,
});
app.UseStatusCodePages();
app.Use(async (context, next) =>
{
    IHeaderDictionary headers = context.Response.Headers;
    headers.ContentSecurityPolicy = "default-src 'self'; img-src 'self' data:; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";
    headers.XContentTypeOptions = "nosniff";
    headers["Referrer-Policy"] = "no-referrer";
    await next();
});
app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = file => file.Context.Response.Headers.CacheControl = "no-cache", // revalidate by ETag
});
app.UseRateLimiter();

app.MapOpenApi();
app.MapHealthChecks("/healthz");
app.MapGameEndpoints();
app.MapFallbackToFile("/g/{id}", "index.html"); // the page reads the game id from its own address

await app.RunAsync();

/// <summary>Entry point, public for <c>WebApplicationFactory</c>.</summary>
public partial class Program;
