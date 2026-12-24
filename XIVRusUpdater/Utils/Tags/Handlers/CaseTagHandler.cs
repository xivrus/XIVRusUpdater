using Lumina.Text;
using Lumina.Text.Payloads;
using System;
using System.Collections.Generic;
using System.Text;

namespace XIVRusUpdater.Utils.Tags.Handlers;

public sealed class CaseTagHandler : ICustomTagHandler
{
    public ReadOnlySpan<byte> Tag => "case"u8;

    public void AppendFallback(ref SeStringBuilder builder, ReadOnlySpan<byte> arg, in TagContext context)
    {
        builder.BeginMacro(MacroCode.String).AppendGlobalStringExpression(1).EndMacro();
    }

    public void Resolve(ref SeStringBuilder builder, ReadOnlySpan<byte> arg, in TagContext context)
    {
        var _config = context.config;

        if(!_config.UseCustomAddress)
        {
            AppendFallback(ref builder, arg, context);
            return;
        }

        if (arg.SequenceEqual("nom"u8))
        {
            var address = _config.NominativeAddress ?? string.Empty;

            if (!string.IsNullOrEmpty(address))
            {
                builder.Append(address);
                return;
            }
        }
        else if (arg.SequenceEqual("gen"u8))
        {
            var address = _config.GenitiveAddress ?? string.Empty;

            if (!string.IsNullOrEmpty(address))
            {
                builder.Append(address);
                return;
            }
        }
        else if (arg.SequenceEqual("acc"u8))
        {
            var address = _config.AccusativeAddress ?? string.Empty;

            if (!string.IsNullOrEmpty(address))
            {
                builder.Append(address);
                return;
            }
        }
        else if (arg.SequenceEqual("dat"u8))
        {
            var address = _config.DativeAddress ?? string.Empty;

            if (!string.IsNullOrEmpty(address))
            {
                builder.Append(address);
                return;
            }
        }
        else if (arg.SequenceEqual("inst"u8))
        {
            var address = _config.InstrumentalAddress ?? string.Empty;

            if (!string.IsNullOrEmpty(address))
            {
                builder.Append(address);
                return;
            }
        }
        else if (arg.SequenceEqual("prep"u8))
        {
            var address = _config.PrepositionalAddress ?? string.Empty;

            if (!string.IsNullOrEmpty(address))
            {
                builder.Append(address);
                return;
            }
        }

        AppendFallback(ref builder, arg, context);
        return;
    }
}
