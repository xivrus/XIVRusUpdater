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
using Lumina.Text.Expressions;
using Lumina.Text.Payloads;
using Lumina.Text.ReadOnly;
using System;
using System.Collections.Generic;
using System.Text;
using XIVRusUpdater.Utils.State;
using XIVRusUpdater.Utils.Tags;
using XIVRusUpdater.Utils.Tags.Handlers;

namespace XIVRusUpdater.Hooks;

// Thank to perchbirdd/PrefPro for whole payload processing stung, and personally Hassel for nested expression code

using FormatDelegate = TextModule.Delegates.FormatString;
public unsafe class FormatHooks : IDisposable
{
    private readonly CustomTagProcessor tagProcessor = new(new CaseTagHandler());
    private readonly Configuration config;


    [Signature("48 89 5C 24 ?? 48 89 6C 24 ?? 48 89 74 24 ?? 57 48 83 EC ?? 83 B9 ?? ?? ?? ?? 00 49 8B F9 49 8B F0", DetourName = nameof(FormatDetour))]
    private Hook<FormatDelegate>? formatHook = null!;

    public FormatHooks(IGameInteropProvider provider, Configuration configuration)
    {
        config = configuration;

        provider.InitializeFromAttributes(this);

        EnableAll();
    }

    public void EnableAll() => formatHook?.Enable();

    public void DisableAll() => formatHook?.Disable();

    public void Dispose()
    {
        DisableAll();
        formatHook?.Dispose();
    }

    private bool FormatDetour(TextModule* thisPtr, CStringPointer input, StdDeque<TextParameter>* parameter, Utf8String* output)
    {
        var formatString = input.AsReadOnlySeString();
        
        if (formatString.IsEmpty || formatString.IsTextOnly())
            return formatHook!.Original(thisPtr, input, parameter, output);

        using var rssb = new RentedSeStringBuilder();

        try
        {    
            var builder = rssb.Builder;
            
            ResolvePayloads(ref builder, formatString);
            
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
            if (payload.Type != ReadOnlySePayloadType.Macro)
            {
                builder.Append(payload);
            }
            else if (payload.MacroCode == MacroCode.String
                && payload.TryGetExpression(out var expression)
                && expression.TryGetString(out var text))
            {
                var context = new TagContext(payload, config);
                tagProcessor.Process(ref builder, text.Data.Span, in context);
            }
            else
            {
                builder.BeginMacro(payload.MacroCode);

                foreach (var expr in payload)
                {
                    ProcessExpression(ref builder, expr);
                }

                builder.EndMacro();
            }
        }
    }

    private void ProcessExpression(ref SeStringBuilder builder, ReadOnlySeExpression expr)
    {
        if (expr.TryGetInt(out var intExpr))
        {
            builder.AppendIntExpression(intExpr);
        }
        else if (expr.TryGetString(out var s))
        {
            builder.BeginStringExpression();
            ResolvePayloads(ref builder, s);
            builder.EndExpression();
        }
        else if (expr.TryGetPlaceholderExpression(out var expressionType))
        {
            builder.AppendNullaryExpression((ExpressionType)expressionType);
        }
        else if (expr.TryGetParameterExpression(out expressionType, out var e1))
        {
            builder.BeginUnaryExpression((ExpressionType)expressionType);
            ProcessExpression(ref builder, e1);
            builder.EndExpression();
        }
        else if (expr.TryGetBinaryExpression(out expressionType, out e1, out var e2))
        {
            builder.BeginBinaryExpression((ExpressionType)expressionType);
            ProcessExpression(ref builder, e1);
            ProcessExpression(ref builder, e2);
            builder.EndExpression();
        }
        else
        {
            throw new Exception($"Could not process expression {expr}");
        }
    }
}
