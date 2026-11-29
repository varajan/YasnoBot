using Base.Extensions;
using Base.Interfaces;

namespace Base.Loggers;

public class FileLogger : ILogger
{
    private static string LogDir => $"{AppDomain.CurrentDomain.BaseDirectory}/Logs";
    private static string LogFile => $"{LogDir}/{DateTime.Today:yyyy-MM-dd}.txt";

    public string TodayLog => LogFile;

    public string TopLogs
    {
        get
        {
            try
            {
                if (!File.Exists(LogFile)) return string.Empty;

                var logFileSize = Environment.NewLine + $"Log file size: {new FileInfo(LogFile).Length.FormatBytes()}";
                var lastLines = File.ReadLines(LogFile).TakeLast(25).ToList();
                return string.Join(Environment.NewLine, lastLines) + logFileSize;
            }
            catch { return string.Empty; }
        }
    }

    public FileLogger() => Directory.CreateDirectory(LogDir);

    public void Log(Exception exception)
    {
        Log(exception.Message);
        Log(exception.StackTrace);
    }

    public void Log(string message)
    {
        try
        {
            File.AppendAllText(LogFile, $"[{DateTime.Now:HH:mm:ss}] {message}{Environment.NewLine}");
        }
        catch { /*nothing*/ }
    }
}
