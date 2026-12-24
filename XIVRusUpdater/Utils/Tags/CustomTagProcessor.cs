using Lumina.Text;
using System;
using System.Collections.Generic;
using System.Text;
using XIVRusUpdater.Utils.Tags.Handlers;

namespace XIVRusUpdater.Utils.Tags;

public sealed class CustomTagProcessor
{
    private readonly ICustomTagHandler[] handlers;

    public CustomTagProcessor(params ICustomTagHandler[] tagHandler)
    {
        handlers = tagHandler;
    }

    public void Process(ref SeStringBuilder builder, ReadOnlySpan<byte> text, in TagContext context)
    {
        while(!text.IsEmpty)
        {
            int start = text.IndexOf("{{"u8);
            if(start == -1)
            {
                builder.Append(text);
                break;
            }
            if(start > 0)
            {
                builder.Append(text[..start]);
            }
            text = text[(start + 2)..];

            int end = text.IndexOf("}}"u8);
            if(end == -1)
            {
                builder.Append("{{"u8);
                builder.Append(text);
                break;
            }

            var tagContent = text[..end].Trim(" "u8);
            Resolve(ref builder, tagContent, in context);
            text = text[(end + 2)..];
        }
    }

    public void Resolve(ref SeStringBuilder builder, ReadOnlySpan<byte> tagContent, in TagContext context)
    {
        if (tagContent.IsEmpty)
            return;

        int openParam = tagContent.IndexOf("("u8);
        int closeParam = tagContent.IndexOf(")"u8);
        ReadOnlySpan<byte> name, args;
        if (openParam != -1 && closeParam > openParam)
        {
            name = tagContent[..openParam].Trim(" "u8);
            args = tagContent[(openParam + 1)..closeParam].Trim(" "u8);
        }
        else
        {
            name = tagContent;
            args = ReadOnlySpan<byte>.Empty;
        }

        foreach (var handler in handlers)
        {
            if(handler.Tag.SequenceEqual(name))
            {
                handler.Resolve(ref builder, args, in context);
                return;
            }
        }

        context.AppendOriginalPayload(ref builder);
    }
}
