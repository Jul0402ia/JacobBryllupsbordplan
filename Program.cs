using JacobBryllupsbordplan;
using JacobBryllupsbordplan.Components;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseStaticWebAssets();
builder.Logging.AddFilter("Microsoft.EntityFrameworkCore.Database.Command", LogLevel.Warning);
var dataDirectory = Path.Combine(builder.Environment.ContentRootPath, "App_Data");
builder.Services.AddSingleton(services =>
    new PlanLibrary(dataDirectory, services.GetRequiredService<ILogger<PlanLibrary>>()));
builder.Services.AddRazorComponents().AddInteractiveServerComponents();

var app = builder.Build();
app.UseAntiforgery();
app.MapStaticAssets();
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();
if (string.IsNullOrEmpty(app.Configuration["urls"])) app.Urls.Add("http://localhost:3000");
app.Run();
