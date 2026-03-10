using FacialRecognition.Components;
using FacialRecognition.Data;
using FacialRecognition.Hubs;
using FacialRecognition.Services;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// ── Razor / Blazor ──────────────────────────────────────────────────────────
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// ── SignalR ─────────────────────────────────────────────────────────────────
builder.Services.AddSignalR(o =>
{
    o.MaximumReceiveMessageSize = 5 * 1024 * 1024; // 5 MB for frame data
});

// ── EF Core / SQLite ────────────────────────────────────────────────────────
var dbPath = Path.Combine(builder.Environment.ContentRootPath, "Data", "faces.db");
Directory.CreateDirectory(Path.GetDirectoryName(dbPath)!);
builder.Services.AddDbContext<AppDbContext>(
    options => options.UseSqlite($"Data Source={dbPath}"),
    ServiceLifetime.Scoped);

// ── Face services (singletons) ────────────────────────────────────────────
builder.Services.AddSingleton<FaceDetectionService>();
builder.Services.AddSingleton<FaceRecognitionService>();
builder.Services.AddSingleton<PersonService>();

var app = builder.Build();

// ── Auto-migrate database ────────────────────────────────────────────────
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.EnsureCreated();
}

// ── Pre-load LBPH model from stored samples ───────────────────────────────
var recognitionService = app.Services.GetRequiredService<FaceRecognitionService>();
await recognitionService.TrainAsync();

// ── HTTP pipeline ────────────────────────────────────────────────────────
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}
app.UseHttpsRedirection();
app.UseAntiforgery();

app.MapStaticAssets();
app.MapHub<CameraHub>("/camerahub");
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
