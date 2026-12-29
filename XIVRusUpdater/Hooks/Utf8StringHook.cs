using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using Dalamud.Utility;
using FFXIVClientStructs.FFXIV.Client.System.String;
using Lumina.Text.ReadOnly;
using System;
using System.Buffers;
using System.Runtime.InteropServices;
using System.Text;

namespace XIVRusUpdater.Hooks;

using ToLowerDelegate = Utf8String.Delegates.ToLower;
using ToUpperDelegate = Utf8String.Delegates.ToUpper;
[Obsolete]
public unsafe class Utf8StringHook : IDisposable
{
    [StructLayout(LayoutKind.Explicit, Size = 0x10)]
    private struct ExcludeWordEntry
    {
        [FieldOffset(0x0)] public byte* Str;
        [FieldOffset(0x8)] public int Length;
    }

    private Hook<ToUpperDelegate> toUpperHook;
    private Hook<ToLowerDelegate> toLowerHook;

    public Utf8StringHook(IGameInteropProvider provider)
    {
        toUpperHook = provider.HookFromAddress<ToUpperDelegate>(Utf8String.MemberFunctionPointers.ToUpper, ToUpperDetour);
        toLowerHook = provider.HookFromAddress<ToLowerDelegate>(Utf8String.MemberFunctionPointers.ToLower, ToLowerDetour);

        EnableAll();
    }

    public void EnableAll()
    {
        toUpperHook.Enable();
        toLowerHook.Enable();
    }

    public void DisableAll()
    {
        toUpperHook.Disable();
        toLowerHook.Disable();
    }

    public void Dispose()
    {
        DisableAll();
        toUpperHook.Dispose();
        toLowerHook.Dispose();
    }

    private Utf8String* ToUpperDetour(Utf8String* str, bool firstCharOnly, bool everyWord, bool normalizeVowels, byte* excludeWord)
    {
        try
        {
            if (str == null)
                return toUpperHook.Original(str, firstCharOnly, everyWord, normalizeVowels, excludeWord);

            var source = str->AsSpan();
            if (source.IsEmpty)
                return str;

            if (Ascii.IsValid(source))
                return toUpperHook.Original(str, firstCharOnly, everyWord, normalizeVowels, excludeWord);

            ChangeCase(str, true, firstCharOnly, normalizeVowels, excludeWord);
            return str;
        }
        catch (Exception ex)
        {
            Plugin.Log.Error(ex, "Utf8String.ToUpper detour failed");
            return toUpperHook.Original(str, firstCharOnly, everyWord, normalizeVowels, excludeWord);
        }
    }

    private Utf8String* ToLowerDetour(Utf8String* str)
    {
        try
        {
            if (str == null)
                return toLowerHook.Original(str);

            var source = str->AsSpan();
            if (source.IsEmpty)
                return str;

            if (Ascii.IsValid(source))
                return toLowerHook.Original(str);

            ChangeCase(str, false, false, false, null);
            return str;
        }
        catch (Exception ex)
        {
            Plugin.Log.Error(ex, "Utf8String.ToLower detour failed");
            return toLowerHook.Original(str);
        }
    }

    private static void ChangeCase(Utf8String* str, bool toUpper, bool firstCharOnly, bool normalizeVowels, byte* excludeWord)
    {
        byte* p = str->StringPtr;

        using var rssb = new RentedSeStringBuilder();
        Span<byte> buffer = stackalloc byte[4];
        var atWordStart = true;
        var done = false;

        foreach (var payload in str->AsReadOnlySeStringSpan())
        {
            if (done || payload.Type != ReadOnlySePayloadType.Text)
            {
                rssb.Append(payload);
                continue;
            }

            var text = payload.Body;

            fixed (byte* body = text)
            {
                var i = 0;

                while (i < text.Length)
                {
                    var status = Rune.DecodeFromUtf8(text[i..], out var rune, out var consumed);
                    if (consumed < 1) consumed = 1;

                    var written = false;

                    if (status == OperationStatus.Done)
                    {
                        if (normalizeVowels && atWordStart && TryGetBaseVowel(rune, out var ascii))
                        {
                            rssb.Append((char)ascii);
                            written = true;
                        }
                        else
                        {
                            var converted = toUpper ? Rune.ToUpperInvariant(rune) : Rune.ToLowerInvariant(rune);

                            if (converted != rune && converted.Utf8SequenceLength == consumed &&
                                !(excludeWord != null && body + i != p &&
                                    IsExcluded(body + i, p + str->BufUsed - (body + i), (ExcludeWordEntry*)excludeWord)))
                            {
                                var count = converted.EncodeToUtf8(buffer);
                                rssb.Append(buffer[..count]);
                                written = true;
                            }
                        }
                    }

                    if (!written)
                        rssb.Append(text.Slice(i, consumed));

                    atWordStart = status == OperationStatus.Done && rune.Value == ' ';
                    i += consumed;

                    if (firstCharOnly)
                    {
                        rssb.Append(text[i..]);
                        done = true;
                        break;
                    }
                }
            }
        }

        str->SetString(rssb.GetViewAsSpan());
    }

    private static bool TryGetBaseVowel(Rune r, out byte ascii)
    {
        var v = r.Value;
        ascii = v switch
        {
            >= 0xE0 and <= 0xE5 => (byte)'A',
            >= 0xE8 and <= 0xEB => (byte)'E',
            >= 0xEC and <= 0xEF => (byte)'I',
            >= 0xF2 and <= 0xF6 => (byte)'O',
            >= 0xF9 and <= 0xFC => (byte)'U',
            _ => 0,
        };
        return ascii != 0;
    }

    private static bool IsExcluded(byte* text, long remaining, ExcludeWordEntry* e)
    {
        for (; e->Length != 0; e++)
        {
            var match = true;
            for (var k = 0; k < e->Length; k++)
            {
                var a = e->Str[k];
                var b = k < remaining ? text[k] : (byte)0;
                if (a != b) { match = false; break; }
                if (a == 0) break;
            }

            if (match)
                return true;
        }

        return false;
    }
}
