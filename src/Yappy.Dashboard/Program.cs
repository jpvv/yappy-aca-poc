using Yappy.Dashboard.Components;
using Yappy.Dashboard.Services;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// Add TaskDataService with SQL connection string from configuration
var sqlConnectionString = builder.Configuration["SqlConnectionString"] 
    ?? Environment.GetEnvironmentVariable("SQL_CONNECTION_STRING")
    ?? "Server=localhost;Database=YappyPOC;Trusted_Connection=True;";

builder.Services.AddScoped(_ => new TaskDataService(sqlConnectionString));

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();

app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
