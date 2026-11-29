using Base;
using Base.DTOs;
using Base.Extensions;
using Base.Interfaces;
using Bot.Tasks;
using Bot.Texts;
using System.Text.RegularExpressions;
using Telegram.Bot;
using Telegram.Bot.Polling;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

namespace Bot;

public class YasnoBot
{
    private static ILogger Logger => ServicesProvider.Get<ILogger>();
    private static IDataBase SQLiteDataBase => ServicesProvider.Get<IDataBase>();
    private static IUserRepository UserRepository => ServicesProvider.Get<IUserRepository>();
    private static INotifyService NotifyService => ServicesProvider.Get<INotifyService>();
    private static IScheduleService ScheduleService => ServicesProvider.Get<IScheduleService>();
    private static IHistoryService HistoryService => ServicesProvider.Get<IHistoryService>();
    private static IBotStateService BotStateService => ServicesProvider.Get<IBotStateService>();
    private static ISettings Settings => ServicesProvider.Get<ISettings>();
    private static IStatusService StatusService => ServicesProvider.Get<IStatusService>();
    private static Setup SetupBot => ServicesProvider.Get<Setup>();
    private static ScheduledTasks? scheduledTasks;
    private static OneTimeRunTasks? oneTimeRunTasks;

    private static async Task Main()
    {
        var botClient = new TelegramBotClient(BotToken);
        using var cts = new CancellationTokenSource();
        var receiverOptions = new ReceiverOptions { AllowedUpdates = [] };
        var notifyService = new TelegramBotNotifyService(botClient);

        ServicesProvider.AddApplicationServices();
        ServicesProvider.Add<INotifyService>(notifyService);
        ServicesProvider.RegisterTransient<Setup>();

        scheduledTasks = new ScheduledTasks(botClient, Logger, notifyService, ScheduleService, UserRepository, StatusService, HistoryService, BotStateService);
        oneTimeRunTasks = new OneTimeRunTasks(Logger, notifyService, UserRepository, HistoryService, ScheduleService);

        botClient.StartReceiving(
            updateHandler: HandleUpdateAsync,
            errorHandler: HandleErrorAsync,
            receiverOptions: receiverOptions,
            cancellationToken: cts.Token
        );

        _ = Task.Run(async () => await oneTimeRunTasks.DoOnce(() => oneTimeRunTasks.SendNewVersionNotification()));
        _ = Task.Run(async () => await oneTimeRunTasks.DoOnce(() => oneTimeRunTasks.SendCurrentStatusNotification()));

        _ = Task.Run(async () => await scheduledTasks.DoEveryMinute(() => scheduledTasks.GetCurrentStatus(), 0));
        _ = Task.Run(async () => await scheduledTasks.DoEveryMinute(() => scheduledTasks.StatusChangedNotification(), 5));
        _ = Task.Run(async () => await scheduledTasks.DoEveryMinute(() => scheduledTasks.NewScheduleNotification(), 10));
        _ = Task.Run(async () => await scheduledTasks.DoEveryMinute(() => scheduledTasks.UpcomingBlackoutNotification(), 15));
        _ = Task.Run(async () => await scheduledTasks.DoEveryMinute(() => scheduledTasks.UpdateIcon(), 20));

        _ = Task.Run(async () => await scheduledTasks.DoEvery10Minutes(() => scheduledTasks.UpdateSchedule()));

        Console.WriteLine("Starting Bot.");
        await Task.Delay(Timeout.Infinite, cts.Token);
        cts.Cancel();
    }

    private static string BotToken
    {
        get
        {
            var pattern = @"^\d{10}:[a-zA-Z0-9-_]{35}$";
            var botIdTxtFile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "BotID.txt");
            //var envVariableToken = Environment.GetEnvironmentVariable("YASNO_BOT_TOKEN").NullIfEmpty();
            var fileToken = File.Exists(botIdTxtFile) ? File.ReadAllLines(botIdTxtFile).FirstOrDefault(x => !string.IsNullOrEmpty(x)) : null;
            var token = fileToken;
            //var token = envVariableToken ?? fileToken;

            if (string.IsNullOrEmpty(token) || !Regex.IsMatch(token, pattern))
            {
                throw new Exception("BotId is not configured\r\nCheck README.md for instructions.");
            }

            return token;
        }
    }

    private static Task HandleErrorAsync(ITelegramBotClient bot, Exception exception, CancellationToken token)
    {
        Logger.Log(exception);
        Console.WriteLine($"Error: {exception.Message}");
        return Task.CompletedTask;
    }

    private static async Task HandleUpdateAsync(ITelegramBotClient bot, Update update, CancellationToken token)
    {
        if (update.Message is not { } message)
            return;
        if (message.Text is not { } messageText)
            return;

        Logger.Log($"{message.Chat.Id} - {message.Chat.Username} - {message.Text}");
        Console.WriteLine($"Received a message from {message.From?.Id}@{message.From?.Username}: {messageText}");
        await bot.SendChatAction(message.Chat.Id, ChatAction.Typing, cancellationToken: token);

        try
        {
            var user = UserRepository.Get(message.Chat.Id);
            if (user is null)
            {
                user = new UserDto
                {
                    Id = message.Chat.Id,
                    Name = $"{message.Chat.FirstName} {message.Chat.LastName}",
                    Notify = true,
                    IsAdmin = false
                };
                UserRepository.Save(user);
            }

            var noAdmins = UserRepository.GetAll().All(u => u.IsAdmin == false);

            if (noAdmins)
            {
                user.IsAdmin = true;
                UserRepository.Save(user);
            }

            if (string.IsNullOrEmpty(user.Name))
            {
                user.Name = $"{message.Chat.FirstName} {message.Chat.LastName}";
                UserRepository.Save(user);
            }

            await SetupBot.HandleSetupBot(user, message.Text.Trim());
            if (SetupBot.IsInSetupMode) return;

            var adminCommands = new List<string> { Terms.Settings, Terms.DB, Terms.Users, Terms.Logs, Terms.Update, Terms.City, Terms.Street, Terms.House, Terms.Dsos, Terms.IPs };

            if (adminCommands.Contains(message.Text))
            {
                await HandleAdminCommand(user, message.Text);
                return;
            }
            else if (user.IsAdmin && !IsInMaintenanceMode)
            {
                await HandleMaintenanceMessage(user, message.Text);
                return;
            }
            else if (IsInStatisticsStage(user))
            {
                await HandleStatisticsCommand(user, message.Text);
                return;
            }
            else
            {
                await HandleUserCommand(user, message.Text);
                return;
            }
        }
        catch (Exception e)
        {
            Console.WriteLine(e);
            Logger.Log(e);
        }
    }

    public static bool IsInMaintenanceMode
    {
        get
        {
            var maintenanceMode = BotStateService.GetMaintenanceMode();
            return string.IsNullOrEmpty(maintenanceMode);
        }
    }

    public static bool IsInStatisticsStage(UserDto user)
    {
        var stage = BotStateService.GetUserStage(user.Id);
        return string.IsNullOrEmpty(stage) == false;
    }

    private static async Task HandleAdminCommand(UserDto user, string message)
    {
        if (!user.IsAdmin)
        {
            await NotifyService.Notify(user.Id, Terms.AccessDenied);
            return;
        }

        var messages = new Messages(HistoryService, ScheduleService);

        switch (message)
        {
            case Terms.Settings:
                var settingsMessage = messages.SettingsMessage(Settings);
                var buttons = new List<List<string>> { new() { Terms.GoBack, Terms.Update }, };
                await NotifyService.NotifyWithButtons(user.Id, settingsMessage, buttons);
                return;

            case Terms.Logs:
                await NotifyService.Notify(user.Id, Logger.TopLogs);
                await NotifyService.SendFile(user.Id, Logger.TodayLog);
                return;

            case Terms.DB:
                await NotifyService.SendFile(user.Id, SQLiteDataBase.DbFile);
                return;

            case Terms.Users:
                var users = UserRepository.GetAll().Select(u => $"• {u.Id} {u.Name} {(u.Notify ? Icons.BellOn : string.Empty)}");
                await NotifyService.Notify(user.Id, string.Join(Environment.NewLine, users));
                return;

            case Terms.Update:
                var updateMessage = messages.SettingsMessage(Settings);
                var updateButtons = new List<string> { Terms.City };

                if (Settings.Get(Constants.CITY) != string.Empty) updateButtons.Add(Terms.Dsos);
                if (Settings.Get(Constants.DSOS) != string.Empty) updateButtons.Add(Terms.Street);
                if (Settings.Get(Constants.STREET) != string.Empty) updateButtons.Add(Terms.House);
                updateButtons.Add(Terms.IPs);
                updateButtons.Add(Terms.GoBack);

                await NotifyService.NotifyWithButtons(user.Id, updateMessage, updateButtons.ToArray());
                return;

            case Terms.City:
                BotStateService.SetMaintenanceMode(message);
                var cities = await ScheduleService.GetCities();
                var cityMessage = string.Format(Terms.NewSettingQuestion, BotStateService.GetMaintenanceMode());
                await NotifyService.NotifyWithButtons(user.Id, cityMessage, cities.Append(Terms.GoBack).ToArray());
                return;

            case Terms.Dsos:
                BotStateService.SetMaintenanceMode(message);
                var dsoses = await ScheduleService.GetDsoses();
                var dsosMessage = string.Format(Terms.NewSettingQuestion, BotStateService.GetMaintenanceMode());
                await NotifyService.NotifyWithButtons(user.Id, dsosMessage, dsoses.Append(Terms.GoBack).ToArray());
                return;

            case Terms.House:
                BotStateService.SetMaintenanceMode(message);
                var houses = await ScheduleService.GetHouses();
                var houseMessage = string.Format(Terms.NewSettingQuestion, BotStateService.GetMaintenanceMode());
                await NotifyService.NotifyWithButtons(user.Id, houseMessage, houses.Append(Terms.GoBack).ToArray());
                return;

            case Terms.Street:
            case Terms.IPs:
                BotStateService.SetMaintenanceMode(message);

                var maintenanceMessage = string.Format(Terms.NewSettingQuestion, BotStateService.GetMaintenanceMode());
                if (message == Terms.IPs) await NotifyService.NotifyWithoutButtons(user.Id, Terms.IpDescriptionMessage);

                await NotifyService.NotifyWithButtons(user.Id, maintenanceMessage, Terms.GoBack);
                return;

            case Terms.GoBack:
                BotStateService.SetMaintenanceMode(string.Empty);
                await HandleUserCommand(user, string.Empty);
                return;
        }
    }

    private static async Task HandleStatisticsCommand(UserDto user, string message)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var thisWeekStart = today.GetCurrentWeekStart();
        var prevWeekStart = thisWeekStart.AddDays(-7);
        var prevWeekEnd = thisWeekStart.AddDays(-1);
        var thisMonthStart = new DateOnly(today.Year, today.Month, 1);
        var prevMonthStart = thisMonthStart.AddMonths(-1);
        var prevMonthEnd = thisMonthStart.AddDays(-1);
        var thisYearStart = new DateOnly(today.Year, 1, 1);

        var messages = new Messages(HistoryService, ScheduleService);
        (double timeOn, double timeOff) statistics;

        switch (message)
        {
            case Terms.GoBack:
                BotStateService.SetUserStage(user.Id, string.Empty);
                await HandleUserCommand(user, string.Empty);
                return;

            case Terms.Yesterday:
                statistics = HistoryService.GetStatistics(today.AddDays(-1), today.AddDays(-1));
                break;

            case Terms.ThisWeek:
                statistics = HistoryService.GetStatistics(thisWeekStart, today);
                break;

            case Terms.PrevWeek:
                statistics = HistoryService.GetStatistics(prevWeekStart, prevWeekEnd);
                break;

            case Terms.ThisMonth:
                statistics = HistoryService.GetStatistics(thisMonthStart, today);
                break;

            case Terms.PrevMonth:
                statistics = HistoryService.GetStatistics(prevMonthStart, prevMonthEnd);
                break;

            case Terms.ThisYear:
                statistics = HistoryService.GetStatistics(thisYearStart, today);
                break;

            default:
                return;
        }

        var reply = messages.GetStatisticsMessage(statistics.timeOn, statistics.timeOff, message);
        await NotifyService.Notify(user.Id, reply);
    }

    private static async Task HandleUserCommand(UserDto user, string message)
    {
        var replyMessage = Terms.NotificationsOn;
        var turnNotificationBtn = user.Notify ? Terms.TurnNotificationsOff : Terms.TurnNotificationsOn;
        var messages = new Messages(HistoryService, ScheduleService);

        switch (message)
        {
            case Terms.TurnNotificationsOn:
            case Terms.TurnNotificationsOff:
                user.Notify = message == Terms.TurnNotificationsOn;
                UserRepository.Save(user);
                replyMessage = user.Notify ? Terms.NotificationsOn : Terms.NotificationsOff;
                turnNotificationBtn = user.Notify ? Terms.TurnNotificationsOff : Terms.TurnNotificationsOn;
                break;

            case Terms.CurrentStatus:
                replyMessage = messages.GetCurrentStatusMessage() ?? Terms.NoDataAvailable;
                break;

            case Terms.Today:
            case Terms.Tomorrow:
                replyMessage = messages.GetScheduleMessage(message == Terms.Today) ?? Terms.NoDataAvailable;
                break;

            case Terms.Statistics:
                var statisticsButtons = new List<List<string>>
                {
                    new() { Terms.ThisWeek, Terms.PrevWeek },
                    new() { Terms.ThisMonth, Terms.ThisMonth },
                    new() { Terms.Yesterday, Terms.ThisYear },
                    new() { Terms.GoBack },
                };

                BotStateService.SetUserStage(user.Id, Terms.Statistics);
                await NotifyService.NotifyWithButtons(user.Id, Terms.Statistics, statisticsButtons);
                return;
        }

        var buttons = new List<List<string>>
            {
                new() { turnNotificationBtn },
                new() { Terms.CurrentStatus },
                new() { Terms.Today, Terms.Tomorrow, Terms.Statistics },
            };
        if (user.IsAdmin)
        {
            buttons.Add([Terms.Settings, Terms.DB]);
            buttons.Add([Terms.Logs, Terms.Users]);
        }

        await NotifyService.NotifyWithButtons(user.Id, replyMessage, buttons);
    }

    private static async Task HandleMaintenanceMessage(UserDto user, string message)
    {
        var messages = new Messages(HistoryService, ScheduleService);
        var mode = BotStateService.GetMaintenanceMode();

        if (message == Terms.GoBack)
        {
            await SetupBot.QuitMaintenanceMode(user);
            return;
        }

        var isValid = await SetupBot.SaveIfValid(mode, message);
        if (isValid)
        {
            await NotifyService.Notify(user.Id, Terms.Done);
        }
        else
        {
            await NotifyService.Notify(user.Id, Terms.InvalidData);
            await SetupBot.QuitMaintenanceMode(user);
            return;
        }

        var updateMessage = messages.SettingsMessage(Settings);
        var updateButtons = new List<string> { Terms.City };

        if (Settings.Get(Constants.CITY) != string.Empty) updateButtons.Add(Terms.Dsos);
        if (Settings.Get(Constants.DSOS) != string.Empty) updateButtons.Add(Terms.Street);
        if (Settings.Get(Constants.STREET) != string.Empty) updateButtons.Add(Terms.House);
        updateButtons.Add(Terms.IPs);
        updateButtons.Add(Terms.GoBack);

        await NotifyService.NotifyWithButtons(user.Id, updateMessage, updateButtons.ToArray());
    }
}
