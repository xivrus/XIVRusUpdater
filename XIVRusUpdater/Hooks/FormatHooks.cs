using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using Dalamud.Utility;
using Dalamud.Utility.Signatures;
using ECommons.Reflection;
using FFXIVClientStructs.FFXIV.Client.System.String;
using FFXIVClientStructs.FFXIV.Component.Text;
using FFXIVClientStructs.STD;
using InteropGenerator.Runtime;
using Lumina.Text;
using Lumina.Text.Payloads;
using Lumina.Text.ReadOnly;
using System;
using System.Collections.Generic;
using System.Text;
using XIVRusUpdater.Utils.State;
using XIVRusUpdater.Utils.Tags;
using XIVRusUpdater.Utils.Tags.Handlers;

namespace XIVRusUpdater.Hooks;

using FormatDelegate = TextModule.Delegates.FormatString;
public unsafe class FormatHooks : IDisposable
{
    private readonly LoginState _loginState;
    private readonly CustomTagProcessor tagProcessor = new(new CaseTagHandler());
    private readonly Configuration config;


    [Signature("48 89 5C 24 ?? 48 89 6C 24 ?? 48 89 74 24 ?? 57 48 83 EC ?? 83 B9 ?? ?? ?? ?? 00 49 8B F9 49 8B F0", DetourName = nameof(FormatDetour))]
    private Hook<FormatDelegate>? formatHook = null!;

    public FormatHooks(IGameInteropProvider provider, LoginState state, Configuration configuration)
    {
        _loginState = state;
        config = configuration;

        provider.InitializeFromAttributes(this);

        state.Login += EnableAll;
        state.Logout += DisableAll;

        if (state.IsLoggedIn)
            EnableAll();
    }

    public void EnableAll() => formatHook?.Enable();

    public void DisableAll() => formatHook?.Disable();

    public void Dispose()
    {
        DisableAll();
        _loginState.Login -= EnableAll;
        _loginState.Logout -= DisableAll;

        _loginState.Dispose();
        formatHook?.Dispose();
    }

    private bool FormatDetour(TextModule* thisPtr, CStringPointer input, StdDeque<TextParameter>* parameter, Utf8String* output)
    {
        var formatString = input.AsReadOnlySeString();
        bool shouldPringLog = formatString.ToMacroString().StartsWith("[nom:");

        if(shouldPringLog)
            Plugin.Log.Info($"Input string to format: {formatString.ToMacroString()}");

        if (formatString.IsEmpty || formatString.IsTextOnly())
            return formatHook!.Original(thisPtr, input, parameter, output);

        if (shouldPringLog)
            Plugin.Log.Info("MacroString contain something except Text");
        using var rssb = new RentedSeStringBuilder();

        try
        {
            
            var builder = rssb.Builder;
            if (shouldPringLog)
                Plugin.Log.Info("Before payloads");
            ResolvePayloads(ref builder, formatString);
            if (shouldPringLog)
                Plugin.Log.Info("After payloads");

            fixed (byte* newInput = rssb.GetViewAsSpan())
                return formatHook!.Original(thisPtr, newInput, parameter, output);
        }
        catch (Exception ex)
        {
            Plugin.Log.Warning(ex, "Failed to process format string");
        }
        
        return formatHook!.Original(thisPtr, input, parameter, output);
    }

    private void ResolvePayloads(ref SeStringBuilder builder, ReadOnlySeString source)
    {
        foreach (var payload in source)
        {
            if (payload.Type == ReadOnlySePayloadType.Macro
                && payload.MacroCode == MacroCode.String
                && payload.TryGetExpression(out var expression)
                && expression.TryGetString(out var text))
            {
                var context = new TagContext(payload, config);
                tagProcessor.Process(ref builder, text.Data.Span, in context);
            }
            else if (payload.Type == ReadOnlySePayloadType.Macro
                && payload.MacroCode == MacroCode.Split
                && payload.TryGetExpression(out var input, out var separator, out var index)
                && input.TryGetString(out var inputText)
                && separator.TryGetString(out var separatorText)
                && index.TryGetUInt(out var indexValue))
            {
                builder.BeginMacro(MacroCode.Split).BeginStringExpression();
                ResolvePayloads(ref builder, inputText);
                builder.EndExpression().AppendStringExpression(separatorText.AsSpan()).AppendUIntExpression(indexValue).EndMacro();
            }
            else
            {
                builder.Append(payload);
            }
        }
    }
}
