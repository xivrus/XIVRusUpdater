using Dalamud.Interface;
using Dalamud.Plugin;
using ECommons.DalamudServices;
using ECommons.Reflection;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.NetworkInformation;
using System.Reflection;
using System.Threading.Tasks;
using XIVRusUpdater.Resource;

namespace XIVRusUpdater.Services;

// Saucy -> PluginDependencyUI. Seems fine for auto-installing dependencies
internal static class DependenciesService
{
    private static readonly List<DependencyEntry> Dependencies = [];

    public static IReadOnlyList<DependencyEntry> All => Dependencies;

    public static readonly DependencyEntry Penumbra = new("Penumbra", "Penumbra", Localization.PenumbraDescription,
        "https://raw.githubusercontent.com/xivdev/Penumbra/master/repo.json",
        [
            "https://raw.githubusercontent.com/Ottermandias/SeaOfStars/main/repo.json"
        ],
        () => IsPluginLoaded("Penumbra"));

    private static object? _dalamudConfiguration;
    private static PropertyInfo? _waitProperty;
    private static MethodInfo? _saveMethod;

    public static bool WaitForPluginData { get; private set; }

    static DependenciesService()
    {
        Dependencies.Add(Penumbra);

        InitializeConfiguration();
        Refresh();
    }

    private static void InitializeConfiguration()
    {
        _dalamudConfiguration = DalamudReflector.GetService("Dalamud.Configuration.Internal.DalamudConfiguration");

        var type = _dalamudConfiguration!.GetType();

        _waitProperty = type.GetProperty("IsResumeGameAfterPluginLoad");
        _saveMethod = type.GetMethod("QueueSave");
    }

    public static void Refresh()
    {
        foreach (var entry in Dependencies)
            entry.Refresh();

        WaitForPluginData = (bool)(_waitProperty!.GetValue(_dalamudConfiguration) ?? false);
    }

    public static void SetWaitForPluginData(bool value)
    {
        _waitProperty!.SetValue(_dalamudConfiguration, value);
        _saveMethod!.Invoke(_dalamudConfiguration, null);

        WaitForPluginData = value;
    }

    private static bool IsPluginLoaded(string internalName)
    {
        return Svc.PluginInterface.InstalledPlugins.Any(x => x.InternalName == internalName && x.IsLoaded);
    }

    public static bool TryOpenMainUi(DependencyEntry entry)
    {
        var exposed = Svc.PluginInterface.InstalledPlugins.FirstOrDefault(x => x.InternalName == entry.InternalName && x.IsLoaded);
        try
        {
            if (exposed != null)
            {
                exposed.OpenMainUi();
                return true;
            }
            else return false;
        }
        catch(InvalidOperationException ex)
        {
            Plugin.Log.Warning(ex, "Failed to open main ui");
            return false;
        }
    }

    public static async Task<bool> InstallAsync(DependencyEntry entry)
    {
        if (entry.IsInstalling || entry.IsReady)
            return false;

        entry.IsInstalling = true;
        try
        {
            var repositoryUrl = entry.RepositoryUrls.FirstOrDefault(DalamudReflector.HasRepo) ?? entry.PrimaryRepositoryUrl;

            return await DalamudReflector.AddPlugin(repositoryUrl, entry.InternalName);
        }
        finally
        {
            entry.IsInstalling = false;
            Refresh();
        }
    }

    internal sealed class DependencyEntry(
        string displayName,
        string internalName,
        string description,
        string primaryRepositoryUrl,
        string[] alternateRepositoryUrls,
        Func<bool> isReady)
    {
        public string DisplayName { get; } = displayName;
        public string InternalName { get; } = internalName;
        public string Description { get; } = description;
        public string PrimaryRepositoryUrl { get; } = primaryRepositoryUrl;
        public string[] AlternateRepositoryUrls { get; } = alternateRepositoryUrls;

        public IEnumerable<string> RepositoryUrls => [PrimaryRepositoryUrl, .. AlternateRepositoryUrls];

        public bool IsReady { get; private set; }
        public bool IsInstalling { get; set; }

        public void Refresh()
        {
            IsReady = isReady();
        }
    }
}
