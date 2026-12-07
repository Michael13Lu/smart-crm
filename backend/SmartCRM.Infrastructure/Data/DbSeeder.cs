using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SmartCRM.Core.Domain;
using SmartCRM.Core.Entities;

namespace SmartCRM.Infrastructure.Data;

/// <summary>
/// How the database is initialised.
/// <para><b>DemoData</b> — public demo: demo users with the published password and sample data (local development).</para>
/// <para>Otherwise (production): no demo users; the first admin comes from AdminEmail/AdminPassword
/// (environment variables set by the owner, never committed), and leftover demo accounts are disabled.</para>
/// </summary>
public sealed record SeedOptions(bool DemoData, string? AdminEmail = null, string? AdminPassword = null, string? AdminName = null);

public static class DbSeeder
{
    public static readonly string[] Roles = ["Admin", "Manager", "Viewer"];

    /// <summary>Domain of the demo accounts whose password is published in the README.</summary>
    public const string DemoDomain = "@smartcrm.demo";

    public static async Task<IReadOnlyList<string>> SeedAsync(
        AppDbContext context,
        UserManager<ApplicationUser> userManager,
        RoleManager<IdentityRole> roleManager,
        SeedOptions options)
    {
        var notes = new List<string>();
        await context.Database.MigrateAsync();

        // Roles
        foreach (var role in Roles)
        {
            if (!await roleManager.RoleExistsAsync(role))
                await roleManager.CreateAsync(new IdentityRole(role));
        }

        if (!options.DemoData)
        {
            await SecureAsync(userManager, options, notes);
            await SyncRemindersAsync(context);
            return notes;
        }

        // Demo users (public password — local development / demo only)
        await EnsureUserAsync(userManager, new ApplicationUser
        {
            UserName = "admin@smartcrm.demo",
            Email = "admin@smartcrm.demo",
            FullName = "Alex Morgan",
            EmailConfirmed = true,
        }, "Demo@123!", "Admin");

        await EnsureUserAsync(userManager, new ApplicationUser
        {
            UserName = "sarah@smartcrm.demo",
            Email = "sarah@smartcrm.demo",
            FullName = "Sarah Chen",
            EmailConfirmed = true,
        }, "Demo@123!", "Manager");

        await EnsureUserAsync(userManager, new ApplicationUser
        {
            UserName = "james@smartcrm.demo",
            Email = "james@smartcrm.demo",
            FullName = "James Wilson",
            EmailConfirmed = true,
        }, "Demo@123!", "Manager");

        await EnsureUserAsync(userManager, new ApplicationUser
        {
            UserName = "emily@smartcrm.demo",
            Email = "emily@smartcrm.demo",
            FullName = "Emily Park",
            EmailConfirmed = true,
        }, "Demo@123!", "Viewer");

        // Seed demo data only if tables are empty
        if (!await context.Leads.AnyAsync())
            await SeedDemoDataAsync(context, userManager);

        // Demo projects only on the demo dataset (never on a personal database)
        if (!await context.Projects.AnyAsync() &&
            await context.Leads.AnyAsync(l => l.Email == "contact@acme.com"))
            await SeedDemoProjectsAsync(context, userManager);

        await SyncRemindersAsync(context);
        notes.Add("Demo mode: demo accounts and sample data are enabled.");
        return notes;
    }

    /// <summary>Production: disable demo accounts, create the owner's admin account from environment variables.</summary>
    private static async Task SecureAsync(UserManager<ApplicationUser> userManager, SeedOptions options, List<string> notes)
    {
        var demoUsers = userManager.Users.Where(u => u.Email!.EndsWith(DemoDomain) && u.IsActive).ToList();
        foreach (var u in demoUsers)
        {
            u.IsActive = false;
            await userManager.UpdateAsync(u);
            await userManager.UpdateSecurityStampAsync(u);
        }
        if (demoUsers.Count > 0) notes.Add($"Disabled {demoUsers.Count} demo account(s).");

        if (string.IsNullOrWhiteSpace(options.AdminEmail) || string.IsNullOrWhiteSpace(options.AdminPassword))
        {
            if (!userManager.Users.Any(u => u.IsActive))
                notes.Add("No active users: set ADMIN_EMAIL and ADMIN_PASSWORD to create the first admin.");
            return;
        }

        var email = options.AdminEmail.Trim();
        if (await userManager.FindByEmailAsync(email) is not null) return; // never overwrite an existing account

        var admin = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FullName = string.IsNullOrWhiteSpace(options.AdminName) ? email.Split('@')[0] : options.AdminName.Trim(),
            EmailConfirmed = true,
        };
        var result = await userManager.CreateAsync(admin, options.AdminPassword);
        if (!result.Succeeded)
        {
            // Never log the password itself — only why it was rejected.
            notes.Add("Admin account NOT created: " + string.Join("; ", result.Errors.Select(e => e.Description)));
            return;
        }
        await userManager.AddToRoleAsync(admin, "Admin");
        notes.Add($"Admin account created for {email}.");
    }

    /// <summary>Creates/updates reminders for all open projects. Idempotent — safe on every start.</summary>
    private static async Task SyncRemindersAsync(AppDbContext context)
    {
        var projects = await context.Projects
            .Include(p => p.Reminders)
            .Where(p => p.Status != ProjectStatus.Paid && p.Status != ProjectStatus.Lost)
            .ToListAsync();
        foreach (var p in projects)
        {
            var changes = ProjectWorkflow.SyncReminders(p, p.Reminders);
            context.Reminders.RemoveRange(changes.Removed);
            context.Reminders.AddRange(changes.Added);
        }
        await context.SaveChangesAsync();
    }

    private static async Task EnsureUserAsync(
        UserManager<ApplicationUser> userManager,
        ApplicationUser user,
        string password,
        string role)
    {
        var existing = await userManager.FindByEmailAsync(user.Email!);
        if (existing is null)
        {
            var result = await userManager.CreateAsync(user, password);
            if (result.Succeeded)
                await userManager.AddToRoleAsync(user, role);
        }
    }

    private static async Task SeedDemoDataAsync(
        AppDbContext context,
        UserManager<ApplicationUser> userManager)
    {
        var sarah = await userManager.FindByEmailAsync("sarah@smartcrm.demo");
        var james = await userManager.FindByEmailAsync("james@smartcrm.demo");
        var admin = await userManager.FindByEmailAsync("admin@smartcrm.demo");

        var leads = new List<Lead>
        {
            new() { Name = "Acme Corp", Email = "contact@acme.com", Phone = "+1 555-0100",
                Company = "Acme Corporation", Source = "Website", Status = LeadStatus.Qualified,
                AssignedToId = sarah!.Id, Notes = "Interested in enterprise plan. Follow up after Q2.",
                CreatedAt = DateTime.UtcNow.AddDays(-70), UpdatedAt = DateTime.UtcNow.AddDays(-30) },
            new() { Name = "Globex Inc", Email = "info@globex.com", Phone = "+1 555-0200",
                Company = "Globex Inc", Source = "Referral", Status = LeadStatus.Contacted,
                AssignedToId = james!.Id, Notes = "Spoke with CEO. Demo scheduled for next week.",
                CreatedAt = DateTime.UtcNow.AddDays(-57), UpdatedAt = DateTime.UtcNow.AddDays(-19) },
            new() { Name = "Initech Solutions", Email = "sales@initech.com",
                Company = "Initech Solutions", Source = "LinkedIn", Status = LeadStatus.New,
                CreatedAt = DateTime.UtcNow.AddDays(-44), UpdatedAt = DateTime.UtcNow.AddDays(-44) },
            new() { Name = "Pied Piper", Email = "richard@piedpiper.com",
                Company = "Pied Piper", Source = "Website", Status = LeadStatus.New,
                CreatedAt = DateTime.UtcNow.AddDays(-5), UpdatedAt = DateTime.UtcNow.AddDays(-5) },
        };

        await context.Leads.AddRangeAsync(leads);
        await context.SaveChangesAsync();

        var deals = new List<Deal>
        {
            new() { Title = "Acme Corp — Enterprise License", Value = 48000,
                Stage = DealStage.Negotiation, LeadId = leads[0].Id, AssignedToId = sarah.Id,
                ClosingDate = DateTime.UtcNow.AddDays(40), Notes = "Annual contract. Legal review in progress.",
                CreatedAt = DateTime.UtcNow.AddDays(-49), UpdatedAt = DateTime.UtcNow.AddDays(-8) },
            new() { Title = "Globex Inc — Starter Plan", Value = 12000,
                Stage = DealStage.Contacted, LeadId = leads[1].Id, AssignedToId = james.Id,
                ClosingDate = DateTime.UtcNow.AddDays(26),
                CreatedAt = DateTime.UtcNow.AddDays(-39), UpdatedAt = DateTime.UtcNow.AddDays(-15) },
            new() { Title = "Initech Solutions — Pro Plan", Value = 18000,
                Stage = DealStage.ClosedWon, LeadId = leads[2].Id, AssignedToId = sarah.Id,
                ClosingDate = DateTime.UtcNow.AddDays(-10),
                CreatedAt = DateTime.UtcNow.AddDays(-59), UpdatedAt = DateTime.UtcNow.AddDays(-10) },
        };

        await context.Deals.AddRangeAsync(deals);
        await context.SaveChangesAsync();

        var tasks = new List<TaskItem>
        {
            new() { Title = "Send contract to Acme Corp", Priority = TaskPriority.High,
                Status = Core.Entities.TaskStatus.InProgress, AssignedToId = sarah.Id,
                RelatedDealId = deals[0].Id, DueDate = DateTime.UtcNow.AddDays(5),
                Description = "Prepare and send the enterprise agreement for legal review." },
            new() { Title = "Schedule demo with Globex", Priority = TaskPriority.High,
                Status = Core.Entities.TaskStatus.Pending, AssignedToId = james.Id,
                RelatedLeadId = leads[1].Id, DueDate = DateTime.UtcNow.AddDays(2) },
            new() { Title = "Follow up with Pied Piper lead", Priority = TaskPriority.Medium,
                Status = Core.Entities.TaskStatus.Pending, AssignedToId = sarah.Id,
                RelatedLeadId = leads[3].Id, DueDate = DateTime.UtcNow.AddDays(8) },
        };

        await context.Tasks.AddRangeAsync(tasks);

        var activityLogs = new List<ActivityLog>
        {
            new() { Action = "Created lead", EntityType = EntityType.Lead,
                EntityId = leads[3].Id, EntityName = "Pied Piper", PerformedById = admin!.Id,
                CreatedAt = DateTime.UtcNow.AddDays(-5) },
            new() { Action = "Moved deal to Negotiation", EntityType = EntityType.Deal,
                EntityId = deals[0].Id, EntityName = deals[0].Title, PerformedById = sarah.Id,
                CreatedAt = DateTime.UtcNow.AddDays(-8) },
            new() { Action = "Deal closed (Won)", EntityType = EntityType.Deal,
                EntityId = deals[2].Id, EntityName = deals[2].Title, PerformedById = sarah.Id,
                CreatedAt = DateTime.UtcNow.AddDays(-10) },
        };

        await context.ActivityLogs.AddRangeAsync(activityLogs);
        await context.SaveChangesAsync();
    }

    private static async Task SeedDemoProjectsAsync(
        AppDbContext context,
        UserManager<ApplicationUser> userManager)
    {
        var admin = await userManager.FindByEmailAsync("admin@smartcrm.demo");
        var acme = await context.Leads.FirstAsync(l => l.Email == "contact@acme.com");
        var initech = await context.Leads.FirstOrDefaultAsync(l => l.Email == "sales@initech.com");
        var now = DateTime.UtcNow;

        var portal = new Project
        {
            OwnerId = admin!.Id,
            Title = "Acme — customer portal (Next.js + .NET)",
            Requirements = "Customer portal: login, order history, invoices as PDF, support tickets. Mobile-friendly.",
            ExpectedResult = "Portal deployed on the client's domain, with admin guide.",
            NextAction = "Finish invoices PDF and send a preview to the client",
            Technologies = "Next.js, ASP.NET Core, PostgreSQL",
            Status = ProjectStatus.InProgress,
            BidSentAt = now.AddDays(-29),
            PrepaymentStatus = PrepaymentStatus.Received,
            PrepaymentAmount = 6000,
            PaidAmount = 6000,
            Platform = "Direct",
            Currency = "ILS",
            HourlyRate = 220,
            ClientBudget = 30000,
            LeadId = acme.Id,
            EstimateApprovedAt = now.AddDays(-20),
            StartDate = now.AddDays(-18),
            DueDate = now.AddDays(25),
            ProgressPercent = 45,
            CreatedAt = now.AddDays(-30),
            UpdatedAt = now.AddDays(-1),
            EstimateItems =
            [
                new() { Title = "Discovery & spec", Hours = 8, SortOrder = 0 },
                new() { Title = "Auth & roles", Hours = 16, SortOrder = 1 },
                new() { Title = "Orders & invoices (PDF)", Hours = 40, SortOrder = 2 },
                new() { Title = "Support tickets", Hours = 24, SortOrder = 3 },
                new() { Title = "Deploy, QA, docs", Hours = 16, SortOrder = 4 },
            ],
            LogEntries =
            [
                new() { Type = LogEntryType.Meeting, Date = now.AddDays(-28), Summary = "Kick-off call: scope and priorities agreed", Hours = 1.5m, CreatedById = admin?.Id },
                new() { Type = LogEntryType.WorkReport, Date = now.AddDays(-18), Summary = "Spec written, repo and CI set up", Hours = 9, ProgressPercent = 10, CreatedById = admin?.Id },
                new() { Type = LogEntryType.WorkReport, Date = now.AddDays(-10), Summary = "Auth, roles and user management done", Hours = 18, ProgressPercent = 30, CreatedById = admin?.Id },
                new() { Type = LogEntryType.ChangeRequest, Date = now.AddDays(-6), Summary = "Client asked to add Hebrew (RTL) support", Details = "Not in the original estimate — to be priced separately.", CreatedById = admin?.Id },
                new() { Type = LogEntryType.WorkReport, Date = now.AddDays(-1), Summary = "Order history list and filters", Hours = 14, ProgressPercent = 45, CreatedById = admin?.Id },
            ],
        };
        portal.AgreedPrice = portal.EstimateItems.Sum(i => i.Hours) * portal.HourlyRate;

        var landing = new Project
        {
            OwnerId = admin!.Id,
            Title = "Initech — landing page + lead form",
            Requirements = "One-page site with lead form sent to CRM, SEO basics.",
            ExpectedResult = "Live landing page with the form connected to the CRM.",
            Status = ProjectStatus.Paid,
            Platform = "XPlace",
            BidSentAt = now.AddDays(-54),
            DeliveredAt = now.AddDays(-37),
            PaidAt = now.AddDays(-36),
            PaidAmount = 4800,
            Currency = "ILS",
            HourlyRate = 200,
            ClientBudget = 5000,
            AgreedPrice = 4800,
            LeadId = initech?.Id,
            EstimateApprovedAt = now.AddDays(-50),
            StartDate = now.AddDays(-48),
            DueDate = now.AddDays(-38),
            CompletedAt = now.AddDays(-36),
            ProgressPercent = 100,
            Retrospective = "Design rounds took longer than planned — next time include 2 revision rounds in the estimate.",
            CreatedAt = now.AddDays(-55),
            UpdatedAt = now.AddDays(-36),
            EstimateItems =
            [
                new() { Title = "Layout & responsive design", Hours = 10, SortOrder = 0 },
                new() { Title = "Lead form + CRM webhook", Hours = 8, SortOrder = 1 },
                new() { Title = "SEO & deploy", Hours = 6, SortOrder = 2 },
            ],
            LogEntries =
            [
                new() { Type = LogEntryType.WorkReport, Date = now.AddDays(-45), Summary = "Layout done, 2 design revisions", Hours = 15, ProgressPercent = 50, CreatedById = admin?.Id },
                new() { Type = LogEntryType.WorkReport, Date = now.AddDays(-39), Summary = "Form, webhook, SEO, deployed", Hours = 13, ProgressPercent = 100, CreatedById = admin?.Id },
            ],
        };

        var bid = new Project
        {
            OwnerId = admin!.Id,
            Title = "Globex — inventory dashboard",
            Requirements = "Internal dashboard for stock levels with alerts.",
            Status = ProjectStatus.BidSent,
            Platform = "Upwork",
            BidSentAt = now.AddDays(-3),
            NextAction = "Wait for the reply; follow up if silent",
            ClientBudgetMax = 18000,
            Currency = "ILS",
            HourlyRate = 220,
            ClientBudget = 15000,
            CreatedAt = now.AddDays(-3),
            UpdatedAt = now.AddDays(-3),
            LeadId = (await context.Leads.FirstOrDefaultAsync(l => l.Email == "info@globex.com"))?.Id,
        };

        context.Projects.AddRange(portal, landing, bid);
        await context.SaveChangesAsync();
    }
}
