using PaymentTransactionExplorer.Api.Application;
using PaymentTransactionExplorer.Api.Data;
using PaymentTransactionExplorer.Api.Mcp;
using PaymentTransactionExplorer.Api.Services;
using ModelContextProtocol.Server;

// Configure logging and dependency injection once at startup. REST and MCP adapters intentionally
// resolve the same application operations instead of calling one another over loopback HTTP.
var builder = WebApplication.CreateBuilder(args);

builder.Logging.AddSimpleConsole(options =>
{
    options.SingleLine = true;
    options.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffK ";
});

builder.Services.AddControllers();
builder.Services.AddCors(options =>
{
    // Permit only the local Angular development origins; production deployment should configure
    // its actual trusted UI origin instead of widening this policy.
    options.AddDefaultPolicy(policy =>
        policy.WithOrigins("http://localhost:4200", "http://127.0.0.1:4200")
            .AllowAnyHeader()
            .AllowAnyMethod());
});

builder.Services.AddSingleton(TimeProvider.System);
// HttpClientFactory manages provider connections; the timeout bounds requests that do not complete.
builder.Services.AddHttpClient<GeminiClient>(client => client.Timeout = TimeSpan.FromSeconds(30));
builder.Services.AddSingleton<SqliteConnectionFactory>();
builder.Services.AddSingleton<PaymentDatabaseInitializer>();
builder.Services.AddSingleton<IPaymentTransactionRepository, PaymentTransactionRepository>();
builder.Services.AddSingleton<IToolUsageRepository, ToolUsageRepository>();
builder.Services.AddSingleton<IPaymentOperations, PaymentTransactionService>();
builder.Services.AddSingleton<IIntentInterpreter, GeminiClient>();
builder.Services.AddSingleton<AskService>();
builder.Services.AddSingleton<PaymentTransactionTools>();
builder.Services.AddMcpServer()
    // The local MCP endpoint does not retain per-client server session state.
    .WithHttpTransport(options => options.Stateless = true)
    .WithTools<PaymentTransactionTools>();

var app = builder.Build();

app.UseCors();
app.Use(async (context, next) =>
{
    // Accept a caller-supplied correlation ID or assign one, then include it in request logs
    // so related diagnostics can be found without returning implementation details to clients.
    var correlationId = context.Request.Headers["X-Correlation-ID"].FirstOrDefault()
        ?? Guid.NewGuid().ToString("N");
    context.Response.Headers["X-Correlation-ID"] = correlationId;
    using (context.RequestServices.GetRequiredService<ILoggerFactory>()
        .CreateLogger("PaymentTransactionAssistant")
        .BeginScope(new Dictionary<string, object?> { ["CorrelationId"] = correlationId }))
    {
        await next();
    }
});

// Ensure schema and deterministic sample data exist before accepting REST or MCP requests.
var databaseInitializer = app.Services.GetRequiredService<PaymentDatabaseInitializer>();
await databaseInitializer.InitializeAsync();

app.MapControllers();
app.MapMcp("/mcp");

app.Run();
