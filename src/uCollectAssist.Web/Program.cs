using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using uCollectAssist.Core;
using uCollectAssist.Core.Data;
using uCollectAssist.Web.Infrastructure;

// Content root = the exe's folder, so appsettings.json, llama/ and data/ are found next to the exe
// no matter which directory it is started from.
var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory,
});

builder.Services.AddUCollectAssist(builder.Configuration);

var dataFolder = AppPaths.Resolve(builder.Configuration[$"{StorageOptions.Section}:DataFolder"] ?? "data");
builder.Services.AddDataProtection()
    .SetApplicationName("uCollectAssist")
    .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(dataFolder, "keys")));

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.Cookie.Name = "ucollectassist.admin";
        o.Cookie.HttpOnly = true;
        o.Cookie.SameSite = SameSiteMode.Strict;
        o.LoginPath = "/admin/login";
        o.LogoutPath = "/admin/logout";
        o.AccessDeniedPath = "/admin/login";
        o.ExpireTimeSpan = TimeSpan.FromHours(8);
        o.SlidingExpiration = true;
    });
builder.Services.AddAuthorization();

builder.Services.AddControllersWithViews(o => o.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()));

var app = builder.Build();

var db = app.Services.GetRequiredService<Database>();
db.EnsureCreated();
SeedData.Run(db);

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/error");
}

// wwwroot is embedded in the assembly (see the .csproj), so the single exe carries its own CSS/JS/images.
// It is also the web root, so asp-append-version can hash the files and browsers pick up new versions.
var webRoot = new ManifestEmbeddedFileProvider(typeof(Program).Assembly, "wwwroot");
app.Environment.WebRootFileProvider = webRoot;
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = webRoot,
    OnPrepareResponse = ctx => ctx.Context.Response.Headers.CacheControl = "public, max-age=3600",
});

app.UseRouting();
app.UseMiddleware<FirstRunMiddleware>(); // before authorization so /admin goes to setup, not login, on first run
app.UseAuthentication();
app.UseAuthorization();

app.MapAreaControllerRoute("admin", "Admin", "admin/{controller=Dashboard}/{action=Index}/{id?}");
app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}");

app.Lifetime.ApplicationStarted.Register(() =>
{
    var urls = string.Join(", ", app.Urls);
    var llama = app.Services.GetRequiredService<IOptions<LlamaOptions>>().Value;
    app.Logger.LogInformation("uCollectAssist is running at {Urls} (admin: /admin). Data: {Db}. Llama folder: {Llama}",
        urls, db.FilePath, AppPaths.ResolveFolder(llama.Folder));
});

app.Run();
