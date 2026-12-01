using System.Reflection;
using System.Collections.Concurrent;
using ProtoBuf;

namespace Borderlands2.Core;

// Bound wire traversal before the legacy serializer sees untrusted data. Unknown
// length-delimited fields remain opaque; known model messages are recursively checked.
internal static class ProtobufGuard
{
    private static readonly ConcurrentDictionary<Type, Dictionary<int, Type>> Schemas = new();

    public static void Validate(byte[] data, Type type)
    {
        int fields = 0;
        Scan(data, type, 0, ref fields);
    }

    private static void Scan(ReadOnlySpan<byte> data, Type type, int depth, ref int fields)
    {
        PcSaveReader.Require(depth <= 32, "PROTOBUF", "角色数据嵌套过深。");
        var members = Schemas.GetOrAdd(type, t => t.GetProperties().Select(p => (Property: p, Tag: p.GetCustomAttribute<ProtoMemberAttribute>()))
            .Where(p => p.Tag != null).ToDictionary(p => p.Tag.Tag, p => p.Property.PropertyType));
        int offset = 0;
        while (offset < data.Length)
        {
            PcSaveReader.Require(++fields <= 250000, "PROTOBUF", "角色数据字段数量超过安全上限。");
            ulong key = Varint(data, ref offset);
            PcSaveReader.Require(key >> 3 is > 0 and <= 536870911, "PROTOBUF", "角色数据字段编号无效。");
            int wire = (int)(key & 7);
            if (wire == 0) { Varint(data, ref offset); continue; }
            ulong length = wire switch
            {
                1 => 8, 5 => 4, 2 => Varint(data, ref offset),
                _ => throw new SaveReadException("PROTOBUF", "暂不支持此 Protobuf 编码类型。")
            };
            PcSaveReader.Require(length <= (ulong)(data.Length - offset), "PROTOBUF", "角色数据字段被截断。");
            if (wire == 2 && members.TryGetValue((int)(key >> 3), out var child))
            {
                if (child.IsGenericType && child.GetGenericTypeDefinition() == typeof(List<>)) child = child.GetGenericArguments()[0];
                child = Nullable.GetUnderlyingType(child) ?? child;
                if (!child.IsEnum && child.GetCustomAttribute<ProtoContractAttribute>() != null)
                    Scan(data.Slice(offset, (int)length), child, depth + 1, ref fields);
            }
            offset += (int)length;
        }
    }

    private static ulong Varint(ReadOnlySpan<byte> data, ref int offset)
    {
        ulong value = 0;
        for (int shift = 0; shift <= 63; shift += 7)
        {
            PcSaveReader.Require(offset < data.Length, "PROTOBUF", "角色数据 varint 被截断。");
            byte b = data[offset++];
            PcSaveReader.Require(shift != 63 || b <= 1, "PROTOBUF", "角色数据 varint 溢出。");
            value |= (ulong)(b & 127) << shift;
            if (b < 128) return value;
        }
        throw new SaveReadException("PROTOBUF", "角色数据 varint 无效。");
    }
}
