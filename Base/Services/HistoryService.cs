using Base.DTOs.Schedule;
using Base.Extensions;
using Base.Interfaces;

namespace Base.Services;

public class HistoryService(IDataBase dataBase) : IHistoryService
{
    public StatisticsDto? GetPreviousRecord()
    {
        var lastRecord = dataBase.GetRows("SELECT * FROM History ORDER BY DateTime DESC LIMIT 2").LastOrDefault();
        if (lastRecord is null) return null;

        return GetRecord(lastRecord);
    }

    public StatisticsDto? GetLastRecord()
    {
        var lastRecord = dataBase.GetRows("SELECT * FROM History ORDER BY DateTime DESC LIMIT 1").SingleOrDefault();
        if (lastRecord is null) return null;

        return GetRecord(lastRecord);
    }

    public (double timeOn, double timeOff) GetStatistics(DateOnly from, DateOnly to)
    {
        if (to < from)
            throw new ArgumentException("'to' cannot be earlier than 'from'.", nameof(to));

        const string dateFormat = "yyyy-MM-dd HH:mm:ss";

        var rangeStart = from.ToDateTime(TimeOnly.MinValue);
        var rangeEnd = to.AddDays(1).ToDateTime(TimeOnly.MinValue);
        var now = DateTime.Now;
        var effectiveEnd = rangeEnd > now ? now : rangeEnd;

        if (effectiveEnd <= rangeStart)
            return (0.0, 0.0);

        // Load records up to effectiveEnd to preserve the last state before rangeStart
        var sql = $"SELECT * FROM History WHERE DateTime <= '{effectiveEnd.ToString(dateFormat)}' ORDER BY DateTime ASC";
        var records = dataBase.GetRows(sql).Select(GetRecord).ToList();

        // Determine initial power state at the start of the period
        var lastBefore = records.LastOrDefault(r => r.DateTime <= rangeStart);
        var isOn = lastBefore?.Status == Status.PowerOn;
        var segmentStart = rangeStart;
        var totalOnTime = TimeSpan.Zero;
        var totalOffTime = TimeSpan.Zero;

        // Accumulate ON or OFF duration across every state transition in the range
        foreach (var item in records.Where(r => r.DateTime > rangeStart && r.DateTime < effectiveEnd))
        {
            if (item.DateTime > segmentStart)
            {
                var elapsed = item.DateTime - segmentStart;
                if (isOn)
                    totalOnTime += elapsed;
                else
                    totalOffTime += elapsed;
            }

            segmentStart = item.DateTime;

            if (item.Status == Status.PowerOn)
                isOn = true;
            else if (item.Status == Status.Blackout)
                isOn = false;
        }

        // Add remaining duration up to the end of the effective range
        if (effectiveEnd > segmentStart)
        {
            var remaining = effectiveEnd - segmentStart;
            if (isOn)
                totalOnTime += remaining;
            else
                totalOffTime += remaining;
        }

        return (
            Math.Round(totalOnTime.TotalHours, 2),
            Math.Round(totalOffTime.TotalHours, 2)
        );
    }

    public void AddRecord(Status status)
    {
        var dateTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
        dataBase.Execute($"INSERT INTO History (DateTime, Status) VALUES ('{dateTime}', {(int)status})");
    }

    private static StatisticsDto GetRecord(Dictionary<string, string> record) =>
        new()
        {
            DateTime = record["DateTime"].ToDateTime(),
            Status = (Status)record["Status"].ToInt(),
        };
}
