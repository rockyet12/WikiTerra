using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using WikiTerra.Core.Abstractions;
using WikiTerra.Data;
using WikiTerra.Web.Components;
using WikiTerra.Web.Components.Shared;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

var connectionString = builder.Configuration.GetConnectionString("WikiTerra")
    ?? throw new InvalidOperationException(
        "Falta ConnectionStrings:WikiTerra. Configurala en appsettings.Development.json o en la variable ConnectionStrings__WikiTerra.");

builder.Services.AddWikiTerraData(connectionString);

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "wikiterra_auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.LoginPath = "/cuenta/ingresar";
        options.AccessDeniedPath = "/cuenta/ingresar";
        options.ExpireTimeSpan = TimeSpan.FromDays(400);
        options.SlidingExpiration = true;
    });

builder.Services.AddAuthorization();
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddScoped<RewardsState>();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.UseStaticFiles();
app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.MapPost("/auth/login", async (
    HttpContext http,
    IFormCollection form,
    IUserService users,
    IProgressService progress) =>
{
    var account = await users.VerifyCredentialsAsync(
        form["Email"].ToString(),
        form["Password"].ToString(),
        http.RequestAborted);

    if (account is null)
        return Results.Redirect("/cuenta/ingresar?error=1");

    await SignInAsync(http, account);
    await MergeAnonymousProgressAsync(http, progress, account.Id);

    return Results.Redirect("/progreso");
});

app.MapPost("/auth/register", async (
    HttpContext http,
    IFormCollection form,
    IUserService users,
    IProgressService progress) =>
{
    var password = form["Password"].ToString();
    var confirmation = form["ConfirmPassword"].ToString();

    if (!string.Equals(password, confirmation, StringComparison.Ordinal))
        return Results.Redirect("/cuenta/registrar?error=mismatch");

    var result = await users.RegisterAsync(
        form["Email"].ToString(),
        form["DisplayName"].ToString(),
        password,
        http.RequestAborted);

    if (!result.Success || result.User is null)
    {
        var error = Uri.EscapeDataString(result.Error ?? "invalid");
        return Results.Redirect($"/cuenta/registrar?error={error}");
    }

    await SignInAsync(http, result.User);
    await MergeAnonymousProgressAsync(http, progress, result.User.Id);

    return Results.Redirect("/progreso");
});

app.MapPost("/auth/logout", async (HttpContext http) =>
{
    await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return Results.Redirect("/");
});

app.MapGet("/recompensas/tarjeta", async (
    HttpContext http,
    IAchievementService achievements) =>
{
    var identifier = http.User.FindFirstValue(ClaimTypes.NameIdentifier);
    if (!int.TryParse(identifier, out var userId))
        return Results.Redirect("/cuenta/ingresar");

    var summary = await achievements.EvaluateAsync($"user:{userId}", http.RequestAborted);
    if (!summary.Completed)
        return Results.Text("Todavía no completaste los 18 jefes.", "text/plain", Encoding.UTF8, 400);

    var name = http.User.FindFirstValue(ClaimTypes.Name) ?? "Invocador";
    var title = summary.Title ?? "Maestro de Terraria";
    var svg = BuildCompletionCard(name, title, summary, summary.UpdatedAtUtc ?? DateTime.UtcNow);

    return Results.File(Encoding.UTF8.GetBytes(svg), "image/svg+xml", "wikiterra-tarjeta.svg");
}).RequireAuthorization();

app.Run();

static async Task SignInAsync(HttpContext http, UserAccountDto account)
{
    var claims = new List<Claim>
    {
        new(ClaimTypes.NameIdentifier, account.Id.ToString()),
        new(ClaimTypes.Name, account.DisplayName),
        new(ClaimTypes.Email, account.Email)
    };

    var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);

    await http.SignInAsync(
        CookieAuthenticationDefaults.AuthenticationScheme,
        new ClaimsPrincipal(identity),
        new AuthenticationProperties
        {
            IsPersistent = true,
            ExpiresUtc = DateTimeOffset.UtcNow.AddDays(400)
        });
}

static async Task MergeAnonymousProgressAsync(HttpContext http, IProgressService progress, int userId)
{
    if (!http.Request.Cookies.TryGetValue("wikiterra_token", out var token)
        || string.IsNullOrWhiteSpace(token))
    {
        return;
    }

    var target = $"user:{userId}";
    if (string.Equals(token, target, StringComparison.Ordinal)) return;

    await progress.MergeAsync(token, target, http.RequestAborted);
    http.Response.Cookies.Delete("wikiterra_token");
}

static string BuildCompletionCard(
    string name, string title, RewardSummaryDto summary, DateTime completedAt)
{
    var displayName = name.Length > 34 ? name[..33] + "…" : name;
    var safeName = System.Net.WebUtility.HtmlEncode(displayName);
    var safeTitle = System.Net.WebUtility.HtmlEncode(title);
    var date = completedAt.ToLocalTime().ToString("dd/MM/yyyy");

    return $"""
<svg xmlns="http://www.w3.org/2000/svg" width="1200" height="630" viewBox="0 0 1200 630" role="img" aria-label="Tarjeta de finalización de WikiTerra">
  <defs>
    <linearGradient id="bg" x1="0" y1="0" x2="1" y2="1">
      <stop offset="0" stop-color="#241c18"/>
      <stop offset="0.55" stop-color="#14100e"/>
      <stop offset="1" stop-color="#1d1714"/>
    </linearGradient>
    <linearGradient id="gold" x1="0" y1="0" x2="1" y2="0">
      <stop offset="0" stop-color="#b8842c"/>
      <stop offset="0.5" stop-color="#e8b04b"/>
      <stop offset="1" stop-color="#b8842c"/>
    </linearGradient>
    <radialGradient id="glow" cx="0.5" cy="0.05" r="0.85">
      <stop offset="0" stop-color="#e8b04b" stop-opacity="0.2"/>
      <stop offset="1" stop-color="#e8b04b" stop-opacity="0"/>
    </radialGradient>
  </defs>

  <rect width="1200" height="630" fill="url(#bg)"/>
  <rect width="1200" height="630" fill="url(#glow)"/>
  <rect x="28" y="28" width="1144" height="574" rx="18" fill="none" stroke="url(#gold)" stroke-width="3"/>
  <rect x="46" y="46" width="1108" height="538" rx="12" fill="none" stroke="#3a2e26"/>

  <circle cx="120" cy="120" r="2" fill="#e8b04b" opacity="0.4"/>
  <circle cx="210" cy="480" r="2.5" fill="#e8b04b" opacity="0.25"/>
  <circle cx="1030" cy="150" r="2" fill="#e8b04b" opacity="0.35"/>
  <circle cx="980" cy="470" r="3" fill="#e8b04b" opacity="0.2"/>
  <circle cx="330" cy="90" r="1.8" fill="#f2e9dd" opacity="0.25"/>
  <circle cx="880" cy="90" r="1.8" fill="#f2e9dd" opacity="0.25"/>

  <text x="600" y="108" text-anchor="middle" fill="#e8b04b" font-family="'Courier New', monospace" font-size="18" letter-spacing="9">WIKITERRA</text>
  <text x="600" y="140" text-anchor="middle" fill="#a89a8c" font-family="'Courier New', monospace" font-size="12" letter-spacing="4">TARJETA DE FINALIZACIÓN</text>

  <circle cx="600" cy="200" r="34" fill="rgba(232,176,75,0.12)" stroke="#b8842c" stroke-width="1.5"/>
  <path d="M584 200 l11 12 l22 -26" fill="none" stroke="#e8b04b" stroke-width="4" stroke-linecap="round" stroke-linejoin="round"/>

  <text x="600" y="292" text-anchor="middle" fill="#f2e9dd" font-family="'Courier New', monospace" font-size="52">{safeName}</text>
  <text x="600" y="348" text-anchor="middle" fill="#57c98b" font-family="'Courier New', monospace" font-size="24" letter-spacing="2">{safeTitle}</text>

  <line x1="320" y1="390" x2="880" y2="390" stroke="#3a2e26" stroke-width="1"/>
  <line x1="470" y1="390" x2="730" y2="390" stroke="#b8842c" stroke-width="1.5"/>

  <text x="600" y="456" text-anchor="middle" fill="#e8b04b" font-family="'Courier New', monospace" font-size="34" letter-spacing="4">{summary.Defeated} / {summary.Total} JEFES</text>
  <text x="600" y="502" text-anchor="middle" fill="#a89a8c" font-family="'Courier New', monospace" font-size="19">Muertes registradas: {summary.TotalDeaths}</text>
  <text x="600" y="542" text-anchor="middle" fill="#86776b" font-family="'Courier New', monospace" font-size="17">Completado el {date}</text>

  <text x="600" y="596" text-anchor="middle" fill="#564437" font-family="'Courier New', monospace" font-size="11" letter-spacing="2">WIKI TERRA · PROYECTO FAN NO OFICIAL</text>
</svg>
""";
}
