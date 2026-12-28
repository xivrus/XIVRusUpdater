using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Colors;
using Dalamud.Interface.Components;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using InteropGenerator.Runtime;
using System;
using System.ComponentModel;
using System.Linq;
using System.Numerics;
using XIVRusUpdater.Core.Components;
using XIVRusUpdater.Resource;
using MIA.Padezh;
using PadezhCase = MIA.Padezh.Case;

namespace XIVRusUpdater.Windows;

public class ConfigWindow : Window, IDisposable
{
    private readonly Configuration _config;

    public ConfigWindow() : base($"{Localization.TranslationConfiguration}###XIVConfig")
    {
        _config = Plugin.Instance.Configuration;

        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(375, 330),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue)
        };
        SizeCondition = ImGuiCond.FirstUseEver;
        Flags |= ImGuiWindowFlags.NoCollapse;
        ShowCloseButton = false;
        AllowPinning = false;
        AllowClickthrough = false;
    }

    public void Dispose() { }

    public override void Draw()
    {
        using(var header = ImRaii.Header(Localization.General, ImGuiTreeNodeFlags.DefaultOpen))
        {
            if(header.Success)
            {
                using (var child = ImRaii.Child("GeneralSettings", new Vector2(0, 120) * ImGuiHelpers.GlobalScale, true))
                {
                    if (child.Success)
                    {
                        var currentEngine = TranslationEngines.Get(_config.EngineId);
                        
                        ImGui.SameLine();

                        using (var combo = ImRaii.Combo(Localization.TranslationEngine, currentEngine?.DisplayName ?? Localization.Unknown))
                        {
                            if (combo.Success)
                            {
                                foreach (var engine in TranslationEngines.All)
                                {
                                    bool selected = engine.Id == _config.EngineId;

                                    if (ImGui.Selectable(engine.DisplayName, selected))
                                    {
                                        _config.EngineId = engine.Id;
                                        _config.Save();
                                        Plugin.Instance.ForceUpdateCheck();
                                    }

                                    if (selected)
                                        ImGui.SetItemDefaultFocus();
                                }
                            }
                        }

                        var showNotify = _config.ShowNotifications;
                        var showChangelog = _config.ShowChangelogAfterUpdate;
                        var englishSay = _config.AllowSayInEnglish;
                        
                        if (ImGui.Checkbox(Localization.ShowNotifications, ref showNotify))
                        {
                            _config.ShowNotifications = showNotify;
                            _config.Save();
                        }
                        if (ImGui.Checkbox(Localization.ShowChangelogAfterUpdate, ref showChangelog))
                        {
                            _config.ShowChangelogAfterUpdate = showChangelog;
                            _config.Save();
                        }
                        if(ImGui.Checkbox(Localization.AcceptEnglishQuestPhrases, ref englishSay))
                        {
                            _config.AllowSayInEnglish = englishSay;
                            _config.Save();
                            if (englishSay) Plugin.questHook.EnableAll();
                            else Plugin.questHook.DisableAll();
                        }

                        ImGui.SameLine();

                        ImGuiComponents.HelpMarker(Localization.AcceptEnglishQuestPhrases_Description);
                    }
                }
            }
        }

        var parser = Plugin.ExcelLayer.parser;

        using (var header = ImRaii.Header(Localization.Components, ImGuiTreeNodeFlags.DefaultOpen))
        {
            if (header.Success)
            {
                
                using(ImRaii.PushColor(ImGuiCol.Text, ImGuiColors.DalamudYellow))
                {
                    ImGui.TextWrapped(Localization.RebootImportance);
                }

                if (ImGui.Button(Localization.EnableAll))
                {
                    _config.DisabledComponents.Clear();
                    parser.UpdateFilter();
                    _config.Save();
                }

                ImGui.SameLine();

                if (ImGui.Button(Localization.DisableAll))
                {
                    _config.DisabledComponents.Clear();
                    foreach (var component in TranslationComponents.Normal)
                        _config.DisabledComponents.Add(component.Id);

                    parser.UpdateFilter();
                    _config.Save();
                }

                ImGui.Separator();

                foreach (var component in TranslationComponents.Normal)
                {
                    
                    bool enabled = !_config.DisabledComponents.Contains(component.Id);

                    if (ImGui.Checkbox(component.DisplayName, ref enabled))
                    {
                        if (enabled)
                            _config.DisabledComponents.Remove(component.Id);
                        else
                            _config.DisabledComponents.Add(component.Id);

                        parser.UpdateFilter();
                        _config.Save();
                    }

                    ImGui.SameLine();

                    ImGuiComponents.HelpMarker(component.Description);
                }
            }
        }

        using (var header = ImRaii.Header(Localization.ThirdPartyHeader, ImGuiTreeNodeFlags.None))
        {
            if (header.Success)
            {
                using (ImRaii.PushColor(ImGuiCol.Text, ImGuiColors.DalamudYellow))
                {
                    ImGui.TextWrapped(Localization.ThirdPartyNotice);
                }

                if (ImGui.Button(Localization.EnableAll))
                {
                    _config.PluginCompatability.Clear();
                    foreach (var component in TranslationComponents.Plugin)
                        _config.PluginCompatability.Add(component.Id);

                    parser.UpdateFilter();
                    _config.Save();
                }

                ImGui.SameLine();

                if (ImGui.Button(Localization.DisableAll))
                {
                    _config.PluginCompatability.Clear();
                    parser.UpdateFilter();
                    _config.Save();
                }

                ImGui.Separator();

                foreach (var component in TranslationComponents.Plugin)
                {
                    bool disabled = _config.PluginCompatability.Contains(component.Id);

                    if (ImGui.Checkbox(component.DisplayName, ref disabled))
                    {
                        if (disabled)
                            _config.PluginCompatability.Add(component.Id);
                        else
                            _config.PluginCompatability.Remove(component.Id);

                        parser.UpdateFilter();
                        _config.Save();
                    }

                    ImGui.SameLine();

                    ImGuiComponents.HelpMarker(component.Description);
                }
            }
        }

        using (var header = ImRaii.Header(Localization.CharacterAddressHeader, ImGuiTreeNodeFlags.None))
        {
            if(header.Success)
            {
                var useCustomAddress = _config.EnableCustomAddress;

                if(ImGui.Checkbox(Localization.Enable, ref useCustomAddress))
                {
                    _config.EnableCustomAddress = useCustomAddress;
                    _config.Save();
                }

                using (ImRaii.PushColor(ImGuiCol.Text, ImGuiColors.DalamudYellow))
                {
                    ImGui.TextWrapped(Localization.CharacterAddressDisclaimer);
                }

                ImGui.Separator();

                DrawCharacterAddressEditor(_config.currentAddress);
            }
        }

        using (var header = ImRaii.Header(Localization.UpdateSection, ImGuiTreeNodeFlags.None))
        {
            if (header.Success)
            {
                using (var child = ImRaii.Child("UpdateSettings", new Vector2(0, 110) * ImGuiHelpers.GlobalScale, true))
                {
                    if (child.Success)
                    {
                        uint interval = _config.UpdateCheckIntervalMinutes;
                        if (ImGui.InputUInt(Localization.CheckIntervalMinutes, ref interval, 1, 5, Localization.FormatInterval))
                        {
                            if (interval > 4)
                            {
                                _config.UpdateCheckIntervalMinutes = interval;
                                _config.Save();
                            }
                        }
                        
                        ImGui.Spacing();

                        var autoDownload = _config.AutoDownloadUpdates;
                        
                        if (ImGui.Checkbox(Localization.AutoDownloadUpdates, ref autoDownload))
                        {
                            _config.AutoDownloadUpdates = autoDownload;
                            _config.Save();
                        }
                    }
                }
            }
        }

        using(var header = ImRaii.Header(Localization.AccessLevel, ImGuiTreeNodeFlags.None))
        {
            if (header.Success)
            {
                using (var child = ImRaii.Child("TesterSettings", new Vector2(0, 150) * ImGuiHelpers.GlobalScale, true))
                {
                    if (child.Success)
                    {
                        using (var combo = ImRaii.Combo(Localization.Channel, _config.Channel.ToString()))
                        {
                            if (combo.Success)
                            {
                                foreach (var channel in Enum.GetValues<UpdateChannel>())
                                {
                                    bool isTestChannel = channel != UpdateChannel.Stable;

                                    if (isTestChannel && !_config.TesterHumanCheck)
                                        continue;

                                    bool selected = channel == _config.Channel;

                                    if (ImGui.Selectable(channel.ToString(), selected))
                                    {
                                        _config.Channel = channel;
                                        _config.Save();
                                    }

                                    if (selected) ImGui.SetItemDefaultFocus();
                                }
                            }
                        }

                        ImGui.Separator();

                        bool testerHumanCheck = _config.TesterHumanCheck;

                        ImGui.TextWrapped(Localization.TestVersionWarning);
                        ImGui.NewLine();
                        using(ImRaii.PushColor(ImGuiCol.Text, ImGuiColors.DalamudYellow))
                        {
                            ImGui.TextWrapped(Localization.TestResponsibility);
                        }

                        if (ImGui.Checkbox(Localization.AcknowledgeTestVersionRisk, ref testerHumanCheck))
                        {
                            _config.TesterHumanCheck = testerHumanCheck;
                            _config.Save();
                        }

                    }
                }
            }
        }

        using(var header = ImRaii.Header(Localization.Information, ImGuiTreeNodeFlags.None))
        {
            if (header.Success)
            {
                using (var child = ImRaii.Child("InformationPanel", new Vector2(0, 140) * ImGuiHelpers.GlobalScale, true))
                {
                    if (child.Success)
                    {
                        ImGui.Text(Localization.LastInstalledTranslation);
                        ImGui.SameLine();
                        ImGui.TextDisabled(_config.LastInstalledVersion);

                        ImGui.Text(Localization.LastRemoteTranslation);
                        ImGui.SameLine();
                        ImGui.TextDisabled(_config.LastKnownRemoteVersion);

                        ImGui.Text(Localization.LastInstalledPenumbraMod);
                        ImGui.SameLine();
                        ImGui.TextDisabled(_config.LastInstalledPenumbra);

                        ImGui.Text(Localization.LastRemotePenumbraMod);
                        ImGui.SameLine();
                        ImGui.TextDisabled(_config.LastKnownRemotePenumbra);

                        ImGui.Text(Localization.LastUpdateCheck);
                        ImGui.SameLine();
                        ImGui.TextDisabled(_config.LastUpdateCheck.ToString("g"));

                        ImGui.Text(Localization.LastSuccessfulUpdate);
                        ImGui.SameLine();
                        ImGui.TextDisabled(_config.LastSuccessfulUpdate.ToString("g"));
                    }
                }
            }
        }
    }

    private void DrawCharacterAddressEditor(CharacterAddress? address)
    {
        if (address is null)
            return;

        using var table = ImRaii.Table("##CharacterAddressTable", 4, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.BordersInnerH);

        if (!table)
            return;

        ImGui.TableSetupColumn(Localization.CharacterAddressCase, ImGuiTableColumnFlags.WidthFixed, 240f);

        ImGui.TableSetupColumn(Localization.CharacterAddressName, ImGuiTableColumnFlags.WidthStretch);

        ImGui.TableSetupColumn(Localization.CharacterAddressSurname, ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn(string.Empty, ImGuiTableColumnFlags.WidthFixed, 32f);

        ImGui.TableHeadersRow();

        foreach (var item in AddressCases)
        {
            ImGui.TableNextRow();

            var name = item.GetName(address) ?? string.Empty;
            var surname = item.GetSurname(address) ?? string.Empty;

            ImGui.TableSetColumnIndex(0);

            ImGui.TextDisabled(item.Display);

            var phraseName = !string.IsNullOrEmpty(name) ? name : item.FallbackName;
            var phraseSurName = !string.IsNullOrEmpty(surname) ? surname : item.FallbackSurname;
            var phrase = string.Format(item.PhraseDisplay, phraseName, phraseSurName);

            ImGui.SetWindowFontScale(1.25f);
            ImGui.TextWrapped(phrase);
            ImGui.SetWindowFontScale(1.0f);

            ImGui.TableSetColumnIndex(1);

            ImGui.SetNextItemWidth(-1f);

            if (ImGui.InputText($"##{item.Id}Name", ref name, 32))
            {
                item.SetName(address, string.IsNullOrEmpty(name) ? null : name);
                _config.Save();
            }

            ImGui.TableSetColumnIndex(2);

            ImGui.SetNextItemWidth(-1f);

            if (ImGui.InputText($"##{item.Id}Surname", ref surname, 32))
            {
                item.SetSurname(address, string.IsNullOrEmpty(surname) ? null : surname);
                _config.Save();
            }

            ImGui.TableSetColumnIndex(3);

            var canCopy = !string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(surname);

            using (ImRaii.Disabled(!canCopy))
            {
                if (ImGuiComponents.IconButton(FontAwesomeIcon.Copy))
                {
                    foreach (var target in AddressCases)
                    {
                        if (target.Id == item.Id)
                            continue;

                        target.SetName(address, name);
                        target.SetSurname(address, surname);
                    }

                    _config.Save();
                }

                if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                {
                    using var tooltip = ImRaii.Tooltip();

                    ImGui.Text(Localization.FillOtherCases);
                    ImGui.Separator();
                    ImGui.TextDisabled(Localization.FillOtherCasesDescription);
                }
            }

            if (item.Case == PadezhCase.Nominative)
            {
                var canAutoDecline = !string.IsNullOrWhiteSpace(address.NominativeName) && !string.IsNullOrWhiteSpace(address.NominativeSurName);

                using var disabled = ImRaii.Disabled(!canAutoDecline);

                if (ImGuiComponents.IconButton(FontAwesomeIcon.WandMagicSparkles))
                    AutoDeclineCharacterAddress(address);

                if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                {
                    using var tooltip = ImRaii.Tooltip();

                    ImGui.Text(Localization.AutoDeclineCases);
                    ImGui.Separator();
                    ImGui.TextDisabled(Localization.AutoDeclineCasesDescription);
                }
            }
        }
    }

    private void AutoDeclineCharacterAddress(CharacterAddress address)
    {
        var name = address.NominativeName;
        var surname = address.NominativeSurName;

        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(surname))
            return;

        foreach (var item in AddressCases)
        {
            if (item.Case == PadezhCase.Nominative)
                continue;

            item.SetName(address, Padezh.Decline(NamePart.FirstName, name, item.Case));
            item.SetSurname(address, Padezh.Decline(NamePart.LastName, surname, item.Case));
        }

        _config.Save();
    }

    private static readonly AddressCase[] AddressCases =
    {
        new(
            "Nominative",
            Localization.CharacterAddressNominative,
            Localization.CharacterAddressNominativePhrase,
            "Клауд",
            "Страйф",
            PadezhCase.Nominative,
            x => x.NominativeName,
            (x, v) => x.NominativeName = v,
            x => x.NominativeSurName,
            (x, v) => x.NominativeSurName = v
        ),
        new(
            "Genitive",
            Localization.CharacterAddressGenitive,
            Localization.CharacterAddressGenitivePhrase,
            "Клауда",
            "Страйфа",
            PadezhCase.Genitive,
            x => x.GenitiveName,
            (x, v) => x.GenitiveName = v,
            x => x.GenitiveSurName,
            (x, v) => x.GenitiveSurName = v
        ),
        new(
            "Dative",
            Localization.CharacterAddressDative,
            Localization.CharacterAddressDativePhrase,
            "Клауду",
            "Страйфу",
            PadezhCase.Dative,
            x => x.DativeName,
            (x, v) => x.DativeName = v,
            x => x.DativeSurName,
            (x, v) => x.DativeSurName = v
        ),
        new(
            "Accusative",
            Localization.CharacterAddressAccusative,
            Localization.CharacterAddressAccusativePhrase,
            "Клауда",
            "Страйфа",
            PadezhCase.Accusative,
            x => x.AccusativeName,
            (x, v) => x.AccusativeName = v,
            x => x.AccusativeSurName,
            (x, v) => x.AccusativeSurName = v
        ),
        new(
            "Instrumental",
            Localization.CharacterAddressInstrumental,
            Localization.CharacterAddressInstrumentalPhrase,
            "Клаудом",
            "Страйфом",
            PadezhCase.Instrumental,
            x => x.InstrumentalName,
            (x, v) => x.InstrumentalName = v,
            x => x.InstrumentalSurName,
            (x, v) => x.InstrumentalSurName = v
        ),
        new(
            "Prepositional",
            Localization.CharacterAddressPrepositional,
            Localization.CharacterAddressPrepositionalPhrase,
            "Клауде",
            "Страйфе",
            PadezhCase.Prepositional,
            x => x.PrepositionalName,
            (x, v) => x.PrepositionalName = v,
            x => x.PrepositionalSurName,
            (x, v) => x.PrepositionalSurName = v
        )
    };

    private readonly record struct AddressCase(
        string Id,
        string Display,
        string PhraseDisplay,
        string FallbackName,
        string FallbackSurname,
        PadezhCase Case,
        Func<CharacterAddress, string?> GetName,
        Action<CharacterAddress, string?> SetName,
        Func<CharacterAddress, string?> GetSurname,
        Action<CharacterAddress, string?> SetSurname
    );
}
