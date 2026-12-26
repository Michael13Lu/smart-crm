using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using SmartCRM.Core.Entities;

namespace SmartCRM.Infrastructure.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<ApplicationUser>(options)
{
    public DbSet<Lead> Leads => Set<Lead>();
    public DbSet<Deal> Deals => Set<Deal>();
    public DbSet<TaskItem> Tasks => Set<TaskItem>();
    public DbSet<ActivityLog> ActivityLogs => Set<ActivityLog>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<EstimateItem> EstimateItems => Set<EstimateItem>();
    public DbSet<ProjectLogEntry> ProjectLogEntries => Set<ProjectLogEntry>();
    public DbSet<ProjectQuestion> ProjectQuestions => Set<ProjectQuestion>();
    public DbSet<ProjectResource> ProjectResources => Set<ProjectResource>();
    public DbSet<Reminder> Reminders => Set<Reminder>();
    public DbSet<WorkTimer> WorkTimers => Set<WorkTimer>();
    public DbSet<JobLead> JobLeads => Set<JobLead>();
    public DbSet<Prospect> Prospects => Set<Prospect>();
    public DbSet<ProspectGroup> ProspectGroups => Set<ProspectGroup>();
    public DbSet<ProspectContact> ProspectContacts => Set<ProspectContact>();
    public DbSet<ProspectMeeting> ProspectMeetings => Set<ProspectMeeting>();
    public DbSet<ProspectDraft> ProspectDrafts => Set<ProspectDraft>();
    public DbSet<ProspectTrait> ProspectTraits => Set<ProspectTrait>();
    public DbSet<ProspectTraitValue> ProspectTraitValues => Set<ProspectTraitValue>();
    public DbSet<TraitIdea> TraitIdeas => Set<TraitIdea>();
    public DbSet<TraitIdeaComment> TraitIdeaComments => Set<TraitIdeaComment>();
    public DbSet<Demo> Demos => Set<Demo>();
    public DbSet<ServiceOffer> ServiceOffers => Set<ServiceOffer>();
    public DbSet<PriceChange> PriceChanges => Set<PriceChange>();
    public DbSet<PlacesUsage> PlacesUsage => Set<PlacesUsage>();
    public DbSet<PlacesSettings> PlacesSettings => Set<PlacesSettings>();
    public DbSet<LeadSearchSettings> LeadSearchSettings => Set<LeadSearchSettings>();
    public DbSet<JobMailbox> JobMailboxes => Set<JobMailbox>();
    public DbSet<Note> Notes => Set<Note>();
    public DbSet<Board> Boards => Set<Board>();
    public DbSet<AccessToken> AccessTokens => Set<AccessToken>();
    public DbSet<AssistantCode> AssistantCodes => Set<AssistantCode>();
    public DbSet<AssistantAction> AssistantActions => Set<AssistantAction>();
    public DbSet<Discussion> Discussions => Set<Discussion>();
    public DbSet<DiscussionMessage> DiscussionMessages => Set<DiscussionMessage>();
    public DbSet<DiscussionRead> DiscussionReads => Set<DiscussionRead>();
    public DbSet<Vacancy> Vacancies => Set<Vacancy>();
    public DbSet<VacancyEvent> VacancyEvents => Set<VacancyEvent>();
    public DbSet<JobCv> JobCvs => Set<JobCv>();
    public DbSet<JobProfile> JobProfiles => Set<JobProfile>();
    public DbSet<JobSearchRun> JobSearchRuns => Set<JobSearchRun>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // Lead
        builder.Entity<Lead>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(200).IsRequired();
            e.Property(x => x.Email).HasMaxLength(300).IsRequired();
            e.Property(x => x.Status).HasConversion<string>();
            e.HasOne(x => x.AssignedTo)
             .WithMany(u => u.AssignedLeads)
             .HasForeignKey(x => x.AssignedToId)
             .OnDelete(DeleteBehavior.SetNull);
        });

        // Deal
        builder.Entity<Deal>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Title).HasMaxLength(300).IsRequired();
            e.Property(x => x.Value).HasPrecision(18, 2);
            e.Property(x => x.Stage).HasConversion<string>();
            e.HasOne(x => x.Lead)
             .WithMany(l => l.Deals)
             .HasForeignKey(x => x.LeadId)
             .OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.AssignedTo)
             .WithMany(u => u.AssignedDeals)
             .HasForeignKey(x => x.AssignedToId)
             .OnDelete(DeleteBehavior.SetNull);
        });

        // TaskItem
        builder.Entity<TaskItem>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Title).HasMaxLength(300).IsRequired();
            e.Property(x => x.Status).HasConversion<string>();
            e.Property(x => x.Priority).HasConversion<string>();
            e.HasOne(x => x.AssignedTo)
             .WithMany(u => u.AssignedTasks)
             .HasForeignKey(x => x.AssignedToId)
             .OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.RelatedLead)
             .WithMany(l => l.Tasks)
             .HasForeignKey(x => x.RelatedLeadId)
             .OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.RelatedDeal)
             .WithMany(d => d.Tasks)
             .HasForeignKey(x => x.RelatedDealId)
             .OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.RelatedProject)
             .WithMany(p => p.Tasks)
             .HasForeignKey(x => x.RelatedProjectId)
             .OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.RelatedProspect)
             .WithMany()
             .HasForeignKey(x => x.RelatedProspectId)
             .OnDelete(DeleteBehavior.SetNull);
        });

        // ActivityLog
        builder.Entity<ActivityLog>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Action).HasMaxLength(300).IsRequired();
            e.Property(x => x.EntityName).HasMaxLength(300).IsRequired();
            e.Property(x => x.EntityType).HasConversion<string>();
            e.HasOne(x => x.PerformedBy)
             .WithMany(u => u.ActivityLogs)
             .HasForeignKey(x => x.PerformedById)
             .OnDelete(DeleteBehavior.Restrict);
        });

        // Project (client order)
        builder.Entity<Project>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Title).HasMaxLength(300).IsRequired();
            e.Property(x => x.Platform).HasMaxLength(100);
            e.Property(x => x.ProjectUrl).HasMaxLength(1000);
            e.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.HourlyRate).HasPrecision(18, 2);
            e.Property(x => x.ClientBudget).HasPrecision(18, 2);
            e.Property(x => x.AgreedPrice).HasPrecision(18, 2);
            e.Property(x => x.ClientBudgetMax).HasPrecision(18, 2);
            e.Property(x => x.PrepaymentAmount).HasPrecision(18, 2);
            e.Property(x => x.PaidAmount).HasPrecision(18, 2);
            e.Property(x => x.PlannedHours).HasPrecision(10, 2);
            e.Property(x => x.PrepaymentStatus).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.NextAction).HasMaxLength(500);
            e.Property(x => x.Technologies).HasMaxLength(500);
            e.Ignore(x => x.IsEstimateLocked);
            e.Ignore(x => x.IsClosed);
            e.Ignore(x => x.IsWorkDone);
            e.HasIndex(x => x.Status);
            e.Property(x => x.OwnerId).IsRequired();
            e.HasIndex(x => new { x.OwnerId, x.UpdatedAt });
            e.HasOne(x => x.Owner).WithMany().HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Lead)
             .WithMany(l => l.Projects)
             .HasForeignKey(x => x.LeadId)
             .OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<EstimateItem>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Title).HasMaxLength(300).IsRequired();
            e.Property(x => x.Hours).HasPrecision(10, 2);
            e.Property(x => x.Rate).HasPrecision(18, 2);
            e.HasOne(x => x.Project)
             .WithMany(p => p.EstimateItems)
             .HasForeignKey(x => x.ProjectId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<ProjectLogEntry>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Summary).HasMaxLength(500).IsRequired();
            e.Property(x => x.Type).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Hours).HasPrecision(10, 2);
            e.Property(x => x.Amount).HasPrecision(12, 2);
            e.HasIndex(x => new { x.ProjectId, x.Date });
            e.HasOne(x => x.Project)
             .WithMany(p => p.LogEntries)
             .HasForeignKey(x => x.ProjectId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.CreatedBy)
             .WithMany()
             .HasForeignKey(x => x.CreatedById)
             .OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<ProjectQuestion>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Text).HasMaxLength(1000).IsRequired();
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.HasOne(x => x.Project)
             .WithMany(p => p.Questions)
             .HasForeignKey(x => x.ProjectId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<ProjectResource>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Title).HasMaxLength(200).IsRequired();
            e.Property(x => x.Url).HasMaxLength(1000);
            e.Property(x => x.Note).HasMaxLength(1000);
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
            e.HasOne(x => x.Project)
             .WithMany(p => p.Resources)
             .HasForeignKey(x => x.ProjectId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        // At most one reminder of each kind per project: moving a date updates it, never duplicates it.
        builder.Entity<Reminder>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(30);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => new { x.ProjectId, x.Kind }).IsUnique();
            e.HasIndex(x => new { x.Status, x.RemindAt });
            e.HasOne(x => x.Project)
             .WithMany(p => p.Reminders)
             .HasForeignKey(x => x.ProjectId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        // One running timer per user; it goes away with its project.
        builder.Entity<WorkTimer>(e =>
        {
            e.HasKey(x => x.UserId);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Project).WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
        });

        // Client search: listings found on freelance platforms
        // Prospect (outreach to local businesses)
        builder.Entity<Prospect>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(200).IsRequired();
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Country).HasMaxLength(100);
            e.Property(x => x.City).HasMaxLength(100);
            e.Property(x => x.Address).HasMaxLength(300);
            e.Property(x => x.Phone).HasMaxLength(50);
            e.Property(x => x.Website).HasMaxLength(500);
            e.Property(x => x.WebsiteState).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.WebsiteSearchNote).HasMaxLength(100);
            e.Property(x => x.Email).HasMaxLength(200);
            e.Property(x => x.SocialUrl).HasMaxLength(500);
            e.Property(x => x.Problem).HasMaxLength(1000);
            e.Property(x => x.Offer).HasMaxLength(1000);
            e.Property(x => x.ContactPerson).HasMaxLength(150);
            e.Property(x => x.Language).HasMaxLength(2);
            e.Property(x => x.Source).HasMaxLength(100);
            e.Property(x => x.Notes).HasMaxLength(4000);
            e.Property(x => x.AuditError).HasMaxLength(300);
            e.Property(x => x.Rating).HasPrecision(2, 1);
            e.Property(x => x.DoNotContactReason).HasMaxLength(300);
            e.Property(x => x.PlaceId).HasMaxLength(300);
            e.HasIndex(x => x.PlaceId).IsUnique().HasFilter("\"PlaceId\" IS NOT NULL");
            e.HasIndex(x => new { x.Status, x.NextContactAt });
            e.HasOne(x => x.Lead).WithMany().HasForeignKey(x => x.LeadId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.Group).WithMany(g => g.Prospects).HasForeignKey(x => x.GroupId).OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<ProspectDraft>(e =>
        {
            e.Property(x => x.Channel).HasMaxLength(20).IsRequired();
            e.Property(x => x.Language).HasMaxLength(2).IsRequired();
            e.Property(x => x.Text).HasMaxLength(ProspectDraft.MaxText).IsRequired();
            e.Property(x => x.AuthorName).HasMaxLength(100).IsRequired();
            e.HasIndex(x => new { x.ProspectId, x.Channel, x.AuthorName }).IsUnique();
            e.HasOne(x => x.Prospect).WithMany(p => p.Drafts).HasForeignKey(x => x.ProspectId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<ProspectTrait>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(ProspectTrait.MaxName).IsRequired();
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(10);
            e.HasIndex(x => x.GroupId);
            e.HasIndex(x => x.ProspectId);
            // A group's or a business's own characteristics go with it
            e.HasOne(x => x.Group).WithMany().HasForeignKey(x => x.GroupId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Prospect).WithMany().HasForeignKey(x => x.ProspectId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<ProspectTraitValue>(e =>
        {
            e.Property(x => x.Value).HasMaxLength(ProspectTraitValue.MaxValue).IsRequired();
            e.Property(x => x.UpdatedByName).HasMaxLength(100).IsRequired();
            e.Property(x => x.Source).HasMaxLength(ProspectTraitValue.MaxSource);
            e.HasIndex(x => new { x.ProspectId, x.TraitId }).IsUnique();
            e.HasIndex(x => x.TraitId);
            e.HasOne(x => x.Prospect).WithMany(p => p.TraitValues).HasForeignKey(x => x.ProspectId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Trait).WithMany(t => t.Values).HasForeignKey(x => x.TraitId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<TraitIdea>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(ProspectTrait.MaxName).IsRequired();
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(12);
            e.Property(x => x.Why).HasMaxLength(TraitIdea.MaxWhy);
            e.Property(x => x.HowToCheck).HasMaxLength(TraitIdea.MaxHowToCheck);
            e.Property(x => x.Reason).HasMaxLength(TraitIdea.MaxReason);
            e.Property(x => x.ProposedBy).HasMaxLength(TraitIdea.MaxBy).IsRequired();
            e.Property(x => x.DecidedBy).HasMaxLength(TraitIdea.MaxBy);
            e.HasIndex(x => x.GroupId);
            // A group's board goes with the group; an accepted card stays when its characteristic is deleted
            e.HasOne(x => x.Group).WithMany().HasForeignKey(x => x.GroupId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Trait).WithMany().HasForeignKey(x => x.TraitId).OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<TraitIdeaComment>(e =>
        {
            e.Property(x => x.Stance).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.Text).HasMaxLength(TraitIdeaComment.MaxText).IsRequired();
            e.Property(x => x.AuthorName).HasMaxLength(TraitIdea.MaxBy).IsRequired();
            e.HasIndex(x => x.IdeaId);
            e.HasOne(x => x.Idea).WithMany(i => i.Comments).HasForeignKey(x => x.IdeaId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<ProspectGroup>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(100).IsRequired();
            e.HasIndex(x => x.Name).IsUnique();
            e.Property(x => x.OfferHe).HasMaxLength(600);
            e.Property(x => x.OfferRu).HasMaxLength(600);
            e.Property(x => x.OfferEn).HasMaxLength(600);
            e.HasData(ProspectGroupDefaults.All);
        });

        // Example pages: a demo outlives its group (it moves to "any business"), so finished work is not lost
        builder.Entity<Demo>(e =>
        {
            e.Property(x => x.Title).HasMaxLength(Demo.MaxTitle).IsRequired();
            e.Property(x => x.Slug).HasMaxLength(Demo.MaxSlug).IsRequired();
            e.HasIndex(x => x.Slug).IsUnique();
            e.Property(x => x.Content).IsRequired();
            e.Property(x => x.UpdatedAt).IsConcurrencyToken(); // an assistant never changes a demo published a moment ago
            e.HasOne(x => x.Group).WithMany().HasForeignKey(x => x.GroupId).OnDelete(DeleteBehavior.SetNull);
        });

        // Quick notes (Inbox): private to their owner. Filing under a business does not tie the note's life to it:
        // when the business is deleted the note stays, back in the Inbox.
        builder.Entity<Note>(e =>
        {
            e.Property(x => x.UserId).IsRequired();
            e.Property(x => x.Text).HasMaxLength(10000);
            e.Property(x => x.Source).HasConversion<string>().HasMaxLength(15);
            e.Property(x => x.VoiceState).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.VoiceFileId).HasMaxLength(300);
            e.Property(x => x.VoiceError).HasMaxLength(300);
            e.Property(x => x.Topic).HasMaxLength(100);
            e.Ignore(x => x.InInbox);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Prospect).WithMany().HasForeignKey(x => x.ProspectId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => new { x.UserId, x.IsArchived, x.CreatedAt });
            e.HasIndex(x => new { x.UserId, x.ProspectId });
            e.HasIndex(x => x.VoiceState);
        });

        // Diagrams: private like notes; a deleted business leaves its diagrams, unfiled.
        builder.Entity<Board>(e =>
        {
            e.Property(x => x.UserId).IsRequired();
            e.Property(x => x.Title).HasMaxLength(150).IsRequired();
            e.Property(x => x.Data).IsRequired();
            e.Property(x => x.Topic).HasMaxLength(100);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Prospect).WithMany().HasForeignKey(x => x.ProspectId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => new { x.UserId, x.UpdatedAt });
            e.HasIndex(x => new { x.UserId, x.ProspectId });
        });

        // Keys for AI assistants (MCP): looked up by the hash of the key, gone with their owner.
        builder.Entity<AccessToken>(e =>
        {
            e.Property(x => x.UserId).IsRequired();
            e.Property(x => x.Name).HasMaxLength(60).IsRequired();
            e.Property(x => x.Hash).HasMaxLength(64).IsRequired();
            e.Property(x => x.Hint).HasMaxLength(8).IsRequired();
            e.HasIndex(x => x.Hash).IsUnique();
            e.HasIndex(x => x.UserId);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        // One-time codes of assistants that sign in through the site
        builder.Entity<AssistantCode>(e =>
        {
            e.Property(x => x.Hash).HasMaxLength(64).IsRequired();
            e.Property(x => x.CodeChallenge).HasMaxLength(43).IsRequired();
            e.HasIndex(x => x.Hash).IsUnique();
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        // Topics talked over by the user, the assistants and the developer: private to their owner, stay when a key is revoked
        builder.Entity<Discussion>(e =>
        {
            e.Property(x => x.UserId).IsRequired();
            e.Property(x => x.Title).HasMaxLength(Discussion.MaxTitle).IsRequired();
            e.Property(x => x.Place).HasMaxLength(Discussion.MaxPlace);
            e.Property(x => x.Summary).HasMaxLength(Discussion.MaxSummary);
            e.Property(x => x.SummaryBy).HasMaxLength(100);
            e.Property(x => x.Priority).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(10);
            e.HasIndex(x => new { x.UserId, x.LastMessageAt });
            e.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<DiscussionMessage>(e =>
        {
            e.Property(x => x.AuthorName).HasMaxLength(100).IsRequired();
            e.Property(x => x.Text).HasMaxLength(DiscussionMessage.MaxText).IsRequired();
            e.Property(x => x.Conclusion).HasConversion<string>().HasMaxLength(10);
            e.HasIndex(x => new { x.DiscussionId, x.CreatedAt });
            e.HasOne(x => x.Discussion).WithMany(x => x.Messages).HasForeignKey(x => x.DiscussionId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Token).WithMany().HasForeignKey(x => x.TokenId).OnDelete(DeleteBehavior.SetNull);
        });
        builder.Entity<DiscussionRead>(e =>
        {
            e.HasKey(x => new { x.DiscussionId, x.TokenId });
            e.HasOne<Discussion>().WithMany().HasForeignKey(x => x.DiscussionId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<AccessToken>().WithMany().HasForeignKey(x => x.TokenId).OnDelete(DeleteBehavior.Cascade);
        });

        // Find job: vacancies and search profiles, private to their owner
        builder.Entity<ApplicationUser>().Property(x => x.VacancyKeepDays).HasDefaultValue(30).HasSentinel(-1);
        builder.Entity<Vacancy>(e =>
        {
            e.Property(x => x.Facts).AsJson();
            e.Property(x => x.Analysis).AsJson().HasDefaultValueSql("'{}'::jsonb");
            e.Property(x => x.Reading).AsJson().HasDefaultValueSql("'{}'::jsonb");
            e.Property(x => x.Application).AsJson().HasDefaultValueSql("'{}'::jsonb");
            e.Property(x => x.Title).HasMaxLength(300).IsRequired();
            e.Property(x => x.Company).HasMaxLength(200);
            e.Property(x => x.UrlKey).HasMaxLength(400);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.AddedBy).HasMaxLength(100);
            e.HasIndex(x => new { x.UserId, x.UrlKey }).IsUnique();
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<VacancyEvent>(e =>
        {
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.Text).HasMaxLength(4000);
            e.Property(x => x.AuthorName).HasMaxLength(100);
            e.HasIndex(x => new { x.VacancyId, x.CreatedAt });
            e.HasOne(x => x.Vacancy).WithMany(x => x.Events).HasForeignKey(x => x.VacancyId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<JobCv>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(100).IsRequired();
            e.Property(x => x.FileName).HasMaxLength(200).IsRequired();
            e.HasIndex(x => x.UserId);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<JobProfile>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(100).IsRequired();
            e.Property(x => x.Criteria).AsJson();
            e.Property(x => x.Search).AsJson().HasDefaultValueSql("'{}'::jsonb");
            e.HasIndex(x => x.UserId);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<JobSearchRun>(e =>
        {
            e.Property(x => x.ProfileName).HasMaxLength(100);
            e.Property(x => x.Report).AsJson();
            e.HasIndex(x => new { x.UserId, x.StartedAt });
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        // What assistants changed through MCP. Stays when the key is revoked; goes with the user.
        builder.Entity<AssistantAction>(e =>
        {
            e.Property(x => x.UserId).IsRequired();
            e.Property(x => x.TokenName).HasMaxLength(60).IsRequired();
            e.Property(x => x.Tool).HasMaxLength(40).IsRequired();
            e.Property(x => x.ObjectType).HasMaxLength(20).IsRequired();
            e.Property(x => x.ObjectName).HasMaxLength(200).IsRequired();
            e.Property(x => x.Summary).HasMaxLength(300).IsRequired();
            e.Property(x => x.IdempotencyKey).HasMaxLength(100);
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
            e.HasIndex(x => new { x.TokenId, x.Tool, x.IdempotencyKey }).IsUnique().HasFilter("\"IdempotencyKey\" IS NOT NULL");
            e.HasOne(x => x.Token).WithMany().HasForeignKey(x => x.TokenId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        // The communication log of a business: goes away with the business.
        builder.Entity<ProspectContact>(e =>
        {
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.Outcome).HasConversion<string>().HasMaxLength(12);
            e.Property(x => x.Text).HasMaxLength(2000);
            e.Property(x => x.CreatedByName).HasMaxLength(150);
            e.Property(x => x.EditedByName).HasMaxLength(150);
            e.HasIndex(x => new { x.ProspectId, x.OccurredAt });
            e.HasOne(x => x.Prospect).WithMany(p => p.Contacts).HasForeignKey(x => x.ProspectId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<ProspectMeeting>(e =>
        {
            e.Property(x => x.State).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.Language).HasMaxLength(2);
            e.Property(x => x.Location).HasMaxLength(300);
            e.Property(x => x.Participants).HasMaxLength(300);
            e.Property(x => x.Goal).HasMaxLength(500);
            foreach (var text in new[] { "Facts", "Assumptions", "Intro", "Questions", "Offers", "Summary", "Agreements", "OpenQuestions", "Impressions" })
                e.Property(text).HasMaxLength(4000);
            e.Property(x => x.NextStep).HasMaxLength(500);
            e.HasIndex(x => new { x.State, x.StartsAt });
            e.HasOne(x => x.Prospect).WithMany(p => p.Meetings).HasForeignKey(x => x.ProspectId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<PlacesUsage>(e => e.HasKey(x => x.Day));
        builder.Entity<PlacesSettings>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
        });

        builder.Entity<ServiceOffer>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(150).IsRequired();
            e.Property(x => x.Description).HasMaxLength(1000);
            e.Property(x => x.Category).HasMaxLength(60);
            e.Property(x => x.PriceFrom).HasPrecision(12, 2);
            e.Property(x => x.PriceTo).HasPrecision(12, 2);
            e.Property(x => x.FirstPrice).HasPrecision(12, 2);
            e.Property(x => x.MonthlyFrom).HasPrecision(12, 2);
            e.Property(x => x.MonthlyTo).HasPrecision(12, 2);
            e.Property(x => x.HourlyRate).HasPrecision(12, 2);
            e.Property(x => x.HoursFrom).HasPrecision(6, 1);
            e.Property(x => x.HoursTo).HasPrecision(6, 1);
            e.Property(x => x.Currency).HasMaxLength(3);
            e.Property(x => x.Extras).HasMaxLength(500);
            e.Property(x => x.Terms).HasMaxLength(500);
            e.Property(x => x.Solves).HasMaxLength(200);
            e.HasData(ServiceOfferDefaults.All);
        });

        builder.Entity<PriceChange>(e =>
        {
            e.Property(x => x.OfferName).HasMaxLength(150);
            e.Property(x => x.AuthorName).HasMaxLength(100);
            e.Property(x => x.Field).HasMaxLength(30);
            e.HasIndex(x => x.CreatedAt);
        });

        builder.Entity<JobLead>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Source).HasMaxLength(50).IsRequired();
            e.Property(x => x.ExternalId).HasMaxLength(100).IsRequired();
            e.Property(x => x.Url).HasMaxLength(1000).IsRequired();
            e.Property(x => x.Title).HasMaxLength(300).IsRequired();
            e.Property(x => x.Description).HasMaxLength(4000);
            e.Property(x => x.Skills).HasMaxLength(1000);
            e.Property(x => x.FullText).HasMaxLength(15000);
            e.Property(x => x.Analysis).HasMaxLength(20000);
            e.Property(x => x.Letter).HasMaxLength(10000);
            e.Property(x => x.BudgetType).HasMaxLength(10);
            e.Property(x => x.Currency).HasMaxLength(3);
            e.Property(x => x.BudgetMin).HasPrecision(18, 2);
            e.Property(x => x.BudgetMax).HasPrecision(18, 2);
            e.Property(x => x.BudgetUsd).HasPrecision(18, 2);
            e.Property(x => x.AverageBid).HasPrecision(18, 2);
            e.Property(x => x.ScoreReasons).HasMaxLength(1000);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.ListingState).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.UserId).IsRequired();
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.UserId, x.Source, x.ExternalId }).IsUnique();
            e.HasIndex(x => new { x.UserId, x.Status, x.FoundAt });
            e.HasOne(x => x.Project).WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<LeadSearchSettings>(e =>
        {
            e.HasKey(x => x.UserId);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Skills).HasMaxLength(2000);
            e.Property(x => x.Keywords).HasMaxLength(2000);
            e.Property(x => x.StopWords).HasMaxLength(2000);
            e.Property(x => x.AnalysisModel).HasMaxLength(100);
            e.Property(x => x.AnalysisFallbackModel).HasMaxLength(100);
            e.Property(x => x.AnalysisProvider).HasMaxLength(20);
            e.Property(x => x.AnalysisFallbackProvider).HasMaxLength(20);
            e.Property(x => x.AnalysisLanguage).HasMaxLength(5);
            e.Property(x => x.MinBudgetUsd).HasPrecision(18, 2);
            e.Property(x => x.MinHourlyUsd).HasPrecision(18, 2);
            e.Property(x => x.LastRunSummary).HasMaxLength(500);
            e.Property(x => x.LastError).HasMaxLength(500);
        });

        builder.Entity<JobMailbox>(e =>
        {
            e.HasKey(x => x.UserId);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Address).HasMaxLength(254).IsRequired();
            e.Property(x => x.PasswordCipher).HasMaxLength(500).IsRequired();
            e.Property(x => x.LastResult).HasMaxLength(500);
            e.Property(x => x.LastError).HasMaxLength(500);
        });

        // Rename Identity tables for clarity
        builder.Entity<ApplicationUser>().ToTable("Users");
    }
}
