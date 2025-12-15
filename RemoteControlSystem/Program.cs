using Microsoft.AspNetCore.SignalR;
using RemoteControl.Server.Hubs;
using System.Text.Json;
using System.Text.Json.Serialization;

var builder = WebApplication.CreateBuilder(args);

// Thêm dịch vụ SignalR với cấu hình nâng cao
builder.Services.AddSignalR()
    .AddJsonProtocol(options =>
    {
        options.PayloadSerializerOptions.PropertyNamingPolicy = null;
        options.PayloadSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
        options.PayloadSerializerOptions.MaxDepth = 32;
    });

// Cấu hình riêng cho HubOptions
builder.Services.Configure<HubOptions>(options =>
{
    options.MaximumReceiveMessageSize = 50 * 1024 * 1024; // 50MB
    options.EnableDetailedErrors = true;
    options.ClientTimeoutInterval = TimeSpan.FromSeconds(30);
    options.KeepAliveInterval = TimeSpan.FromSeconds(15);
    options.HandshakeTimeout = TimeSpan.FromSeconds(15);
});

// Thêm CORS để cho phép kết nối từ mọi nguồn
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAll", builder =>
    {
        builder
            .AllowAnyOrigin()
            .AllowAnyMethod()
            .AllowAnyHeader()
            .SetIsOriginAllowed(_ => true)
            .WithExposedHeaders("Content-Disposition");
    });
});

// Thêm dịch vụ logging
builder.Logging.ClearProviders();
builder.Logging.AddConsole();
builder.Logging.AddDebug();

var app = builder.Build();

// Sử dụng CORS trước các middleware khác
app.UseCors("AllowAll");

// Middleware để log request (debug)
app.Use(async (context, next) =>
{
    Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] {context.Request.Method} {context.Request.Path}");
    await next();
});

// Middleware xử lý lỗi
app.UseExceptionHandler(exceptionHandlerApp =>
{
    exceptionHandlerApp.Run(async context =>
    {
        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsync(JsonSerializer.Serialize(new
        {
            error = "An internal server error occurred",
            timestamp = DateTime.Now
        }));
    });
});

// Middleware phục vụ file tĩnh với cache control
app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions
{
    ServeUnknownFileTypes = true,
    DefaultContentType = "application/octet-stream",
    OnPrepareResponse = ctx =>
    {
        // Cache static files for 1 day
        ctx.Context.Response.Headers["Cache-Control"] = "public, max-age=86400";
    }
});

// Định tuyến SignalR Hub
app.MapHub<ControlHub>("/controlHub");

// Health check endpoint
app.MapGet("/health", () => Results.Ok(new
{
    status = "healthy",
    timestamp = DateTime.Now,
    uptime = Environment.TickCount64
}));

// API endpoints cho remote control
app.MapPost("/api/command", async (CommandRequest request, IHubContext<ControlHub> hubContext) =>
{
    try
    {
        if (string.IsNullOrEmpty(request.AgentId))
        {
            await hubContext.Clients.All.SendAsync(request.Command, request.Data);
        }
        else
        {
            await hubContext.Clients.Client(request.AgentId).SendAsync(request.Command, request.Data);
        }
        return Results.Ok(new { success = true, command = request.Command });
    }
    catch (Exception ex)
    {
        return Results.BadRequest(new { success = false, error = ex.Message });
    }
});

// Endpoint để lấy danh sách agents đang kết nối
app.MapGet("/api/agents", () =>
{
    // Trong thực tế, bạn cần lấy danh sách từ ConnectionManager
    return Results.Ok(new[]
    {
        new { id = "test-1", machine = "Test-PC", user = "Admin", connectedAt = DateTime.Now }
    });
});

// Fallback đến index.html cho SPA
app.MapFallbackToFile("index.html");

// Cấu hình Kestrel server
app.Urls.Clear();
app.Urls.Add("http://localhost:5000");
app.Urls.Add("http://0.0.0.0:5000"); // Cho phép kết nối từ mọi IP

Console.WriteLine("==================================================");
Console.WriteLine("   REMOTE CONTROL SERVER");
Console.WriteLine("==================================================");
Console.WriteLine($"Server URL: http://localhost:5000");
Console.WriteLine($"SignalR Hub: http://localhost:5000/controlHub");
Console.WriteLine($"Dashboard: http://localhost:5000");
Console.WriteLine($"Health Check: http://localhost:5000/health");
Console.WriteLine("==================================================");
Console.WriteLine("Press Ctrl+C to stop the server");
Console.WriteLine("==================================================");

app.Run();

// DTO cho command request
public class CommandRequest
{
    public string Command { get; set; } = string.Empty;
    public string AgentId { get; set; } = string.Empty;
    public object? Data { get; set; }
}