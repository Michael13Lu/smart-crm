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

        // Rename Identity tables for clarity
        builder.Entity<ApplicationUser>().ToTable("Users");
    }
}
