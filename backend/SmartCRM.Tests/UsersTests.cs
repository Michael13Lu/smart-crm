using System.Net;

namespace SmartCRM.Tests;

public class UsersTests(CrmApp app) : IClassFixture<CrmApp>
{
    private static object NewUser(string email, string role = "Viewer", string password = "Start12345") =>
        new { email, fullName = "Test " + email.Split('@')[0], role, password };

    private async Task<(HttpClient admin, UserView user)> CreateUser(string email, string role = "Viewer")
    {
        var admin = await app.ClientFor(CrmApp.Admin);
        var res = await admin.PostJson("/api/users", NewUser(email, role));
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (admin, await res.Read<UserView>());
    }

    [Fact]
    public async Task Only_admins_can_manage_users()
    {
        foreach (var email in new[] { CrmApp.Manager, CrmApp.Viewer })
        {
            var client = await app.ClientFor(email);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/users")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostJson("/api/users", NewUser($"x.{Guid.NewGuid():N}@example.com", "Admin"))).StatusCode);
        }
    }

    [Fact]
    public async Task Admin_creates_a_user_who_can_sign_in_with_the_given_role()
    {
        var (_, user) = await CreateUser("new.manager@example.com", "Manager");
        Assert.Equal("Manager", user.Role);
        Assert.True(user.IsActive);

        var login = await app.LoginRaw("new.manager@example.com", "Start12345");
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [Fact]
    public async Task Create_rejects_duplicates_weak_passwords_and_unknown_roles()
    {
        var (admin, _) = await CreateUser("dup@example.com");
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostJson("/api/users", NewUser("DUP@example.com"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostJson("/api/users", NewUser("weak@example.com", password: "short"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostJson("/api/users", NewUser("nodigit@example.com", password: "lettersonly"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostJson("/api/users", NewUser("boss@example.com", role: "Boss"))).StatusCode);
    }

    [Fact]
    public async Task A_role_change_applies_to_an_existing_session_at_once()
    {
        var (admin, user) = await CreateUser("promote.me@example.com", "Viewer");
        var session = await app.ClientFor("promote.me@example.com", "Start12345");
        var project = new { title = "Role test order", currency = "USD" };

        Assert.Equal(HttpStatusCode.Forbidden, (await session.PostJson("/api/projects", project)).StatusCode);

        var changed = await admin.PutJson($"/api/users/{user.Id}", new { role = "Manager" });
        Assert.Equal("Manager", (await changed.Read<UserView>()).Role);

        // Same token as before, new rights
        Assert.Equal(HttpStatusCode.Created, (await session.PostJson("/api/projects", project)).StatusCode);

        await admin.PutJson($"/api/users/{user.Id}", new { role = "Viewer" });
        Assert.Equal(HttpStatusCode.Forbidden, (await session.PostJson("/api/projects", project)).StatusCode);
    }

    [Fact]
    public async Task A_disabled_user_is_signed_out_and_cannot_sign_in_until_enabled()
    {
        var (admin, user) = await CreateUser("disable.me@example.com", "Manager");
        var session = await app.ClientFor("disable.me@example.com", "Start12345");
        Assert.Equal(HttpStatusCode.OK, (await session.GetAsync("/api/auth/me")).StatusCode);

        var disabled = await admin.PutJson($"/api/users/{user.Id}", new { isActive = false });
        Assert.False((await disabled.Read<UserView>()).IsActive);

        Assert.Equal(HttpStatusCode.Unauthorized, (await session.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.LoginRaw("disable.me@example.com", "Start12345")).StatusCode);

        await admin.PutJson($"/api/users/{user.Id}", new { isActive = true });
        Assert.Equal(HttpStatusCode.OK, (await app.LoginRaw("disable.me@example.com", "Start12345")).StatusCode);
    }

    [Fact]
    public async Task An_admin_cannot_demote_or_disable_themselves()
    {
        // A second admin exists, so this is the self-protection rule, not the last-admin rule
        var (admin, _) = await CreateUser("second.admin@example.com", "Admin");
        var me = await (await admin.GetAsync("/api/auth/me")).Read<UserView>();

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutJson($"/api/users/{me.Id}", new { role = "Viewer" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutJson($"/api/users/{me.Id}", new { isActive = false })).StatusCode);

        var still = await (await admin.GetAsync("/api/auth/me")).Read<UserView>();
        Assert.Equal("Admin", still.Role);
        Assert.True(still.IsActive);
    }

    [Fact]
    public async Task Changing_an_unknown_user_returns_404()
    {
        var admin = await app.ClientFor(CrmApp.Admin);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PutJson("/api/users/no-such-id", new { role = "Viewer" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostJson("/api/users/no-such-id/password", new { password = "Fresh12345" })).StatusCode);
    }
}
