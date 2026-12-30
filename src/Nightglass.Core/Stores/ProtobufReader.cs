using System.Text;
namespace Nightglass.Core.Stores;

/// <summary>Just enough protobuf wire format to read length-delimited fields and numbers.</summary>
public static class ProtobufReader
{
    public static IEnumerable<(int Field, ulong Number, ReadOnlyMemory<byte> Bytes)> Read(ReadOnlyMemory<byte> data)
    {
        var i = 0;
        while (i < data.Length)
        {
            var tag = Varint(data.Span, ref i);
            var field = (int)(tag >> 3);
            switch (tag & 7)
            {
                case 0: yield return (field, Varint(data.Span, ref i), default); break;
                case 1: Skip(data, ref i, 8); break;
                case 5: Skip(data, ref i, 4); break;
                case 2:
                    var length = Varint(data.Span, ref i);
                    if (length > (ulong)(data.Length - i)) throw new FormatException("Truncated field");
                    yield return (field, 0, data.Slice(i, (int)length));
                    i += (int)length;
                    break;
                default: throw new FormatException("Unsupported wire type");
            }
        }
    }

    public static string Text(this ReadOnlyMemory<byte> bytes) => Encoding.UTF8.GetString(bytes.Span);
    static void Skip(ReadOnlyMemory<byte> data, ref int i, int n) { if (data.Length - i < n) throw new FormatException("Truncated field"); i += n; }
    static ulong Varint(ReadOnlySpan<byte> s, ref int i)
    {
        ulong value = 0;
        for (var shift = 0; shift < 64; shift += 7)
        {
            if (i >= s.Length) throw new FormatException("Truncated number");
            var b = s[i++];
            value |= (ulong)(b & 0x7F) << shift;
            if (b < 0x80) return value;
        }
        throw new FormatException("Number too long");
    }
}
