using Base.DTOs;
using Base.Interfaces;

namespace Bot.Tasks;

public abstract class NotificationTasks(ILogger logger, INotifyService notifyService, IUserRepository userRepository)
{
    private List<UserDto> UsersToNotify => userRepository.GetAll().Where(u => u.Notify).ToList();

    protected async Task NotifyUsers(string message)
    {
        foreach (var user in UsersToNotify)
        {
            try
            {
                // don't spam admin while he is updating settings
                if (user.IsAdmin && YasnoBot.IsInMaintenanceMode) continue;

                await notifyService.Notify(user.Id, message);
            }
            catch (Exception e)
            {
                logger.Log($"Failed to notify user {user.Id}: {e.Message}");
            }
        }
    }
}
