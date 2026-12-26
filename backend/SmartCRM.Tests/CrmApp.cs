using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using SmartCRM.API.Services;
using SmartCRM.Infrastructure.Data;

// The app reads its connection string from environment variables while it starts, so test classes
// (each with its own database) must not start in parallel.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace SmartCRM.Tests;

/// <summary>
/// Runs the real API (Development mode, demo data) against a fresh Postgres database
/// that is created for one test class and dropped afterwards.
/// Server: TEST_DB_CONNECTION, default localhost:5433 (local) — CI sets its own.
/// </summary>
public sealed class CrmApp : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string DemoPassword = "Demo@123!";
    public const string Admin = "admin@smartcrm.demo";
    public const string Manager = "sarah@smartcrm.demo";
    public const string Viewer = "emily@smartcrm.demo";

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _server;
    private readonly string _database = $"smartcrm_test_{Guid.NewGuid():N}";

    public CrmApp()
    {
        _server = Environment.GetEnvironmentVariable("TEST_DB_CONNECTION")
            ?? "Host=localhost;Port=5433;Username=postgres;Password=postgres";
        var cs = new NpgsqlConnectionStringBuilder(_server) { Database = _database }.ConnectionString;
        Environment.SetEnvironmentVariable("DATABASE_URL", null);
        Environment.SetEnvironmentVariable("ConnectionStrings__DefaultConnection", cs);
        Environment.SetEnvironmentVariable("TELEGRAM_DIGEST_WORKER", "false"); // tests call the digest directly
        Environment.SetEnvironmentVariable("LEAD_SEARCH_WORKER", "false");     // and the client search
        Environment.SetEnvironmentVariable("VACANCY_SEARCH_WORKER", "false");  // and the search for vacancies
        Environment.SetEnvironmentVariable("NOTE_VOICE_WORKER", "false");      // and the voice transcription
        // A throwaway key for the mailbox passwords of this test run
        Environment.SetEnvironmentVariable("MAIL_SECRET_KEY", Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)));
    }

    /// <summary>Records what the bot would send instead of calling Telegram.</summary>
    public FakeTelegram Telegram { get; } = new();

    /// <summary>Listings the client search "finds" instead of calling Freelancer.com.</summary>
    public FakeJobFeed Feed { get; } = new();

    /// <summary>What the job boards of Find job "answer".</summary>
    public FakeVacancyBoards Boards { get; } = new();

    /// <summary>What the web search "finds"; off until a test switches it on.</summary>
    public FakeWebSearch Web { get; } = new();

    /// <summary>Job-alert emails the mailbox "has" instead of Gmail.</summary>
    public FakeMailbox Mailbox { get; } = new();

    /// <summary>Websites the outreach check "opens" instead of the internet.</summary>
    public FakeSiteFetcher Sites { get; } = new();

    /// <summary>Businesses a Google Places search "finds" instead of calling Google.</summary>
    public FakePlaces Places { get; } = new();

    /// <summary>The "check the order" models instead of Groq (the default provider)…</summary>
    public FakeJobAnalyzer Analyzer { get; } = new();

    /// <summary>…and instead of Gemini.</summary>
    public FakeJobAnalyzer Gemini { get; } = FakeJobAnalyzer.ForGemini();

    /// <summary>The speech model that turns voice notes into text instead of Groq.</summary>
    public FakeSpeech Speech { get; } = new();

    /// <summary>The register of cities and streets instead of data.gov.il.</summary>
    public FakeAddressSource Addresses { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IPlacesClient>();
            services.AddSingleton<IPlacesClient>(Places);
            services.AddSingleton<ITelegramClient>(Telegram);
            services.RemoveAll<IJobFeed>();
            services.AddSingleton<IJobFeed>(Feed);
            services.RemoveAll<IVacancyFetcher>();
            services.AddSingleton<IVacancyFetcher>(Boards);
            services.RemoveAll<IWebSearch>();
            services.AddSingleton<IWebSearch>(Web);
            services.RemoveAll<IMailboxReader>();
            services.AddSingleton<IMailboxReader>(Mailbox);
            services.RemoveAll<ISiteFetcher>();
            services.AddSingleton<ISiteFetcher>(Sites);
            services.RemoveAll<IAddressSource>();
            services.AddSingleton<IAddressSource>(Addresses);
            services.RemoveAll<ISpeechToText>();
            services.AddSingleton<ISpeechToText>(Speech);
            services.RemoveAll<IJobAnalyzer>();
            services.AddSingleton<IJobAnalyzer>(Analyzer);
            services.AddSingleton<IJobAnalyzer>(Gemini);
        });

    /// <summary>Starts the app: migrations and demo seed run on start.</summary>
    public Task InitializeAsync()
    {
        _ = Server;
        return Task.CompletedTask;
    }

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
        NpgsqlConnection.ClearAllPools();
        await using var conn = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(_server) { Database = "postgres" }.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{_database}\" WITH (FORCE)", conn);
        await cmd.ExecuteNonQueryAsync();
    }

    public Task<HttpResponseMessage> LoginRaw(string email, string password) =>
        CreateClient().PostAsJsonAsync("/api/auth/login", new { email, password });

    /// <summary>Direct database access for arranging a test (e.g. moving a timer back in time).</summary>
    public async Task WithDb(Func<AppDbContext, Task> action)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await action(db);
        await db.SaveChangesAsync();
    }

    /// <summary>The id of a demo user.</summary>
    public async Task<string> UserId(string email)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Users.Where(u => u.Email == email).Select(u => u.Id).SingleAsync();
    }

    /// <summary>A client signed in as the given user.</summary>
    public async Task<HttpClient> ClientFor(string email, string password = DemoPassword)
    {
        var res = await LoginRaw(email, password);
        res.EnsureSuccessStatusCode();
        var body = await res.Content.ReadFromJsonAsync<JsonElement>(Json);
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body.GetProperty("token").GetString());
        return client;
    }
}

public static class HttpExtensions
{
    public static async Task<T> Read<T>(this HttpResponseMessage res) =>
        (await res.Content.ReadFromJsonAsync<T>(CrmApp.Json))!;

    public static Task<HttpResponseMessage> PostJson(this HttpClient c, string url, object body) =>
        c.PostAsJsonAsync(url, body, CrmApp.Json);

    public static Task<HttpResponseMessage> PutJson(this HttpClient c, string url, object body) =>
        c.PutAsJsonAsync(url, body, CrmApp.Json);

    public static Task<HttpResponseMessage> PatchJson(this HttpClient c, string url, object body) =>
        c.PatchAsJsonAsync(url, body, CrmApp.Json);
}
