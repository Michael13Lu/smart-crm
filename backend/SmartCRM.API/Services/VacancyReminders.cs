using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SmartCRM.Core.DTOs.Projects;
using SmartCRM.Core.Entities;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.API.Services;

/// <summary>
/// What the user has to do about his job applications by today: apply before the last day, an interview, asking again, his own next step.
/// Counted from the vacancy itself, so a changed date or status needs no reminder to be rewritten.
/// </summary>
public static class VacancyReminders
{
    /// <summary>The last day to apply is announced this many days ahead.</summary>
    private const int DeadlineAhead = 2;

    private static readonly VacancyStatus[] Over = [VacancyStatus.Accepted, VacancyStatus.Refused, VacancyStatus.Skipped];

    public static async Task<List<AgendaItemDto>> ForAsync(AppDbContext db, string userId, DateTime nowUtc) =>
        // One just found and not touched has no dates of the user's; there can be thousands of them
        (await db.Vacancies.AsNoTracking().Where(v => v.UserId == userId && !Over.Contains(v.Status) && (v.Status != VacancyStatus.New || v.AddedBy != VacancySearch.Author || v.Events.Count > 1)).ToListAsync())
        .SelectMany(v => For(v, IsraelTime.ToLocal(nowUtc))).ToList();

    /// <param name="now">The clock time in Israel.</param>
    public static IEnumerable<AgendaItemDto> For(Vacancy v, DateTime now)
    {
        if (Over.Contains(v.Status)) yield break;
        var today = DateOnly.FromDateTime(now);
        var (f, a) = (v.Facts, v.Application);

        if (v.Status is VacancyStatus.Considering or VacancyStatus.Preparing && !f.Closed && f.Deadline is { } last && last <= today.AddDays(DeadlineAhead))
            yield return Item("JobDeadline", last < today ? "The last day to apply has passed" : last == today ? "Last day to apply" : $"Apply before {last.ToString("d MMM", CultureInfo.InvariantCulture)}", last);

        var ahead = a.InterviewAt is { } at && at >= now;
        if (a.InterviewAt is { } interview)
        {
            var day = DateOnly.FromDateTime(interview);
            var time = interview.ToString("HH:mm", CultureInfo.InvariantCulture);
            if (ahead && day <= today.AddDays(1)) yield return Item("JobInterview", $"Interview {(day == today ? "today" : "tomorrow")} at {time}", day, interview);
            else if (!ahead && v.Status == VacancyStatus.Interview) yield return Item("JobInterview", "How did the interview go? Write it down and change the status", day, interview);
        }
        if (v.Status is VacancyStatus.Applied or VacancyStatus.Waiting or VacancyStatus.Interview or VacancyStatus.Test && !ahead && a.FollowUpOn is { } ask && ask <= today)
            yield return Item("JobFollowUp", "No answer yet: ask the employer", ask);
        if (f.NextStep is not null && f.NextStepOn is { } next && next <= today)
            yield return Item("JobNextStep", f.NextStep, next);

        AgendaItemDto Item(string kind, string title, DateOnly day, DateTime? moment = null) => new(
            kind, title, f.Company is null ? f.Title : $"{f.Title}, {f.Company}",
            // A day without a time stands at noon, so it is the same day in every nearby zone
            IsraelTime.ToUtc(moment ?? day.ToDateTime(new TimeOnly(12, 0))), moment is { } m ? m < now : day < today, null, null, null, v.Id);
    }
}
