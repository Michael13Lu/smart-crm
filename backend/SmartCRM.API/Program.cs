using Microsoft.AspNetCore.Identity;
using SmartCRM.API.Extensions;
using SmartCRM.Core.Entities;
using SmartCRM.Infrastructure.Data;

var builder = WebApplication.CreateBuilder(args);

// ── Hosting: override connection string from DATABASE_URL env var ──
// Tolerate copy-paste noise: take the postgres:// link out of whatever was pasted
// (spaces, quotes, "psql '…'", "DATABASE_URL=…" from a .env snippet).
var rawDatabaseUrl = Environment.GetEnvironmentVariable("DATABASE_URL");
var databaseUrl = string.IsNullOrWhiteSpace(rawDatabaseUrl)
    ? null
    : System.Text.RegularExpressions.Regex.Match(rawDatabaseUrl, @"postgres(?:ql)?://[^\s'""]+").Value;
if (!string.IsNullOrWhiteSpace(rawDatabaseUrl) && string.IsNullOrEmpty(databaseUrl))
    throw new InvalidOperationException(
        "DATABASE_URL does not contain a postgresql://… link. Paste the connection string from the database provider.");
if (string.IsNullOrEmpty(databaseUrl) && !builder.Environment.IsDevelopment()
    && (builder.Configuration.GetConnectionString("DefaultConnection") ?? "").Contains("localhost"))
    throw new InvalidOperationException("DATABASE_URL is not set. Add the Postgres connection string in the hosting dashboard.");
if (!string.IsNullOrEmpty(databaseUrl))
{
    if (databaseUrl.Contains(":****") || databaseUrl.Contains(":…@"))
        throw new InvalidOperationException("DATABASE_URL contains a masked password. Copy it with the provider's copy button.");
    // Neon / Railway / Render give postgresql://user:password@host[:port]/db[?sslmode=require]
    var uri = new Uri(databaseUrl);
    var userInfo = uri.UserInfo.Split(':', 2);
    var connStr = new Npgsql.NpgsqlConnectionStringBuilder
    {
        Host = uri.Host,
        Port = uri.Port > 0 ? uri.Port : 5432,
        Database = uri.AbsolutePath.TrimStart('/'),
        Username = Uri.UnescapeDataString(userInfo[0]),
        Password = userInfo.Length > 1 ? Uri.UnescapeDataString(userInfo[1]) : null,
        // TLS required unless the URL explicitly says otherwise (e.g. ?sslmode=disable for a local database)
        SslMode = uri.Query.Contains("sslmode=disable", StringComparison.OrdinalIgnoreCase)
            ? Npgsql.SslMode.Disable : Npgsql.SslMode.Require,
    }.ConnectionString;
    builder.Configuration["ConnectionStrings:DefaultConnection"] = connStr;
}

// ── Railway: override JWT secret from env var ─────────────────
var jwtSecret = Environment.GetEnvironmentVariable("JWT_SECRET");
if (!string.IsNullOrEmpty(jwtSecret))
    builder.Configuration["Jwt:Secret"] = jwtSecret;

// ── Security: never run outside Development with the sample JWT secret from appsettings ──
var demoMode = builder.Environment.IsDevelopment()
    || string.Equals(Environment.GetEnvironmentVariable("SEED_DEMO_DATA"), "true", StringComparison.OrdinalIgnoreCase);
if (!builder.Environment.IsDevelopment())
{
    var secret = builder.Configuration["Jwt:Secret"] ?? "";
    if (secret.Contains("ChangeInProduction") || secret.Length < 32)
        throw new InvalidOperationException("Set a strong JWT_SECRET (32+ characters) before running in production.");
}

// ── Services ──────────────────────────────────────────────────
builder.Services.AddDatabase(builder.Configuration);
builder.Services.AddIdentityWithRoles();
builder.Services.AddJwtAuthentication(builder.Configuration);
builder.Services.AddRepositories();

// ── Telegram: morning digest and linking (off unless TELEGRAM_BOT_TOKEN is set) ──
// (60 s: a voice message of up to 20 MB is downloaded through it)
builder.Services.AddHttpClient<SmartCRM.API.Services.ITelegramClient, SmartCRM.API.Services.TelegramClient>(c => c.Timeout = TimeSpan.FromSeconds(60));
// Notes (Inbox): voice messages sent to the bot are turned into text by Groq's Whisper (same GROQ_API_KEY)
builder.Services.AddHttpClient<SmartCRM.API.Services.ISpeechToText, SmartCRM.API.Services.GroqSpeechToText>(c => c.Timeout = TimeSpan.FromSeconds(120));
builder.Services.AddSingleton<SmartCRM.API.Services.NoteVoiceQueue>();
builder.Services.AddScoped<SmartCRM.API.Services.NoteVoice>();
if (!string.Equals(Environment.GetEnvironmentVariable("NOTE_VOICE_WORKER"), "false", StringComparison.OrdinalIgnoreCase))
    builder.Services.AddHostedService<SmartCRM.API.Services.NoteVoiceWorker>();
// "Check the order": a language model through Groq (default) or Gemini, only on the user's click
// (each provider is off unless its key, GROQ_API_KEY or GEMINI_API_KEY, is set)
builder.Services.AddHttpClient<SmartCRM.API.Services.GroqJobAnalyzer>(c => c.Timeout = TimeSpan.FromSeconds(90));
builder.Services.AddHttpClient<SmartCRM.API.Services.GeminiJobAnalyzer>(c => c.Timeout = TimeSpan.FromSeconds(90));
builder.Services.AddTransient<SmartCRM.API.Services.IJobAnalyzer>(sp => sp.GetRequiredService<SmartCRM.API.Services.GroqJobAnalyzer>());
builder.Services.AddTransient<SmartCRM.API.Services.IJobAnalyzer>(sp => sp.GetRequiredService<SmartCRM.API.Services.GeminiJobAnalyzer>());
builder.Services.AddScoped<SmartCRM.API.Services.JobAnalyzers>();
builder.Services.AddScoped<SmartCRM.API.Services.DiscussionAdvisers>();
builder.Services.AddScoped<SmartCRM.API.Services.DigestService>();
if (!string.Equals(Environment.GetEnvironmentVariable("TELEGRAM_DIGEST_WORKER"), "false", StringComparison.OrdinalIgnoreCase))
    builder.Services.AddHostedService<SmartCRM.API.Services.DigestWorker>();

// ── Client search: open listings from freelance platforms (Freelancer.com public API, no token) ──
// ── and remote job boards with free public feeds (contract and freelance openings only) ──
static void JobFeedClient(HttpClient c)
{
    c.Timeout = TimeSpan.FromSeconds(30);
    c.DefaultRequestHeaders.UserAgent.ParseAdd("SmartCRM/1.0");
}
builder.Services.AddHttpClient<SmartCRM.API.Services.IJobFeed, SmartCRM.API.Services.FreelancerFeed>(JobFeedClient);
builder.Services.AddHttpClient<SmartCRM.API.Services.IJobFeed, SmartCRM.API.Services.HimalayasFeed>(JobFeedClient);
builder.Services.AddHttpClient<SmartCRM.API.Services.IJobFeed, SmartCRM.API.Services.JobicyFeed>(JobFeedClient);
builder.Services.AddHttpClient<SmartCRM.API.Services.IJobFeed, SmartCRM.API.Services.WeWorkRemotelyFeed>(JobFeedClient);
builder.Services.AddHttpClient<SmartCRM.API.Services.IJobFeed, SmartCRM.API.Services.HackerNewsFeed>(JobFeedClient);
// Each user's own job-alert mailbox (IMAP, read-only); app passwords encrypted with MAIL_SECRET_KEY from the environment
builder.Services.AddSingleton<SmartCRM.API.Services.SecretBox>();
builder.Services.AddSingleton<SmartCRM.API.Services.IMailboxReader, SmartCRM.API.Services.ImapMailboxReader>();
builder.Services.AddScoped<SmartCRM.API.Services.JobMailService>();
builder.Services.AddScoped<SmartCRM.API.Services.LeadSearchService>();
if (!string.Equals(Environment.GetEnvironmentVariable("LEAD_SEARCH_WORKER"), "false", StringComparison.OrdinalIgnoreCase))
    builder.Services.AddHostedService<SmartCRM.API.Services.LeadSearchWorker>();

// ── Find job: vacancies from job boards that allow it and from job alert emails, by each profile's own schedule ──
builder.Services.AddHttpClient<SmartCRM.API.Services.IVacancyFetcher, SmartCRM.API.Services.VacancyFetcher>(c =>
{
    JobFeedClient(c);
    c.MaxResponseContentBufferSize = 10_000_000;
});
builder.Services.AddSingleton<SmartCRM.API.Services.VacancyFeeds>();
// The web search, off until TAVILY_API_KEY is set
builder.Services.AddHttpClient(nameof(SmartCRM.API.Services.TavilySearch), c => c.Timeout = TimeSpan.FromSeconds(25));
builder.Services.AddSingleton<SmartCRM.API.Services.IWebSearch>(s => new SmartCRM.API.Services.TavilySearch(s.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(SmartCRM.API.Services.TavilySearch))));
builder.Services.AddSingleton<SmartCRM.API.Services.WebVacancies>();
builder.Services.AddMemoryCache();
builder.Services.AddScoped<SmartCRM.API.Services.VacancyShelf>();
builder.Services.AddScoped<SmartCRM.API.Services.VacancyMail>();
builder.Services.AddScoped<SmartCRM.API.Services.VacancyReader>();
builder.Services.AddScoped<SmartCRM.API.Services.VacancySearch>();
if (!string.Equals(Environment.GetEnvironmentVariable("VACANCY_SEARCH_WORKER"), "false", StringComparison.OrdinalIgnoreCase))
{
    builder.Services.AddHostedService<SmartCRM.API.Services.VacancySearchWorker>();
    builder.Services.AddHostedService<SmartCRM.API.Services.VacancyReadWorker>();
}

// ── The free Render service must not fall asleep (only there: elsewhere RENDER_EXTERNAL_URL is not set) ──
if (Uri.TryCreate(Environment.GetEnvironmentVariable("RENDER_EXTERNAL_URL"), UriKind.Absolute, out var ownAddress))
    builder.Services.AddHostedService(sp => new SmartCRM.API.Services.KeepAwakeWorker(
        new HttpClient { Timeout = TimeSpan.FromSeconds(60) }, new Uri(ownAddress, "/health"),
        SmartCRM.API.Services.KeepAwakeWorker.Every,
        sp.GetRequiredService<ILogger<SmartCRM.API.Services.KeepAwakeWorker>>()));

// ── Outreach: website check of local businesses (public addresses only) ──
builder.Services.AddHttpClient<SmartCRM.API.Services.ISiteFetcher, SmartCRM.API.Services.SiteFetcher>(c =>
{
    c.Timeout = TimeSpan.FromSeconds(15);
    c.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; SmartCRM site check)");
}).ConfigurePrimaryHttpMessageHandler(SmartCRM.API.Services.SiteFetcher.CreateHandler);
builder.Services.AddScoped<SmartCRM.API.Services.SiteAuditor>();

// ── Outreach: Google Places search (off unless GOOGLE_PLACES_API_KEY is set; only place IDs are stored) ──
builder.Services.AddScoped<SmartCRM.API.Services.PlacesBudget>();
if (builder.Environment.IsDevelopment()
    && string.Equals(Environment.GetEnvironmentVariable("PLACES_DEMO"), "true", StringComparison.OrdinalIgnoreCase))
    builder.Services.AddSingleton<SmartCRM.API.Services.IPlacesClient, SmartCRM.API.Services.DemoPlacesClient>();
else
    builder.Services.AddHttpClient<SmartCRM.API.Services.IPlacesClient, SmartCRM.API.Services.GooglePlacesClient>(c =>
        c.Timeout = TimeSpan.FromSeconds(20));

// ── Business form: city and street suggestions from Israel's open data (data.gov.il, free, no key) ──
builder.Services.AddHttpClient(SmartCRM.API.Services.GovIlAddressSource.ClientName, c =>
{
    c.Timeout = TimeSpan.FromSeconds(20);
    c.DefaultRequestHeaders.UserAgent.ParseAdd("SmartCRM/1.0");
});
builder.Services.AddSingleton<SmartCRM.API.Services.IAddressSource, SmartCRM.API.Services.GovIlAddressSource>();
builder.Services.AddSingleton<SmartCRM.API.Services.AddressBook>();
// Other countries: cities with 5,000+ people from GeoNames (CC BY 4.0), bundled with the server
builder.Services.AddSingleton<SmartCRM.API.Services.WorldCities>();

// Assistants that sign in through the site instead of a key (ChatGPT)
builder.Services.AddSingleton<SmartCRM.API.Services.AssistantOAuth>();

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        // Accept and return enums as strings (e.g. "New", "ClosedWon")
        options.JsonSerializerOptions.Converters.Add(
            new System.Text.Json.Serialization.JsonStringEnumConverter());
    });
builder.Services.AddOpenApi();

// ── CORS: allow frontend origin ───────────────────────────────
var frontendOrigin = Environment.GetEnvironmentVariable("FRONTEND_URL") ?? "http://localhost:3000";
builder.Services.AddCors(options =>
{
    options.AddPolicy("Frontend", policy =>
        policy.WithOrigins(
                frontendOrigin,
                "http://localhost:3000",
                "https://localhost:3000",
                "https://frontend-peach-mu-96.vercel.app")
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials());
});

// ── Pipeline ──────────────────────────────────────────────────
var app = builder.Build();

if (app.Environment.IsDevelopment())
    app.MapOpenApi();

app.UseCors("Frontend");
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

// ── Seed ──────────────────────────────────────────────────────
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
    var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();

    try
    {
        var notes = await DbSeeder.SeedAsync(db, userManager, roleManager, new SeedOptions(
            DemoData: demoMode,
            AdminEmail: Environment.GetEnvironmentVariable("ADMIN_EMAIL"),
            AdminPassword: Environment.GetEnvironmentVariable("ADMIN_PASSWORD"),
            AdminName: Environment.GetEnvironmentVariable("ADMIN_NAME")));
        foreach (var note in notes) app.Logger.LogWarning("Seed: {Note}", note);
        app.Logger.LogInformation("✅ Database initialized successfully");
    }
    catch (Exception ex)
    {
        app.Logger.LogError(ex, "❌ Database initialization failed");
        // In production a service without its database must not report itself healthy: fail the deploy instead.
        if (!app.Environment.IsDevelopment()) throw;
    }
}

// ── Telegram webhook: Render gives the public address in RENDER_EXTERNAL_URL ──
var publicUrl = Environment.GetEnvironmentVariable("PUBLIC_API_URL") ?? Environment.GetEnvironmentVariable("RENDER_EXTERNAL_URL");
var telegramClient = app.Services.GetRequiredService<SmartCRM.API.Services.ITelegramClient>();
if (telegramClient.IsConfigured && !string.IsNullOrEmpty(publicUrl))
{
    var ok = await telegramClient.SetWebhookAsync($"{publicUrl.TrimEnd('/')}/api/telegram/webhook",
        SmartCRM.API.Services.TelegramClient.WebhookSecret(app.Configuration["Jwt:Secret"] ?? ""));
    app.Logger.LogInformation("Telegram webhook {Result}", ok ? "registered" : "NOT registered");
}

app.Run();

// Lets the integration tests start the app (WebApplicationFactory<Program>).
public partial class Program;
