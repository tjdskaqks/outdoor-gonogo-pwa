using OutdoorGoNoGo.App.Components;
using OutdoorGoNoGo.App.Data;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents();
builder.Services.AddSingleton(TimeProvider.System);

var dbPath = builder.Configuration["Storage:SqlitePath"]
    ?? Path.Combine(builder.Environment.ContentRootPath, "data", "outdoor.db");
builder.Services.AddSingleton(_ => new SqliteSnapshotStore(dbPath));

// PublicApi:ServiceKey가 비어 있으면 결정론적 시뮬레이션 Provider를 사용
var publicApiKey = builder.Configuration["PublicApi:ServiceKey"];
if (string.IsNullOrWhiteSpace(publicApiKey))
{
    builder.Services.AddSingleton<IConditionSource, SimulatedConditionSource>();
}
else
{
    builder.Services.AddSingleton<IConditionSource, SimulatedConditionSource>();
}

builder.Services.AddHostedService<SnapshotCollector>();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.MapStaticAssets();
app.MapRazorComponents<App>();

app.Run();
