using Dalamud.Configuration;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;

namespace XIVRusUpdater;

[Serializable]
public class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 2;

    public string EngineId { get; set; } = "XIVRusEnglish";

    #region UI

    public bool ShowNotifications { get; set; } = true;

    public bool ShowChangelogAfterUpdate { get; set; } = true;

    public bool AllowSayInEnglish { get; set; } = true;

    #endregion

    #region Updates

    public uint UpdateCheckIntervalMinutes { get; set; } = 60;

    public bool AutoDownloadUpdates { get; set; } = true;
    #endregion

    #region Tester Access

    public bool TesterHumanCheck { get; set; }

    public UpdateChannel Channel { get; set; } = UpdateChannel.Stable;

    #endregion

    #region Appeals
    public bool EnableCustomAddress { get; set; } = true;

    [JsonProperty("Forms of address to the character")]
    public Dictionary<ulong, CharacterAddress> characterAddresses { get; set; } = new();

    [JsonIgnore]
    public CharacterAddress? currentAddress
    {
        get
        {
            var login = Plugin.Login;

            if (!login.IsLoggedIn || login.PlayerId is null)
                return null;

            var contentId = Plugin.Login.PlayerId!.Value;
            if (!characterAddresses.TryGetValue(contentId, out var character))
            {
                character = new CharacterAddress();
                characterAddresses[contentId] = character;
            }

            return character;
        }
    }

    [JsonIgnore]
    public bool UseCustomAddress => EnableCustomAddress && HasCustomAddress;

    [JsonIgnore]
    public bool HasCustomAddress => NominativeAddress is not null || GenitiveAddress is not null || AccusativeAddress is not null ||
    DativeAddress is not null || InstrumentalAddress is not null || PrepositionalAddress is not null;

    [JsonIgnore]
    public string? NominativeAddress => currentAddress is { } address ? JoinAddress(address.NominativeName, address.NominativeSurName) : null;

    [JsonIgnore]
    public string? GenitiveAddress => currentAddress is { } address ? JoinAddress(address.GenitiveName, address.GenitiveSurName) : null;

    [JsonIgnore]
    public string? AccusativeAddress => currentAddress is { } address ? JoinAddress(address.AccusativeName, address.AccusativeSurName) : null;

    [JsonIgnore]
    public string? DativeAddress => currentAddress is { } address ? JoinAddress(address.DativeName, address.DativeSurName) : null;

    [JsonIgnore]
    public string? InstrumentalAddress => currentAddress is { } address ? JoinAddress(address.InstrumentalName, address.InstrumentalSurName) : null;

    [JsonIgnore]
    public string? PrepositionalAddress => currentAddress is { } address ? JoinAddress(address.PrepositionalName, address.PrepositionalSurName) : null;

    #endregion

    #region State

    [JsonProperty("updateStates")]
    public Dictionary<string, UpdateInfo> UpdateStates { get; set; } = new();

    private UpdateInfo CurrentEngineState
    {
        get
        {
            UpdateStates ??= new Dictionary<string, UpdateInfo>();

            if (string.IsNullOrWhiteSpace(EngineId))
                EngineId = "XIVRusEnglish";

            if (!UpdateStates.TryGetValue(EngineId, out var info) || info is null)
            {
                info = new UpdateInfo();
                UpdateStates[EngineId] = info;
            }

            return info;
        }
    }

    [JsonIgnore]
    public string LastInstalledVersion
    {
        get => CurrentEngineState.LastInstalledVersion;
        set => CurrentEngineState.LastInstalledVersion = value ?? string.Empty;
    }

    [JsonIgnore]
    public string LastInstalledPenumbra
    {
        get => CurrentEngineState.LastInstalledPenumbra;
        set => CurrentEngineState.LastInstalledPenumbra = value ?? string.Empty;
    }

    [JsonIgnore]
    public string LastKnownRemoteVersion
    {
        get => CurrentEngineState.LastKnownRemoteVersion;
        set => CurrentEngineState.LastKnownRemoteVersion = value ?? string.Empty;
    }

    [JsonIgnore]
    public string LastKnownRemotePenumbra
    {
        get => CurrentEngineState.LastKnownRemotePenumbra;
        set => CurrentEngineState.LastKnownRemotePenumbra = value ?? string.Empty;
    }

    [JsonIgnore]
    public DateTime LastUpdateCheck
    {
        get => CurrentEngineState.LastUpdateCheck;
        set => CurrentEngineState.LastUpdateCheck = value;
    }

    [JsonIgnore]
    public DateTime LastSuccessfulUpdate
    {
        get => CurrentEngineState.LastSuccessfulUpdate;
        set => CurrentEngineState.LastSuccessfulUpdate = value;
    }
    #endregion

    public HashSet<string> DisabledComponents { get; set; } = [];
    public HashSet<string> PluginCompatability { get; set; } = [];

    public void Save()
    {
        Plugin.PluginInterface.SavePluginConfig(this);
    }

    private static string? JoinAddress(string? name, string? surname)
    {
        var state = Plugin.Login;
        name = string.IsNullOrWhiteSpace(name) ? null : name.Trim();
        surname = string.IsNullOrWhiteSpace(surname) ? null : surname.Trim();

        return (name, surname) switch
        {
            (null, null) => null,
            (not null, null) => $"{name} {state.PlayerSurname}",
            (null, not null) => $"{state.PlayerName} {surname}",
            _ => $"{name} {surname}"
        };
    }
}

public class CharacterAddress
{
    public string? NominativeName { get; set; }
    public string? NominativeSurName { get; set; }

    public string? GenitiveName { get; set; }
    public string? GenitiveSurName { get; set; }

    public string? AccusativeName { get; set; }
    public string? AccusativeSurName { get; set; }

    public string? DativeName { get; set; }
    public string? DativeSurName { get; set; }

    public string? InstrumentalName { get; set; }
    public string? InstrumentalSurName { get; set; }

    public string? PrepositionalName { get; set; }
    public string? PrepositionalSurName { get; set; }
}


public class UpdateInfo
{
    public string LastInstalledVersion { get; set; } = string.Empty;
    public string LastInstalledPenumbra { get; set; } = string.Empty;

    public string LastKnownRemoteVersion { get; set; } = string.Empty;
    public string LastKnownRemotePenumbra { get; set; } = string.Empty;

    public DateTime LastUpdateCheck { get; set; }
    public DateTime LastSuccessfulUpdate { get; set; }
}

public enum UpdateChannel
{
    Stable,
    Beta
}
