using APInvoice.Dashboard.Data;
using APInvoice.Dashboard.Services;
using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.SqlClient;
using System.Globalization;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.GetCultureInfo("en-US");
var builder = WebApplication.CreateBuilder(args);
// This demo exposes invoice data without a sign-in. Listen on loopback only.
var port = builder.Configuration.GetValue("PORT", 5080);
builder.WebHost.ConfigureKestrel(server => server.ListenLocalhost(port));
var services = builder.Services;

services.AddControllersWithViews(o => o.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()));

services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

services.AddOptions<MockSettings>().BindConfiguration("OIC")
    .Validate(o => o.MockMode && string.IsNullOrWhiteSpace(o.Endpoint) &&
        o.BatchSize is >= 1 and <= 100 && o.TimeoutSeconds is >= 1 and <= 60 &&
        o.StaleMinutes is >= 2 and <= 1440 && o.FailInvoiceIds.All(id => id > 0),
        "OIC must use mock mode with no endpoint. Check batch size, timeout, recovery and failure IDs.")
    .ValidateOnStart();
services.AddHttpClient<IMockGateway, OicService>((sp, client) =>
    client.Timeout = TimeSpan.FromSeconds(sp.GetRequiredService<IOptions<MockSettings>>().Value.TimeoutSeconds));
services.AddScoped<SubmissionService>();
services.AddScoped<InvoiceQueries>();
services.AddHostedService<RecoveryWorker>();

var app = builder.Build();
var connection = builder.Configuration.GetConnectionString("DefaultConnection");
try
{
    var sql = new SqlConnectionStringBuilder(connection);
    if (sql.DataSource.Length == 0 || sql.InitialCatalog.Length == 0)
        throw new ArgumentException();
}
catch (ArgumentException)
{
    throw new InvalidOperationException("Set a valid ConnectionStrings:DefaultConnection via User Secrets or environment.");
}
app.UseExceptionHandler("/Home/Error");
app.UseStaticFiles();
app.Use(async (context, next) =>
{
    context.Response.Headers.CacheControl = "no-cache, no-store";
    context.Response.Headers.Pragma = "no-cache";
    context.Response.Headers.XContentTypeOptions = "nosniff";
    context.Response.Headers.ContentSecurityPolicy = "default-src 'self'; img-src 'self' data:; base-uri 'self'; form-action 'self'; frame-ancestors 'none'; object-src 'none'";
    await next();
});
app.UseRouting();
app.MapControllerRoute("default", "{controller=Invoice}/{action=Index}/{id?}");
app.Run();

public partial class Program { }
