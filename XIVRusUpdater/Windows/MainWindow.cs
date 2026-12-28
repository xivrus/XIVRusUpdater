using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Colors;
using Dalamud.Interface.Components;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Dalamud.Utility;
using ECommons.DalamudServices;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using XIVRusUpdater.Resource;
using XIVRusUpdater.Services;

namespace XIVRusUpdater.Windows;

public class MainWindow : Window, IDisposable
{
    private Task? _refreshTask;
    private Task? _downloadTask;

    private readonly ConfigWindow _configWindow;
    
    public bool showSettings { get; set; }
    private bool _contentDrawn;

    public enum OverallStatus
    {
        Ok,
        UpdateAvailable,
        Disabled,
        Error,
        Checking
    }

    public MainWindow(ConfigWindow configWindow)
        : base($"{string.Format(Localization.PluginTitle, Plugin.PluginInterface.Manifest.AssemblyVersion)}###XIVMain")
    {
        _configWindow = configWindow;
        
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(375, 330),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue)
        };

        TitleBarButtons.Add(new TitleBarButton
        {
            Icon = FontAwesomeIcon.Heart,
            Priority = 0,
            Click = _ =>
            {
                Util.OpenLink("https://xivrus.ru/donate");
            },
            ShowTooltip = () =>
            {
                ImGui.SetTooltip(Localization.SupportUS);
            }
        });

        TitleBarButtons.Add(new TitleBarButton
        {
            Icon = FontAwesomeIcon.Sync,
            Priority = 1,
            Click = _ =>
            {
                if (!Plugin.State.IsChecking && _refreshTask?.IsCompleted != false)
                    _refreshTask = Plugin.Instance.ForceUpdateCheck();
            },
            ShowTooltip = () =>
            {
                ImGui.SetTooltip(Localization.Refresh);
            }
        });

        TitleBarButtons.Add(new TitleBarButton
        {
            Icon = FontAwesomeIcon.Cog,
            Priority = 2,
            Click = _ =>
            {
                showSettings = !showSettings;
            },
            ShowTooltip = () =>
            {
                ImGui.SetTooltip(Localization.OpenConfiguration);
            }
        });
    }

    public void Dispose() { }

    public override void PreDraw() => _contentDrawn = false;

    public override void Draw()
    {
        _contentDrawn = true;
        var state = Plugin.State;

        DrawStatusBanner();

        if (state.UpdateAvailable)
        {
            using var disabled = ImRaii.Disabled(state.IsChecking || !(_downloadTask?.IsCompleted ?? true));

            if (ImGui.Button(Localization.UpdateComponents, new Vector2(-1, 35 * ImGuiHelpers.GlobalScale)))
                _downloadTask = Plugin.networkService.DownloadAvailableUpdatesAsync(Plugin.Instance.LifetimeToken);
        }

        ImGui.Spacing();

        using (var header = ImRaii.Header(Localization.SystemStatus, ImGuiTreeNodeFlags.DefaultOpen))
        {
            if (header.Success)
            {
                ImGui.BulletText($"Penumbra: {(state.PenumbraEnabled ? Localization.PenumbraEnabled : Localization.PenumbraDisabled)}");

                ImGui.Separator();

                ImGui.BulletText(string.Format(Localization.TranslationStatus, state.Translation.Installed ? Localization.Installed : Localization.NotInstalled));
                ImGui.BulletText(string.Format(Localization.TranslationVersion, state.Translation.Version ?? Localization.Unknown));
                ImGui.BulletText(string.Format(Localization.RemoteTranslationVersion, state.Translation.RemoteVersion ?? Localization.Unknown));

                ImGui.Separator();

                ImGui.BulletText(string.Format(Localization.PenumbraModStatus, state.Penumbra.Installed ? Localization.Installed : Localization.NotInstalled));
                ImGui.BulletText(string.Format(Localization.PenumbraModVersion, state.Penumbra.Version ?? Localization.Unknown));
                ImGui.BulletText(string.Format(Localization.PenumbraModRemoteVersion, state.Penumbra.RemoteVersion ?? Localization.Unknown));

                ImGui.Separator();

                ImGui.Text(Localization.LastCheck);
                ImGui.SameLine();
                ImGui.TextDisabled(Plugin.Instance.Configuration.LastUpdateCheck == default ? Localization.Never : Plugin.Instance.Configuration.LastUpdateCheck.ToString("G"));
            }
        }

        if (!string.IsNullOrEmpty(Plugin.State.LastChangelog))
        {
            using var header = ImRaii.Header(Localization.LastChangelog, ImGuiTreeNodeFlags.None);
            
            if (header.Success)
            {
                ImGui.TextWrapped(Plugin.State.LastChangelog);
            }
        }

        using (var header = ImRaii.Header(Localization.Actions, ImGuiTreeNodeFlags.DefaultOpen))
        {
            if (header.Success)
            {
                var isChecking = Plugin.State.IsChecking;
                using (var disabled = ImRaii.Disabled(isChecking))
                { 
                    if (ImGui.Button(Localization.Refresh, new Vector2(-1, 0)))
                    {
                        _refreshTask ??= Plugin.Instance.ForceUpdateCheck();
                    }
                }

                if (_refreshTask?.IsCompleted == true)
                {
                    _refreshTask = null;
                }

                if (ImGui.Button(Localization.OpenConfiguration, new Vector2(-1, 0)))
                {
                    showSettings = !showSettings;
                }
#if DEBUG
                if (ImGui.Button(Localization.DebugOpen, new Vector2(-1, 0)))
                {
                    Plugin.Instance.ToggleDebugUi();
                }
#endif
            }
        }

        if (ImGui.IsWindowAppearing() && DependenciesService.All.Any(x => !x.IsReady))
            ImGui.SetNextItemOpen(true);

        using (var header = ImRaii.Header(Localization.Dependencies, ImGuiTreeNodeFlags.None))
        {
            if (header.Success)
            {
                DrawDependencies();
            }
        }

        using (var header = ImRaii.Header(Localization.Diagnostics, ImGuiTreeNodeFlags.None))
        {
            if (header.Success)
            {
                ImGui.TextDisabled(Localization.Branch);
                ImGui.SameLine();
                ImGui.Text(Plugin.Instance.Configuration.Channel.ToString());

                ImGui.TextDisabled(Localization.TesterAccessAllowance);
                ImGui.SameLine();

                if (!Plugin.Instance.Configuration.TesterHumanCheck)
                    ImGui.TextColored(ImGuiColors.DalamudYellow, Localization.NotAllowed);
                else
                    ImGui.TextColored(ImGuiColors.HealerGreen, Localization.Allowed);

                if (ImGui.Button(Localization.UpdateDependencyState))
                    DependenciesService.Refresh();
            }
        }

        DrawSettingsBar();
    }

    public override void PostDraw()
    {
        if (!_contentDrawn)
            _configWindow.IsOpen = false;
    }

    private static void DrawDependencies()
    {
        ImGui.TextWrapped(Localization.DependenciesDescription);

        ImGui.Separator();

        bool waitForPluginData = DependenciesService.WaitForPluginData;

        if (ImGui.Checkbox("Wait for plugin data to load", ref waitForPluginData))
            DependenciesService.SetWaitForPluginData(waitForPluginData);
        ImGui.SameLine();
        ImGuiComponents.HelpMarker(Localization.WaitForLoadDescription);

        ImGui.Separator();

        foreach (var entry in DependenciesService.All)
        {
            using var id = ImRaii.PushId(entry.InternalName);

            ImGui.TextUnformatted(entry.DisplayName);
            ImGui.SameLine();
            
            if (entry.IsReady)
            {
                ImGui.TextColored(ImGuiColors.HealerGreen, Localization.Installed);
                ImGui.SameLine();
                ImGuiComponents.HelpMarker(entry.Description);
                ImGui.SameLine();
                if (ImGuiComponents.IconButton(FontAwesomeIcon.ExternalLinkAlt))
                    DependenciesService.TryOpenMainUi(entry);
            }
            else
            {
                ImGui.TextColored(ImGuiColors.DalamudRed, Localization.NotInstalled);
                ImGui.SameLine();
                ImGuiComponents.HelpMarker(entry.Description);
                ImGui.SameLine();

                if (ImGuiComponents.IconButton(FontAwesomeIcon.Download) && !entry.IsInstalling)
                    _ = DependenciesService.InstallAsync(entry);
            }

            ImGui.Separator();
        }
    }

    public override void OnClose()
    {
        base.OnClose();
        _configWindow.IsOpen = false;
    }

    public void DrawSettingsBar()
    {
        if (showSettings)
        {
            var position = ImGui.GetWindowPos();
            var size = ImGui.GetWindowSize();

            _configWindow.Position = new Vector2(
                position.X + size.X,
                position.Y
            );

            var height = size.Y / ImGuiHelpers.GlobalScale;

            _configWindow.SizeConstraints = new WindowSizeConstraints
            {
                MinimumSize = new Vector2(375, height),
                MaximumSize = new Vector2(float.MaxValue, height)
            };

            _configWindow.IsOpen = true;
        }
        else
        {
            _configWindow.IsOpen = false;
        }
    }

    public static OverallStatus GetOverallStatus()
    {
        var state = Plugin.State;

        if (state.IsChecking)
            return OverallStatus.Checking;

        if (!state.RemoteStatusKnown)
            return OverallStatus.Error;

        if (!state.PenumbraEnabled)
            return OverallStatus.Disabled;

        if (state.UpdateAvailable)
            return OverallStatus.UpdateAvailable;

        return OverallStatus.Ok;
    }

    private static void DrawStatusBanner()
    {
        var status = GetOverallStatus();
        
        Vector4 color;
        string text;

        switch (status)
        {
            case OverallStatus.Ok:
                color = ImGuiColors.HealerGreen;
                text = Localization.EngineUpToDate;
                break;

            case OverallStatus.UpdateAvailable:
                color = ImGuiColors.DalamudYellow;
                text = Localization.UpdateAvailable;
                break;

            case OverallStatus.Disabled:
                color = ImGuiColors.DalamudRed;
                text = Localization.EngineTemporarilyDisabled;
                break;

            case OverallStatus.Checking:
                color = ImGuiColors.DalamudGrey;
                text = Localization.CheckingStatus;
                break;

            default:
                color = ImGuiColors.DalamudRed;
                text = Localization.StatusUndetermined;
                break;
        }

        using (ImRaii.PushColor(ImGuiCol.ChildBg, color * new Vector4(1, 1, 1, 0.15f)))
        {
            using var child = ImRaii.Child("StatusBanner", new Vector2(-1, 50 * ImGuiHelpers.GlobalScale), true);
            if (child.Success)
            {
                using (ImRaii.PushColor(ImGuiCol.Text, color))
                {
                    ImGui.SetCursorPosY((ImGui.GetWindowHeight() - ImGui.GetTextLineHeight()) / 2);
                    ImGui.TextUnformatted(text);
                }
            }
        }
    }
}
