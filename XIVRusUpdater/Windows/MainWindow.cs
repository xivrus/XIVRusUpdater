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

    public enum OverallStatus
    {
        Ok,
        UpdateAvailable,
        Disabled,
        Error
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
            Icon = FontAwesomeIcon.Cog,
            Priority = 1,
            Click = _ =>
            {
                showSettings = !showSettings;
            },
            ShowTooltip = () =>
            {
                ImGui.SetTooltip(Localization.OpenConfiguration);
            }
        });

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
    }

    public void Dispose() { }

    public override void Draw()
    {
        var state = Plugin.State;

        DrawStatusBanner();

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
            using (var header = ImRaii.Header(Localization.LastChangelog, ImGuiTreeNodeFlags.None))
            {
                if (header.Success)
                {
                    ImGui.TextWrapped(Plugin.State.LastChangelog);
                }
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

                bool updateAvailable = Plugin.State.UpdateAvailable;

                using (var disable = ImRaii.Disabled(!updateAvailable || isChecking || !(_downloadTask?.IsCompleted ?? true)))
                {
                    if (ImGui.Button(Localization.UpdateComponents, new Vector2(-1, 0)))
                    {
                        _downloadTask = Plugin.networkService.DownloadAvailableUpdatesAsync(Plugin.Instance.LifetimeToken);
                    }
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

            var currentSize = _configWindow.Size ?? new Vector2(350, 400);

            _configWindow.Size = new Vector2(
                currentSize.X,
                size.Y
            );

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

        if (!state.RemoteStatusKnown)
            return OverallStatus.Error;

        if (!state.PenumbraEnabled)
            return OverallStatus.Disabled;

        if (state.UpdateAvailable)
            return OverallStatus.UpdateAvailable;

        return OverallStatus.Ok;
    }

    private void DrawStatusBanner()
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

            default:
                color = ImGuiColors.DalamudRed;
                text = Localization.StatusUndetermined;
                break;
        }

        using (ImRaii.PushColor(ImGuiCol.ChildBg, color * new Vector4(1, 1, 1, 0.15f)))
        {
            using (var child = ImRaii.Child("StatusBanner", new Vector2(-1, 50 * ImGuiHelpers.GlobalScale), true))
            {
                if (child.Success)
                {
                    using (ImRaii.PushColor(ImGuiCol.Text, color))
                    {
                        ImGui.SetCursorPosY(15);
                        ImGui.TextUnformatted(text);
                    }
                }
            }
        }
    }
}
