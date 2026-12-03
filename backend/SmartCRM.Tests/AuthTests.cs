using System.Net;

namespace SmartCRM.Tests;

public class AuthTests(CrmApp app) : IClassFixture<CrmApp>
{
    [Fact]
    public async Task Health_is_ok()
    {
        var res = await app.CreateClient().GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
    }

    [Fact]
    public async Task Login_with_the_right_password_returns_a_token_and_role()
    {
        var res = await app.LoginRaw(CrmApp.Admin, CrmApp.DemoPassword);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var body = await res.Read<System.Text.Json.JsonElement>();
        Assert.False(string.IsNullOrEmpty(body.GetProperty("token").GetString()));
        Assert.Equal("Admin", body.GetProperty("role").GetString());
    }

    [Theory]
    [InlineData(CrmApp.Admin, "wrong-password-1")]
    [InlineData("nobody@example.com", CrmApp.DemoPassword)]
    public async Task Wrong_password_or_unknown_email_get_the_same_401(string email, string password)
    {
        var res = await app.LoginRaw(email, password);
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }

    [Fact]
    public async Task Five_wrong_passwords_lock_the_account_and_an_admin_reset_unlocks_it()
    {
        var admin = await app.ClientFor(CrmApp.Admin);
        var created = await (await admin.PostJson("/api/users", new
        {
            email = "lock.me@example.com", fullName = "Lock Me", role = "Viewer", password = "Start12345",
        })).Read<UserView>();

        for (var i = 0; i < 5; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await app.LoginRaw("lock.me@example.com", $"bad-{i}-guess")).StatusCode);

        // Locked: even the right password is refused for now
        Assert.Equal(HttpStatusCode.TooManyRequests, (await app.LoginRaw("lock.me@example.com", "Start12345")).StatusCode);

        var listed = (await (await admin.GetAsync("/api/users")).Read<List<UserView>>()).Single(u => u.Id == created.Id);
        Assert.True(listed.IsLockedOut);

        var reset = await admin.PostJson($"/api/users/{created.Id}/password", new { password = "Fresh12345" });
        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
        Assert.False((await reset.Read<UserView>()).IsLockedOut);
        Assert.Equal(HttpStatusCode.OK, (await app.LoginRaw("lock.me@example.com", "Fresh12345")).StatusCode);
    }

    [Fact]
    public async Task Requests_without_a_token_are_rejected()
    {
        var client = app.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/projects")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/users")).StatusCode);
    }

    [Fact]
    public async Task A_forged_token_is_rejected()
    {
        var client = app.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", "eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiJ4In0.c2lnbmF0dXJl");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
    }
}
