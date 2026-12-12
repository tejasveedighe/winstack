using Microsoft.EntityFrameworkCore;
using WinStack.Data;
using WinStack.Models;

namespace WinStack.Services;

public record ActivityReport(List<Win> Timeline, Dictionary<DateOnly, int> Daily,
    int[] Hourly, Dictionary<string, int> Top);

public sealed class Statistics(IDbContextFactory<AppDbContext> factory)
{
    public async Task<Dictionary<Guid, string>> ChoicesAsync()
    {
        await using var db = factory.CreateDbContext();
        return await db.Stacks.OrderBy(s => s.Name).ToDictionaryAsync(s => s.Id, s => s.Name);
    }

    public async Task<ActivityReport> ReadAsync(Guid? stackId, TimeZoneInfo zone)
    {
        await using var db = factory.CreateDbContext();
        var timeline = await (from win in db.Wins.AsNoTracking()
                              join version in db.StackVersions on win.StackVersionId equals version.Id
                              join stack in db.Stacks on version.StackId equals stack.Id
                              where stackId == null || stack.Id == stackId
                              orderby win.CreatedAt, win.Id
                              select win).ToListAsync();
        var daily = new Dictionary<DateOnly, int>();
        var hours = new int[24];
        foreach (var win in timeline)
        {
            var local = TimeZoneInfo.ConvertTimeFromUtc(win.CreatedAt, zone);
            var date = DateOnly.FromDateTime(local);
            daily[date] = daily.GetValueOrDefault(date) + 1;
            hours[local.Hour]++;
        }
        var top = timeline.GroupBy(w => w.Description).OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key).Take(10).ToDictionary(g => g.Key, g => g.Count());
        return new(timeline, daily, hours, top);
    }
}
