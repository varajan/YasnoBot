namespace Base.Extensions;

public static class DateTimeExtensions
{
    public static int TillNextMinute(this DateTime dateTime)
    {
        var nextMinute = dateTime.AddMinutes(1).AddSeconds(-dateTime.Second).AddMilliseconds(-dateTime.Millisecond);
        int delay = (int)(nextMinute - dateTime).TotalMilliseconds;

        return delay;
    }

    public static string GetTimeDifference(this DateTime dateFrom, DateTime? dateTo = null)
    {
        var diff = (dateFrom - (dateTo ?? DateTime.Now)).Duration();
        var totalHours = (int)diff.TotalHours;

        var months = totalHours / (24 * 30);
        var remainingAfterMonths = totalHours % (24 * 30);
        var days = remainingAfterMonths / 24;
        var hours = remainingAfterMonths % 24;
        var minutes = diff.Minutes;

        var parts = new List<string>();

        if (months > 0)
            parts.Add($"{months} {GetDeclension(months, "місяць", "місяці", "місяців")}");

        if (days > 0)
            parts.Add($"{days} {GetDeclension(days, "день", "дні", "днів")}");

        if (hours > 0)
            parts.Add($"{hours} {GetDeclension(hours, "годину", "години", "годин")}");

        if (minutes > 0)
            parts.Add($"{minutes} {GetDeclension(minutes, "хвилину", "хвилини", "хвилин")}");

        return parts.Count > 0 ? string.Join(", ", parts) : "менше хвилини";
    }

    public static string FormatHours(this double hours)
    {
        if (double.IsNaN(hours) || double.IsInfinity(hours) || hours <= 0)
            return "менше хвилини";

        var span = TimeSpan.FromHours(hours);
        var totalHours = (int)span.TotalHours;
        var minutes = span.Minutes;

        var months = totalHours / (24 * 30);
        var remainingAfterMonths = totalHours % (24 * 30);
        var days = remainingAfterMonths / 24;
        var remainingHours = remainingAfterMonths % 24;

        var parts = new List<string>();

        if (months > 0)
            parts.Add($"{months} {GetDeclension(months, "місяць", "місяці", "місяців")}");

        if (days > 0)
            parts.Add($"{days} {GetDeclension(days, "день", "дні", "днів")}");

        if (remainingHours > 0)
            parts.Add($"{remainingHours} {GetDeclension(remainingHours, "годину", "години", "годин")}");

        if (minutes > 0)
            parts.Add($"{minutes} {GetDeclension(minutes, "хвилину", "хвилини", "хвилин")}");

        return parts.Count > 0 ? string.Join(", ", parts) : "менше хвилини";
    }

    public static DateOnly GetCurrentWeekStart(this DateOnly referenceDate)
    {
        var diff = ((int)referenceDate.DayOfWeek - (int)DayOfWeek.Monday + 7) % 7;
        return referenceDate.AddDays(-diff);
    }

    private static string GetDeclension(int number, string form1, string form2, string form5)
    {
        int n = Math.Abs(number) % 100;
        int n1 = n % 10;

        if (n > 10 && n < 20) return form5;
        if (n1 > 1 && n1 < 5) return form2;
        if (n1 == 1) return form1;

        return form5;
    }
}
