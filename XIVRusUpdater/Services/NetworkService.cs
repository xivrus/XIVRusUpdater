using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using XIVRusUpdater.Core.Components;
using XIVRusUpdater.Models;
using XIVRusUpdater.Resource;
using XIVRusUpdater.Utils.Extentions;
using XIVRusUpdater.Utils.States;
using static XIVRusUpdater.Utils.Extentions.HttpClientProgressExtensions;
using Action = System.Action;

namespace XIVRusUpdater.Services;

public class NetworkService
{
    private static readonly HttpClient Client = CreateClient();
    
    public event Action? OnTranslationInstalled;
    public event Action? OnPenumbraInstalled;

    private readonly SemaphoreSlim checkLock = new(1, 1);
    private readonly SemaphoreSlim downloadLock = new(1, 1);
    private const int SourceProbeSize = 2 * 1024 * 1024;
    private const int MaxDownloadAttempts = 3;

    private static HttpClient CreateClient()
    {
        var client = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(10)
        };

        client.DefaultRequestHeaders.UserAgent.ParseAdd($"XIVRusUpdater/{Plugin.PluginInterface.Manifest.AssemblyVersion}");

        return client;
    }

    private static async Task<TranslationManifest?> FetchBranchAsync(string source, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await Client.GetAsync(source, cancellationToken);
            response.EnsureSuccessStatusCode();

            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            var manifest = JsonConvert.DeserializeObject<TranslationManifest>(json);

            if (manifest == null || string.IsNullOrWhiteSpace(manifest.TranslationVersion) || string.IsNullOrWhiteSpace(manifest.ModpackVersion))
                return null;

            return manifest;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return null;
        }
        catch (Exception ex)
        {
            Plugin.Log.Warning($"Branch source failed: {source}. {ex.Message}");
            return null;
        }
    }

    private async Task<TranslationManifest?> RefreshBranchStatusAsync(CancellationToken token)
    {
        var sources = UpdateService.GetBranchSources().Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().ToArray();

        if (sources.Length == 0)
            return null;

        using var cancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(token);

        var pending = sources.Select(source => FetchBranchAsync(source, cancellationTokenSource.Token)).ToList();

        while (pending.Count > 0)
        {
            var completed = await Task.WhenAny(pending);
            pending.Remove(completed);

            var manifest = await completed;

            if (manifest == null)
                continue;

            cancellationTokenSource.Cancel();
            await Task.WhenAll(pending);

            return manifest;
        }

        return null;
    }

    public async Task CheckForUpdates(CancellationToken token)
    {
        if (!await checkLock.WaitAsync(0, token)) return;

        Plugin.State.IsChecking = true;
        try
        {
            Plugin.Log.Information("Update Check started");
            Plugin.Instance.Configuration.LastUpdateCheck = DateTime.Now;

            if (!await RefreshAsync(token)) return;
            Plugin.Instance.Configuration.LastSuccessfulUpdate = DateTime.Now;

            if (!Plugin.Instance.Configuration.AutoDownloadUpdates)
            {
                if(Plugin.State.Penumbra.UpdateAvailable || Plugin.State.Translation.UpdateAvailable)
                    Plugin.Notification.Information(Localization.Information_UpdateAvailable, (Localization.UpdateAction, () => _ = DownloadFromNotificationAsync()));
                return;
            }

            token.ThrowIfCancellationRequested();

            await DownloadAvailableUpdatesAsync(token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            Plugin.Log.Information("Update Check canceled");
        }
        catch (Exception ex)
        {
            Plugin.Log.Error(ex, "CheckForUpdates failed");
        }
        finally
        {
            Plugin.Instance.Configuration.Save();
            Plugin.State.IsChecking = false;
            checkLock.Release();
        }
    }

    private async Task DownloadFromNotificationAsync()
    {
        var token = Plugin.Instance.LifetimeToken;

        await DownloadAvailableUpdatesAsync(token);
    }

    public async Task DownloadAvailableUpdatesAsync(CancellationToken token)
    {
        if (!await downloadLock.WaitAsync(0, token))
            return;

        try
        {
            var tasks = new List<Task>();

            if (Plugin.State.Penumbra.UpdateAvailable)
                tasks.Add(DownloadLatestModAsync(token));

            if (Plugin.State.Translation.UpdateAvailable)
                tasks.Add(DownloadLatestTranslationAsync(token));

            if (tasks.Count > 0)
                await Task.WhenAll(tasks);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            Plugin.Log.Information("Update download canceled");
        }
        catch (Exception ex)
        {
            Plugin.Log.Error(ex, "Download updates failed");
        }
        finally
        {
            downloadLock.Release();
        }
    }

    public async Task<bool> RefreshAsync(CancellationToken cancellationToken)
    {
        string? installedTranslationVersion = null;
        string? penumbraVersion = null;
        string? installedPenumbraVersion = null;

        try
        {
            Plugin.State.RemoteStatusKnown = false;

            var engine = TranslationEngines.Get(Plugin.Instance.Configuration.EngineId);

            if (engine == null)
                return false;

            Plugin.State.PenumbraEnabled = Plugin.PenumbraApi.IsPenumbraAvailable();

            var penumbraManifest = Plugin.State.Penumbra;
            var translationManifest = Plugin.State.Translation;

            penumbraManifest.Installed = Plugin.PenumbraApi.IsModInstalled(engine.ModName);
            translationManifest.Installed = !Plugin.ExcelLayer.parser.IsResourceEmpty();

            installedTranslationVersion = Plugin.ExcelLayer.parser.Version;
            if (string.IsNullOrWhiteSpace(installedTranslationVersion))
                installedTranslationVersion = Plugin.Instance.Configuration.LastInstalledVersion;

            penumbraVersion = Plugin.State.PenumbraEnabled && penumbraManifest.Installed ? Plugin.PenumbraApi.GetModVersion(engine.ModName) : null;

            installedPenumbraVersion = !string.IsNullOrWhiteSpace(penumbraVersion) ? penumbraVersion : Plugin.Instance.Configuration.LastInstalledPenumbra;

            var remote = await RefreshBranchStatusAsync(cancellationToken);

            cancellationToken.ThrowIfCancellationRequested();
            if (remote == null)
                return false;

            Plugin.Instance.Configuration.LastKnownRemoteVersion = translationManifest.RemoteVersion = remote.TranslationVersion;
            penumbraManifest.RemoteVersion = remote.ModpackVersion;

            if (!translationManifest.Installed)
            {
                translationManifest.UpdateAvailable = true;
            }
            else if (!string.IsNullOrWhiteSpace(installedTranslationVersion))
            {
                translationManifest.UpdateAvailable = installedTranslationVersion != remote.TranslationVersion;
            }

            if (!Plugin.State.PenumbraEnabled)
            {
                penumbraManifest.UpdateAvailable = false;
            }
            else if (!penumbraManifest.Installed)
            {
                penumbraManifest.UpdateAvailable = true;
            }
            else if (!string.IsNullOrWhiteSpace(installedPenumbraVersion))
            {
                penumbraManifest.UpdateAvailable = installedPenumbraVersion != remote.ModpackVersion;
            }

            Plugin.State.LastRemoteStatus = remote;
            Plugin.State.RemoteStatusKnown = true;
            return true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;   // Rethrow techique. Pass to exception to next call stack element
        }
        catch (Exception ex)
        {
            Plugin.Log.Error(ex, "Refresh failed");
            return false;
        }
        finally
        {
            if (!string.IsNullOrWhiteSpace(installedTranslationVersion))
                Plugin.State.Translation.Version = installedTranslationVersion;

            if (!string.IsNullOrWhiteSpace(installedPenumbraVersion))
                Plugin.State.Penumbra.Version = installedPenumbraVersion;

            if (!string.IsNullOrWhiteSpace(penumbraVersion))
                Plugin.Instance.Configuration.LastInstalledPenumbra = penumbraVersion;
        }
    }

    public async Task DownloadLatestModAsync(CancellationToken token)
    {
        try
        {
            var release = Plugin.State.LastRemoteStatus;
            if (release == null)
                return;

            var targetDir = Plugin.PenumbraApi.GetDefaultDirectory() ?? Path.GetTempPath();

            var download = await DownloadVerifiedAsync(release.ModpackUrls, release.ModpackHash, targetDir, Plugin.State.Penumbra.Download, token);

            if (download is not { } file)
                return;

            Plugin.Log.Info($"Downloading {Path.GetFileName(file.Path)} successful complete (hash verified: {file.Verified})");

            token.ThrowIfCancellationRequested();

            if (!await UpdateService.InstallDownloadedPenumbraAsync(file.Path, token))
            {
                UpdateFileHelper.TryDelete(file.Path);
                return;
            }

            Plugin.State.Penumbra.Version = Plugin.Instance.Configuration.LastInstalledPenumbra = release.ModpackVersion;
            Plugin.State.Penumbra.UpdateAvailable = false;

            OnPenumbraInstalled?.Invoke();
        }
        catch(OperationCanceledException) when (token.IsCancellationRequested)
        {
            Plugin.Log.Warning("Modpack download canceled");
        }
        catch(Exception ex)
        {
            Plugin.Log.Error(ex, "Error in modpack download");
            Plugin.Notification.Error(Localization.Error_ModpackDownload);
        }
    }

    public async Task DownloadLatestTranslationAsync(CancellationToken token)
    {
        try
        {
            var release = Plugin.State.LastRemoteStatus;
            if (release == null)
                return;

            var download = await DownloadVerifiedAsync(release.TranslationUrls, release.TranslationHash, Path.GetTempPath(), Plugin.State.Translation.Download, token);

            if (download is not { } file)
                return;

            try
            {
                token.ThrowIfCancellationRequested();

                var installed = await UpdateService.InstallDownloadedVersionAsync(file.Path, file.Verified);
                if (!installed)
                    return;

                Plugin.State.Translation.Version = Plugin.Instance.Configuration.LastInstalledVersion = release.TranslationVersion;
                Plugin.State.Translation.UpdateAvailable = false;
                Plugin.State.Translation.Installed = true;

                OnTranslationInstalled?.Invoke();
            }
            finally
            {
                UpdateFileHelper.TryDelete(file.Path);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            Plugin.Log.Warning("Translation download canceled");
        }
        catch (Exception ex)
        {
            Plugin.Log.Error(ex, "Error in translation download");
            Plugin.Notification.Error(Localization.Error_TranslationDownload);
        }
    }

    private static async Task<DownloadSourceInfo?> GetFastestSource(IEnumerable<string> sources, CancellationToken token)
    {
        var tasks = sources.Select(async source =>
        {
            var stopwatch = new Stopwatch();
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, source);
                request.Headers.Range = new RangeHeaderValue(0, SourceProbeSize);

                stopwatch.Start();
                using var response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);

                if (!response.IsSuccessStatusCode)
                {
                    Plugin.Log.Warning($"Download source unavailable: {source}. HTTP {(int)response.StatusCode}");
                    
                    return (Url: source, FileName: string.Empty, SpeedMbps: 0.0, Success: false);
                }

                await using var stream = await response.Content.ReadAsStreamAsync(token);

                byte[] buffer = new byte[8192];
                int totalBytes = 0;

                while (totalBytes < SourceProbeSize)
                {
                    int bytesToRead = Math.Min(buffer.Length, SourceProbeSize - totalBytes);

                    int read = await stream.ReadAsync(buffer.AsMemory(0, bytesToRead), token);

                    if (read == 0)
                        break;

                    totalBytes += read;
                }
                stopwatch.Stop();

                double seconds = stopwatch.Elapsed.TotalSeconds;
                double speedMBps = totalBytes / (1024.0*1024.0) / seconds;

                string? fileName = response.Content.Headers.ContentDisposition?.FileNameStar ?? response.Content.Headers.ContentDisposition?.FileName;

                if (string.IsNullOrWhiteSpace(fileName))
                    fileName = Path.GetFileName(new Uri(source).AbsolutePath);

                fileName = fileName?.Trim('"') ?? string.Empty;

                if (string.IsNullOrWhiteSpace(fileName))
                {
                    Plugin.Log.Warning($"Download source has no valid filename: {source}");

                    return ( Url: source, FileName: string.Empty, SpeedMbps: 0.0, Success: false );
                }

                Plugin.Log.Debug($"Download link ({source}) checked. Speed: {speedMBps} MB/s");
                return (Url: source, FileName: fileName, SpeedMbps: speedMBps, Success: true);
            }
            catch (OperationCanceledException ex)
            {
                Plugin.Log.Warning($"Download source timed out or was canceled: {source}. {ex.Message}");
                
                return (Url: source, FileName: string.Empty, SpeedMbps: 0.0, Success: false);
            }
            catch (HttpRequestException ex)
            {
                Plugin.Log.Warning($"Download source connection failed: {source}. {ex.Message}");
                
                return (Url: source, FileName: string.Empty, SpeedMbps: 0.0, Success: false);
            }
            catch (Exception ex)
            {
                Plugin.Log.Warning($"Download source check failed: {source}. {ex.Message}");
                
                return (Url: source, FileName: string.Empty, SpeedMbps: 0.0, Success: false);
            }
            finally
            {
                stopwatch.Stop();
            }
        });

        var results = await Task.WhenAll(tasks);

        var bestSource = results.Where(x => x.Success && x.SpeedMbps > 0).OrderByDescending(x => x.SpeedMbps).FirstOrDefault();

        if (!bestSource.Success)
        {
            Plugin.Log.Warning("No available download sources found.");
            Plugin.Notification.Warning(Localization.Warning_NoDownloadSource);
            return null; 
        }

        Plugin.Log.Debug($"Best download source picked. Url: {bestSource.Url}, Speed: {bestSource.SpeedMbps:F2}");

        return new DownloadSourceInfo
        {
            Url = bestSource.Url,
            FileName = bestSource.FileName
        };
    }

    public static async Task<bool> DownloadRemoteAsync(string url, string targetFile, DownloadState state, CancellationToken token)
    {
        state.IsDownloading = true;
        state.CurrentSource = url;
        state.Error = null;
        state.FileName = Path.GetFileName(targetFile);
        state.DownloadedBytes = 0;
        state.TotalBytes = 0;
        state.SpeedMBps = 0;

        try
        {
            var progress = new Progress<DownloadProgressInfo>(p =>
            {
                state.DownloadedBytes = p.DownloadedBytes;
                state.TotalBytes = p.TotalBytes;
                state.SpeedMBps = p.SpeedMBps;
            });

            await using var file = File.Create(targetFile);

            await Client.DownloadDataAsync(url, file, progress, token);

            return true;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw; // Rethrow to upper stack caller
        }
        catch (Exception ex)
        {
            state.Error = ex.Message;
            Plugin.Log.Error($"Download Error: {ex.Message}");
            return false;
        }
        finally
        {
            state.IsDownloading = false;
        }
    }

    private static async Task<VerifiedDownload?> DownloadVerifiedAsync(IEnumerable<string> sources, string? expectedHash, string targetDir, DownloadState state, CancellationToken token)
    {
        var all = sources.ToList();
        if (all.Count == 0)
        {
            Plugin.Log.Warning("No download sources provided.");
            Plugin.Notification.Warning(Localization.Warning_NoSourceProvided);
            return null;
        }

        var failed = new HashSet<string>();
        
        for (var attempt = 1; attempt <= MaxDownloadAttempts; attempt++)
        {
            token.ThrowIfCancellationRequested();

            var candidates = all.Where(x => !failed.Contains(x)).ToList();
            var source = await GetFastestSource(candidates.Count > 0 ? candidates : all, token);
            
            if (source != null)
            {
                Plugin.Log.Debug($"Faster avaible source: {source.Url}");
                var target = Path.Combine(targetDir, Path.GetFileName(source.FileName));

                if (await DownloadRemoteAsync(source.Url, target, state, token))
                {
                    if (string.IsNullOrWhiteSpace(expectedHash))
                        return new VerifiedDownload(target, false);

                    var actual = await UpdateFileHelper.ComputeSha256Async(target, token);
                    if (string.Equals(actual, expectedHash.Trim(), StringComparison.OrdinalIgnoreCase))
                        return new VerifiedDownload(target, true);

                    Plugin.Log.Warning($"Hash mismatch (attempt {attempt}/{MaxDownloadAttempts}): {source.Url}. Expected {expectedHash}, got {actual}");
                    state.Error = "Hash mismatch";
                    failed.Add(source.Url);
                }

                UpdateFileHelper.TryDelete(target);
            }

            Plugin.Log.Warning("Download attempt failed");
            if (attempt < MaxDownloadAttempts)
                await Task.Delay(TimeSpan.FromSeconds(2 * attempt), token);
        }

        Plugin.Log.Error("Download failed after all attempts");
        Plugin.Notification.Error(Localization.Error_ConnectionUnstable);
        return null;
    }

    public sealed class DownloadSourceInfo
    {
        public string Url { get; init; } = string.Empty;

        public string FileName { get; init; } = string.Empty;
    }

    private readonly record struct VerifiedDownload(string Path, bool Verified);
}

public static class UpdateFileHelper
{
    public static async Task<string> ComputeSha256Async(string path, CancellationToken token)
    {
        await using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        return Convert.ToHexString(await SHA256.HashDataAsync(fs, token));
    }

    public static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch { }
    }

    public static async Task ExtractFirePatchAsync(string zipPath, string resourceDir)
    {
        Directory.CreateDirectory(resourceDir);

        using var archive = ZipFile.OpenRead(zipPath);

        var root = Path.GetFullPath(resourceDir);

        foreach (var entry in archive.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name))
                continue;

            var destinationPath = Path.GetFullPath(Path.Combine(resourceDir, entry.FullName));

            if (!destinationPath.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"Invalid path in archive: {entry.FullName}");
            }

            Directory.CreateDirectory(Path.GetDirectoryName(destinationPath)!);

            using var input = entry.Open();

            await using var output = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None, bufferSize: 1024 * 64, useAsync: true);

            await input.CopyToAsync(output);
        }
    }
}

public class UpdateService
{
    public static IEnumerable<string> GetBranchSources()
    {
        var engine = TranslationEngines.Get(Plugin.Instance.Configuration.EngineId);

        if (engine == null || string.IsNullOrWhiteSpace(engine.ApiUrl))
            return Array.Empty<string>();

        var branch = Plugin.Instance.Configuration.Channel == UpdateChannel.Beta ? "test" : "release";
        var engineUrl = $"{engine.ApiUrl.TrimEnd('/')}/branches/{branch}.json";

        return Plugin.Instance.Configuration.Channel == UpdateChannel.Beta ? [engineUrl]
        : [engineUrl, $"https://github.com/xivrus/xiv_ru_weblate/releases/latest/download/{branch}.json"];
    }

    public static async Task<bool> InstallDownloadedVersionAsync(string filePath, bool cleanInstall)
    {
        var resourceDir = Plugin.ExcelLayer.parser.GetResourceDir();

        try
        {
            if (!cleanInstall)
            {
                Plugin.Log.Debug("Clean install picked");
                await UpdateFileHelper.ExtractFirePatchAsync(filePath, resourceDir);
                return true;
            }

            Plugin.Log.Debug("Existing install picked");
            var newDir = resourceDir + ".new";
            if (Directory.Exists(newDir))
                Directory.Delete(newDir, true);

            await UpdateFileHelper.ExtractFirePatchAsync(filePath, newDir);

            if (Directory.Exists(resourceDir))
                Directory.Delete(resourceDir, true);
            Directory.Move(newDir, resourceDir);
            return true;
        }
        catch (Exception ex)
        {
            Plugin.Log.Error($"Failed to install transaltion: {ex}");
            Plugin.Notification.Error(Localization.Error_UnpackTranslation);
            return false;
        }
    }

    public static async Task<bool> InstallDownloadedPenumbraAsync(string filePath, CancellationToken ct)
    {
        var engine = TranslationEngines.Get(Plugin.Instance.Configuration.EngineId);

        Plugin.PenumbraApi.DeleteMod(engine!.ModName);

        _ = Plugin.PenumbraApi.WaitForModAddedAsync(engine.ModName, filePath, ct);

        bool isInstall = await Plugin.PenumbraApi.InstallMod(filePath, ct);

        Plugin.Log.Information($"Modpack has been queued for installation in Penumbra. Status: {isInstall}");
        Plugin.Notification.Information(Localization.Information_WaitUnpack);

        return isInstall;
    }
}
