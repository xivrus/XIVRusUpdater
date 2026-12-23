using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using Dalamud.Utility;
using Dalamud.Utility.Signatures;
using ECommons.Reflection;
using FFXIVClientStructs.FFXIV.Client.System.String;
using FFXIVClientStructs.FFXIV.Component.Text;
using FFXIVClientStructs.STD;
using InteropGenerator.Runtime;
using System;
using System.Collections.Generic;
using System.Text;
using XIVRusUpdater.Utils.State;

namespace XIVRusUpdater.Hooks;

using static ImSharp.Im;
using FormatDelegate = TextModule.Delegates.FormatString;
public unsafe class FormatHooks : IDisposable
{
    private readonly LoginState _loginState;



    [Signature("48 89 5C 24 ?? 48 89 6C 24 ?? 48 89 74 24 ?? 57 48 83 EC ?? 83 B9 ?? ?? ?? ?? 00 49 8B F9 49 8B F0", DetourName = nameof(FormatDetour))]
    private Hook<FormatDelegate>? formatHook = null!;

    public FormatHooks(IGameInteropProvider provider, LoginState state)
    {
        _loginState = state;

        provider.InitializeFromAttributes(this);

        state.Login += EnableAll;
        state.Logout += DisableAll;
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

        if (formatString.IsEmpty || formatString.IsTextOnly())
            return formatHook!.Original(thisPtr, input, parameter, output);

        if(false)
        {
            using var rssb = new RentedSeStringBuilder();

            try
            {
                foreach (var expression in formatString)
                {
                    // TODO: Logic HERE
                }

                fixed (byte* newInput = rssb.GetViewAsSpan())
                    return formatHook!.Original(thisPtr, newInput, parameter, output);
            }
            catch (Exception ex)
            {
                Plugin.Log.Warning(ex, "Failed to rent SEStringBuilder");
            }
        }
        
        return formatHook!.Original(thisPtr, input, parameter, output);
    }
}
