using Microsoft.EntityFrameworkCore;
using SmartCRM.Core.Entities;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.API.Services;

/// <summary>Writing down an application, shared by the site and the assistants' function. Nothing is sent from here.</summary>
public static class VacancyApplications
{
    /// <summary>Puts the application on the vacancy with lines for its history; the caller saves. Returns what is wrong, or null, and what changed.</summary>
    /// <param name="applied">The user has just sent it: the status becomes Applied.</param>
    public static async Task<(string? Error, List<string> Changed)> SetAsync(AppDbContext db, Vacancy v, VacancyApplication a, bool applied, string author, bool byUser, CancellationToken ct)
    {
        a = VacancyRules.Clean(a);
        if (VacancyRules.Check(a) is { } error) return (error, []);
        var before = v.Application;
        // The same CV keeps the name it was sent under, also after it was renamed or deleted
        if (a.CvId is null || a.CvId == before.CvId) a = a with { CvName = a.CvId is null ? null : before.CvName };
        else if (await db.JobCvs.Where(c => c.Id == a.CvId && c.UserId == v.UserId).Select(c => c.Name).FirstOrDefaultAsync(ct) is { } name) a = a with { CvName = name };
        else return ("This CV is not in the list any more. Choose another.", []);
        if (applied && a.AppliedOn is null) a = a with { AppliedOn = DateOnly.FromDateTime(IsraelTime.ToLocal(DateTime.UtcNow)) };
        a = a with { LetterBy = a.Letter is null ? null : a.Letter == before.Letter ? before.LetterBy : byUser ? null : author };

        var changed = VacancyRules.Changed(before with { CvId = null, LetterBy = null }, a with { CvId = null, LetterBy = null });
        if (changed.Count > 0) db.VacancyEvents.Add(VacancyRules.Note(v, VacancyEventKind.Changed, "application: " + string.Join(", ", changed), author, byUser));
        v.Application = a;
        // A new interview ahead moves an application that is still waiting to that stage
        var invited = a.InterviewAt is { } at && at != before.InterviewAt && at > IsraelTime.ToLocal(DateTime.UtcNow);
        VacancyStatus? next = invited && v.Status <= VacancyStatus.Waiting ? VacancyStatus.Interview : applied && v.Status is < VacancyStatus.Applied or VacancyStatus.Skipped ? VacancyStatus.Applied : null;
        if (next is { } status)
        {
            db.VacancyEvents.Add(VacancyRules.SetStatus(v, status, author, byUser));
            changed.Add("status");
        }
        return (null, changed);
    }
}
