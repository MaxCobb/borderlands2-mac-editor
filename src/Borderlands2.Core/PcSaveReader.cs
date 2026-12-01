// Modified implementation based on Gibbed SaveFile.cs / Huffman decoder.
// Copyright (c) 2019 Rick (rick 'at' gibbed 'dot' us).
// Original zlib notice is retained in Upstream/LICENSE.txt. This is not the upstream release.
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Gibbed.Borderlands2.ProtoBufFormats.WillowTwoSave;
using Gibbed.Gearbox.Common;

namespace Borderlands2.Core;

public interface IBlockDecoder
{
    byte[] Decompress(byte[] input, int expectedSize);
}

public sealed class SaveReadException(string code, string message, Exception inner = null)
    : Exception(message, inner)
{
    public string Code { get; } = code;
}

public sealed record CharacterSummary(string Name, string ClassPath, int Level, int Experience,
    int SkillPoints, int? Money, int? Eridium, int? SeraphCrystals, int? TorgueTokens, int OverpowerUnlocked=0, int OverpowerSelected=0);

public sealed record SaveInspection(CharacterSummary Character, string SourceSha256,
    int FileBytes, int OuterBytes, int ProtobufBytes);

/// <summary>Strict PC-format reader. Snapshot payloads are opaque and immutable to callers.</summary>
public sealed class PcSaveReader(IBlockDecoder decoder)
{
    public const int MaxFileBytes = 16 * 1024 * 1024;
    public const int MaxDecodedBytes = 32 * 1024 * 1024;
    public const int BlockSize = 0x40000;

    public SaveInspection ReadFile(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        Require(file.Length <= MaxFileBytes, "LIMIT", "存档文件超过只读解析大小上限。");
        var data = new byte[(int)file.Length];
        file.ReadExactly(data);
        Require(file.ReadByte() == -1, "CHANGED", "读取过程中存档大小发生变化，请使用静态副本。");
        return Read(data);
    }

    public SaveInspection Read(ReadOnlySpan<byte> file) => Open(file).Inspection;

    public SaveSnapshot Open(ReadOnlySpan<byte> file)
    {
        Require(file.Length <= MaxFileBytes, "LIMIT", "存档文件超过只读解析大小上限。");
        Require(file.Length >= 25, "HEADER", "文件过短，不是支持的角色存档。");
        Require(!file[..4].SequenceEqual("CON "u8), "PLATFORM", "不支持主机存档容器。");
        Require(SHA1.HashData(file[20..]).AsSpan().SequenceEqual(file[..20]),
            "SHA1", "存档外层校验失败；文件可能损坏或格式不受支持。");

        var wrapped = new Cursor(file[20..].ToArray());
        int outerSize = Length(wrapped.Be32());
        byte[] outer;
        if (outerSize <= BlockSize)
            outer = Decode(wrapped.Take(wrapped.Remaining), outerSize);
        else
        {
            uint count = wrapped.Be32();
            uint expectedCount = (uint)((outerSize + BlockSize - 1) / BlockSize);
            // Upstream's writer reserves an extra empty descriptor for exact block multiples.
            Require(count == expectedCount || (outerSize % BlockSize == 0 && count == expectedCount + 1),
                "BLOCKS", "存档分块数量不合法。");
            var blocks = new List<(int Packed, int Plain)>();
            int left = outerSize;
            for (int i = 0; i < count; i++)
            {
                uint packed = wrapped.Be32(), plain = wrapped.Be32();
                int actual = Math.Min(BlockSize, left);
                if (actual == 0)
                    Require(packed == 0 && plain == 0, "BLOCKS", "存档空分块不合法。");
                else
                    Require(packed > 0 && packed <= MaxFileBytes && plain >= actual && plain <= BlockSize,
                        "BLOCKS", "存档分块长度不合法。");
                blocks.Add(((int)packed, actual));
                left -= actual;
            }
            Require(blocks.Sum(b => (long)b.Packed) == wrapped.Remaining,
                "BLOCKS", "存档分块总长度与文件不符。");
            outer = new byte[outerSize];
            int offset = 0;
            foreach (var block in blocks)
            {
                if (block.Plain == 0) continue;
                Decode(wrapped.Take(block.Packed), block.Plain).CopyTo(outer, offset);
                offset += block.Plain;
            }
        }

        var inner = new Cursor(outer);
        Require(inner.Be32() == outer.Length - 4, "LENGTH", "存档内层长度不符。");
        Require(inner.Take(3).AsSpan().SequenceEqual("WSG"u8), "MAGIC", "不是支持的 WSG 角色存档。");
        Require(inner.Le32() == 2, "VERSION", "不支持此存档格式版本或平台。");
        uint crc = inner.Le32();
        int protoSize = Length(inner.Le32());
        byte[] huffman = inner.Take(inner.Remaining);
        byte[] proto = BoundedHuffman.Decode(huffman, protoSize, out int usedBits);
        Require(CRC32.Hash(proto, 0, proto.Length) == crc, "CRC32", "角色数据校验失败。");

        WillowTwoPlayerSaveGame game;
        ProtobufGuard.Validate(proto, typeof(WillowTwoPlayerSaveGame));
        try
        {
            using var data = new MemoryStream(proto, writable: false);
            game = ProtoBuf.Serializer.Deserialize<WillowTwoPlayerSaveGame>(data);
            Require(data.Position == data.Length && game != null && !string.IsNullOrEmpty(game.PlayerClass)
                && game.UIPreferences?.CharacterName != null,
                "PROTOBUF", "文件缺少必要的角色信息。");
        }
        catch (Exception e) when (e is ProtoBuf.ProtoException or EndOfStreamException
            or InvalidOperationException or OverflowException or ArgumentException)
        {
            throw new SaveReadException("PROTOBUF", "角色数据无法解析。", e);
        }
        string name;
        try { name = new UTF8Encoding(false, true).GetString(game.UIPreferences.CharacterName); }
        catch (DecoderFallbackException e)
        { throw new SaveReadException("ENCODING", "角色名称不是有效 UTF-8，当前只读版本暂不支持。", e); }
        int? Currency(int i) => game.CurrencyOnHand.Count > i ? game.CurrencyOnHand[i] : null;
        return new SaveSnapshot(new(new(name, game.PlayerClass, game.ExpLevel, game.ExpPoints, game.GeneralSkillPoints,
            Currency(0), Currency(1), Currency(2), Currency(4), OverpowerEditor.Read(proto).Unlocked, OverpowerEditor.Read(proto).Selected),
            Convert.ToHexString(SHA256.HashData(file)).ToLowerInvariant(), file.Length, outerSize, protoSize), file.ToArray(), proto, huffman, usedBits);
    }

    private byte[] Decode(byte[] input, int size)
    {
        byte[] output = decoder.Decompress(input, size);
        Require(output.Length == size, "LZO", "压缩适配器返回的解压长度不符。");
        return output;
    }

    private static int Length(uint value)
    {
        Require(value > 0 && value <= MaxDecodedBytes, "LIMIT", "存档声明的解压长度超过安全上限。");
        return (int)value;
    }

    internal static void Require(bool condition, string code, string message)
    { if (!condition) throw new SaveReadException(code, message); }

    private sealed class Cursor(byte[] data)
    {
        private int position;
        public int Remaining => data.Length - position;
        public byte[] Take(int size)
        {
            Require(size >= 0 && size <= Remaining, "TRUNCATED", "存档数据被截断。");
            var result = data.AsSpan(position, size).ToArray(); position += size; return result;
        }
        public uint Be32() => BinaryPrimitives.ReadUInt32BigEndian(Take(4));
        public uint Le32() => BinaryPrimitives.ReadUInt32LittleEndian(Take(4));
    }
}

// Modified from the upstream algorithm: bounded tree and direct MSB bit reads;
// no BitArray expansion, unchecked recursion or file-controlled allocation.
internal static class BoundedHuffman
{
    public static byte[] Decode(byte[] input, int size) => Decode(input, size, out _);

    public static byte[] Decode(byte[] input, int size, out int usedBits)
    {
        int bit = 0;
        int ReadBit()
        {
            PcSaveReader.Require(bit < input.Length * 8, "HUFFMAN", "Huffman 数据被截断。");
            int value = (input[bit / 8] >> (7 - bit % 8)) & 1; bit++; return value;
        }
        var nodes = new List<(int Left, int Right, byte Symbol)>();
        var symbols = new HashSet<byte>();
        int Node(int depth)
        {
            PcSaveReader.Require(depth <= 255 && nodes.Count < 511, "HUFFMAN", "Huffman 树超过安全上限。");
            int index = nodes.Count; nodes.Add(default);
            if (ReadBit() == 1)
            {
                byte symbol = 0;
                for (int i = 0; i < 8; i++) symbol = (byte)((symbol << 1) | ReadBit());
                PcSaveReader.Require(symbols.Add(symbol), "HUFFMAN", "Huffman 树存在重复符号。");
                nodes[index] = (-1, -1, symbol);
            }
            else { int left = Node(depth + 1); int right = Node(depth + 1); nodes[index] = (left, right, 0); }
            return index;
        }
        Node(0);
        var output = new byte[size];
        for (int i = 0; i < size; i++)
        {
            int node = 0;
            while (nodes[node].Left != -1) node = ReadBit() == 0 ? nodes[node].Left : nodes[node].Right;
            output[i] = nodes[node].Symbol;
        }
        // Upstream/game may leave unused nonzero tail bits. The declared output
        // length and CRC32 define the payload; do not invent a zero-padding rule.
        usedBits = bit;
        return output;
    }
}
