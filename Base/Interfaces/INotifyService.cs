namespace Base.Interfaces;

public interface INotifyService
{
    Task NotifyWithoutButtons(long userId, string message);
    Task NotifyWithButtons(long userId, string message, List<List<string>> buttons);
    Task NotifyWithButtons(long userId, string message, params string[] buttons);
    Task Notify(long userId, string message);
    Task SendFile(long userId, string filePath);
}