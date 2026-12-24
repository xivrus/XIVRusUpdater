using Lumina.Text;
using Lumina.Text.ReadOnly;
using System;
using System.Collections.Generic;
using System.Text;

namespace XIVRusUpdater.Utils.Tags;

public interface ICustomTagHandler
{
    ReadOnlySpan<byte> Tag { get; }

    void Resolve(ref SeStringBuilder builder, ReadOnlySpan<byte> arg, in TagContext context);

    void AppendFallback(ref SeStringBuilder builder, ReadOnlySpan<byte> arg, in TagContext context);
}

public readonly ref struct TagContext
{
    public readonly ReadOnlySePayload Payload;
    public readonly Configuration config;

    public TagContext(ReadOnlySePayload originalPayload, Configuration conf)
    {
        Payload = originalPayload;
        config = conf;
    }

    public void AppendOriginalPayload(ref SeStringBuilder builder)
    {
        builder.Append(Payload);
    }
}
