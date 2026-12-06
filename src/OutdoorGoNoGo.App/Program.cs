using OutdoorGoNoGo.App.Components;
using OutdoorGoNoGo.App.Data;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents();
builder.Services.AddSingleton(TimeProvider.System);

var dbPath = builder.Configuration["Storage:SqlitePath"]
    ?? Path.Combine(builder.Environment.ContentRootPath, "data", "outdoor.db");
builder.Services.AddSingleton(_ => new SqliteSnapshotStore(dbPath));

// TODO(슬라이스 7): PublicApi:ServiceKey 존재 시 PublicApiConditionSource로 전환
builder.Services.AddSingleton<IConditionSource, SimulatedConditionSource>();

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
