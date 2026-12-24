using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.Command;
using Dalamud.Interface;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using ECommons;
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using XIVRusUpdater.Core;
using XIVRusUpdater.Core.Components;
using XIVRusUpdater.Hooks;
using XIVRusUpdater.Resource;
using XIVRusUpdater.Services;
using XIVRusUpdater.Utils.State;
using XIVRusUpdater.Utils.States;
using XIVRusUpdater.Windows;
using XIVRusUpdater.Windows.Debug;

namespace XIVRusUpdater;

public sealed class Plugin : IDalamudPlugin
{
    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static ICommandManager CommandManager { get; private set; } = null!;
    [PluginService] internal static INotificationManager NotificationManager { get; private set; } = null!;
    [PluginService] internal static IDataManager DataManager { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;
    [PluginService] internal static IGameInteropProvider interopProvider { get; private set; } = null!;
    [PluginService] internal static ICondition condition { get; private set;  } = null!;
    [PluginService] internal static ITitleScreenMenu TitleScreenMenu { get; private set; } = null!;
    [PluginService] internal static ITextureProvider textureProvider { get; private set; } = null!;
    [PluginService] internal static IClientState clientState { get; private set; } = null!;
    [PluginService] internal static IPlayerState playerState { get; private set; } = null!;

    public static EXDHooks ExcelLayer { get; private set; } = null!;
    public static QuestHook questHook { get; private set; } = null!;
    public static FormatHooks FormatHooks { get; private set; } = null!;
    
    internal static PenumbraService PenumbraApi { get; private set; } = null!;
    internal static NetworkService networkService { get; private set; } = null!;
    internal static NotificationService Notification { get; private set; } = null!;
    internal static UpdaterState State { get; private set; } = null!;
    internal static LoginState Login { get; private set; } = null!;
    internal static Plugin Instance { get; private set; } = null!;

    private const string CommandName = "/xivrus";
    private ISharedImmediateTexture? texture;
    private IReadOnlyTitleScreenMenuEntry? screenMenuEntry;

    public Configuration Configuration { get; init; }
    public CancellationToken LifetimeToken => lifetime.Token;
    private readonly CancellationTokenSource lifetime = new();
    private readonly Task? updateLoop;

    public readonly WindowSystem windowSystem = new("XIV Rus Updater");
    private readonly ConfigWindow configWindow;
    private readonly MainWindow mainWindow;
    private readonly DownloadWindow downloadWindow;
    private readonly ChangelogWindow changelogWindow;
#if DEBUG
    private readonly DebugWindow debugWindow;
#endif

    public Plugin()
    {
        Instance = this;
        ECommonsMain.Init(PluginInterface, this, Module.DalamudReflector);
        Configuration = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        TranslationComponents.Initialize(DataManager);
        Notification = new NotificationService(NotificationManager);
        ExcelLayer = new EXDHooks(interopProvider, Configuration.EngineId);
        questHook = new QuestHook(interopProvider, DataManager, ExcelLayer.parser);
        if (Configuration.AllowSayInEnglish)
            questHook.EnableAll();
        State = new UpdaterState();
        Login = new LoginState();
        FormatHooks = new FormatHooks(interopProvider, Login, Configuration);

        networkService = new NetworkService();
        PenumbraApi = new PenumbraService(PluginInterface);
        
        configWindow = new ConfigWindow();
        mainWindow = new MainWindow(configWindow);
        downloadWindow = new DownloadWindow();
        changelogWindow = new ChangelogWindow();
#if DEBUG
        debugWindow = new DebugWindow();
        windowSystem.AddWindow(debugWindow);
#endif

        windowSystem.AddWindow(configWindow);
        windowSystem.AddWindow(mainWindow);
        windowSystem.AddWindow(downloadWindow);
        windowSystem.AddWindow(changelogWindow);
        
        CommandManager.AddHandler(CommandName, new CommandInfo(OnCommand)
        {
            HelpMessage = "Open the plugin window. Use '/xivrus settings' for open settings window"
        });

        PluginInterface.UiBuilder.RunWhenUiPrepared(AddMenuEntry);
        PluginInterface.UiBuilder.Draw += DrawUI;
        PluginInterface.UiBuilder.OpenConfigUi += ToggleMainUIWithSettings;
        PluginInterface.UiBuilder.OpenMainUi += ToggleMainUi;
        networkService.OnTranslationInstalled += UpdateTranslation;

        updateLoop = Task.Run(() => UpdateLoopAsync(lifetime.Token));
    }

    private void DrawUI()
    {
        downloadWindow.IsOpen = State.Penumbra.Download.IsDownloading || State.Translation.Download.IsDownloading;
        changelogWindow.IsOpen = State.ShowChangelog;
        windowSystem.Draw();
    }

    public bool AddMenuEntry()
    {
        try
        {
            texture = textureProvider.GetFromManifestResource(typeof(Plugin).Assembly, "XIVRusUpdater.menu.png");
            screenMenuEntry = TitleScreenMenu.AddEntry(Localization.MenuEntryText, texture, ToggleMainUi);
        }
        catch(Exception ex)
        {
            Log.Error(ex, "Failed to add menu entry");
            return false;
        }
        return true;
    }

    public void Dispose()
    {
        lifetime.Cancel();

        ECommonsMain.Dispose();

        if (screenMenuEntry != null)
            TitleScreenMenu.RemoveEntry(screenMenuEntry);

        PluginInterface.UiBuilder.Draw -= DrawUI;
        PluginInterface.UiBuilder.OpenConfigUi -= ToggleMainUIWithSettings;
        PluginInterface.UiBuilder.OpenMainUi -= ToggleMainUi;
        networkService.OnTranslationInstalled -= UpdateTranslation;
        
        windowSystem.RemoveAllWindows();

        ExcelLayer.Dispose();
        questHook.Dispose();
        FormatHooks.Dispose();

        configWindow.Dispose();
        mainWindow.Dispose();
        downloadWindow.Dispose();

        CommandManager.RemoveHandler(CommandName);
    }

    private void OnCommand(string command, string args)
    {
#if DEBUG
        if (string.Equals(args.Trim(), "debug", StringComparison.OrdinalIgnoreCase))
        {
            ToggleDebugUi();
            return;
        }
#endif
        if (string.Equals(args.Trim(), "settings", StringComparison.OrdinalIgnoreCase))
        {
            ToggleMainUIWithSettings();
            return;
        }

        ToggleMainUi();
    }

    public static bool BoundByDuty() => condition[ConditionFlag.BoundByDuty] || condition[ConditionFlag.BoundByDuty56] || condition[ConditionFlag.BoundByDuty95];

    private async Task UpdateLoopAsync(CancellationToken ct)
    {
        try
        {
            if (!ExcelLayer.parser.IsResourceEmpty())
                await Task.Delay(TimeSpan.FromSeconds(30), ct);

            while(!ct.IsCancellationRequested)
            {
                var inDuty = await Framework.RunOnFrameworkThread(BoundByDuty);

                if (!inDuty)
                    await RunCheckAsync();

                var delay = inDuty ? TimeSpan.FromMinutes(1) : TimeSpan.FromMinutes(Math.Max(1, Configuration.UpdateCheckIntervalMinutes));

                Log.Information($"Next update check in {delay.TotalMinutes:F0} min");
                await Task.Delay(delay, ct);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) 
        { 
            Log.Error(ex, "Update loop failed");
            Notification.Error(Localization.Error_UpdateLoop);
        }
    }

    private async Task RunCheckAsync()
    {
        try 
        { 
            await networkService.CheckForUpdates(lifetime.Token); 
        }
        catch (OperationCanceledException) 
        {
            Log.Warning("Update check canceled by token");
        }
        catch (Exception ex) 
        { 
            Log.Error(ex, "Update check failed");
            Notification.Error(Localization.Error_UpdateCheck);
        }
    }

    public Task ForceUpdateCheck() => networkService.CheckForUpdates(lifetime.Token);

    public static void UpdateTranslation() => ExcelLayer.parser.Reload();

    public void ToggleMainUIWithSettings()
    {
        mainWindow.showSettings = true;
        mainWindow.Toggle();
    }

    public void ToggleMainUi() => mainWindow.Toggle();

#if DEBUG
    public void ToggleDebugUi() => debugWindow.Toggle();
#endif
}
