using Dalamud.Plugin;
using Dalamud.Plugin.Ipc.Exceptions;
using Newtonsoft.Json.Linq;
using Penumbra.Api.Enums;
using Penumbra.Api.IpcSubscribers;
using Penumbra.Api.Wrappers;
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using XIVRusUpdater.Resource;

namespace XIVRusUpdater.Services;

public sealed class PenumbraService
{
    private InstallMod InstallMOD { get; } = null!;
    private DeleteMod DeleteMOD { get; } = null!;
    private GetEnabledState GetEnableStatus { get; } = null!;
    private GetModListAdapterOld ModList { get; } = null!;
    private GetModDirectory GetDirectory { get; } = null!;
    private TrySetMod TrySet { get; } = null!;
    private GetCollection getCollection { get; } = null!;

    private const string InternalName = "Penumbra";
    private readonly IDalamudPluginInterface pluginInterface;

    public PenumbraService(IDalamudPluginInterface @interface)
    {
        pluginInterface = @interface;

        InstallMOD = new (@interface);
        DeleteMOD = new (@interface);
        GetEnableStatus = new (@interface);
        ModList = new (@interface);
        GetDirectory = new (@interface);
        TrySet = new (@interface);
        getCollection = new (@interface);
    }

    private bool IsInstalled()
    {
        return pluginInterface.InstalledPlugins.Any(p => p.InternalName.Equals(InternalName, StringComparison.OrdinalIgnoreCase));
    }

    private bool IsPenumbraEnabled()
    {
        try
        { 
            return GetEnableStatus.Invoke();
        }
        catch (IpcNotReadyError)
        {
            return false;
        }
    }

    private bool TryGetMod(string modName, out ModWrapperOld mod)
    {
        try
        {
            var mods = ModList.Invoke();

            foreach (var item in mods)
            {
                if (item.Identifier != modName)
                    continue;

                mod = item;
                return true;
            }

            mod = default;
            return false;
        }
        catch (IpcNotReadyError)
        {
            mod = default;
            return false;
        }
    }

    public async Task WaitForModAddedAsync(string modName, string downloadPath, CancellationToken token)
    {
        // Theoretcly, mod can be extracted with error. If no mod added in 10 min - unsubscribe and not wait
        using var timeoutCts = new CancellationTokenSource(TimeSpan.FromMinutes(10));

        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(token, timeoutCts.Token);

        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        void OnModAdded(string addedModName)
        {
            if (!string.Equals(modName, addedModName, StringComparison.OrdinalIgnoreCase))
                return;

            Plugin.Log.Debug("OnModAdded equal");

            try
            {
                var collection = getCollection.Invoke(ApiCollectionType.Default);
                var modDir = GetDefaultDirectory();

                if (!collection.HasValue || modDir is null)
                {
                    Plugin.Log.Error("Failed to get Penumbra default collection or mod directory");
                    tcs.TrySetResult(false);
                    return;
                }

                var result = TrySet.Invoke(collection.Value.Id, modDir!, true, modName);
                if (result is PenumbraApiEc.Success or PenumbraApiEc.NothingChanged)
                {
                    Plugin.Log.Information($"Enable mod {modName} in default collection");

                    try
                    {
                        File.Delete(downloadPath);
                        Plugin.Log.Information($"Deleted installation pmp: {downloadPath}");
                    }
                    catch (Exception ex)
                    {
                        Plugin.Log.Warning(ex, $"Failed to delete installation pmp: {downloadPath}");
                    }

                    tcs.TrySetResult(true);
                }
                else
                {
                    Plugin.Log.Error($"Penumbra returned {Enum.GetName(result)} from TrySetMod");
                    tcs.TrySetResult(false);
                }
            }
            catch (IpcNotReadyError ex)
            {
                Plugin.Log.Error(ex, $"IPC not ready while enabling mod {modName}.");
                tcs.TrySetResult(false);
            }
        }

        var subscriber = ModAdded.Subscriber(pluginInterface, OnModAdded);

        try
        {
            var result = await tcs.Task.WaitAsync(linkedCts.Token);
        }
        catch (OperationCanceledException) when (timeoutCts.IsCancellationRequested)
        {
            Plugin.Log.Warning($"Penumbra installation timeout for mod: {modName}");
        }
        finally
        {
            subscriber.Dispose();
        }
    }

    public string? GetDefaultDirectory()
    {
        try
        {
            return GetDirectory.Invoke();
        }
        catch (IpcNotReadyError)
        {
            return null;
        }
    }

    public bool IsModInstalled(string modName) => TryGetMod(modName, out _);

    public bool IsPenumbraAvailable()
    {
        return IsInstalled() && IsPenumbraEnabled();
    }

    public string? GetModVersion(string modName) => TryGetMod(modName, out var mod) ? mod.Version : null;

    public DirectoryInfo? GetModPath(string modName) => TryGetMod(modName, out var mod) ? mod.ModPath : null;

    public bool DeleteMod(string modName)
    {
        if (!IsPenumbraAvailable())
            return false;

        try
        {
            var response = DeleteMOD.Invoke(string.Empty, modName);
            if (response == PenumbraApiEc.Success) return true;

            if (response != PenumbraApiEc.NothingChanged)
            {
                Plugin.Log.Error($"Failed to delete mod: Recieve {Enum.GetName(response)} from Penumbra API");
                Plugin.Notification.Error(Localization.Error_ModpackDelete);
            }
            
            return false; 
        }
        catch(IpcNotReadyError)
        {
            Plugin.Log.Error("Failed to delete mod: IPC Not Ready");
            return false;
        }
    }

    public Task<bool> InstallMod(string downloadPath, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();

        if (!IsPenumbraAvailable())
            return Task.FromResult(false);

        try
        { 
            var response = InstallMOD.Invoke(downloadPath);
            if (response == PenumbraApiEc.Success) 
                return Task.FromResult(true);

            if (response != PenumbraApiEc.NothingChanged)
            {
                Plugin.Log.Error($"Failed to install mod: Recieve {Enum.GetName(response)} from Penumbra");
                Plugin.Notification.Error(Localization.Error_ModpackInstall);
            }
            return Task.FromResult(false);
        }
        catch (IpcNotReadyError)
        {
            Plugin.Log.Error("Failed to install mod: IPC Not Ready");
            return Task.FromResult(false);
        }
    }
}
