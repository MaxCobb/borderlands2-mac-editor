using System.Buffers.Binary;
using System.Security.Cryptography;
using Gibbed.Gearbox.Common;

namespace Borderlands2.Core;

public interface IBlockCodec : IBlockDecoder
{
    byte[] Compress(byte[] input);
}

// No setters or raw-array access are exposed. Model reserialization would lose unknown fields.
public sealed class SaveSnapshot
{
    internal readonly byte[] Original, Protobuf, Huffman;
    internal readonly int UsedBits;
    public SaveInspection Inspection { get; }
    public string ProtobufSha256 => Convert.ToHexString(SHA256.HashData(Protobuf)).ToLowerInvariant();
    internal SaveSnapshot(SaveInspection inspection, byte[] original, byte[] proto, byte[] huffman, int usedBits)
    { Inspection = inspection; Original = original; Protobuf = proto; Huffman = huffman; UsedBits = usedBits; }
}

/// <summary>Rebuilds the envelope from the snapshot protobuf bytes; untouched wire data is preserved.</summary>
public sealed class PcSaveWriter(IBlockCodec codec)
{
    public byte[] Reencode(SaveSnapshot snapshot)
    {
        var huffman = Encode(snapshot);
        using var outer = new MemoryStream();
        Be(outer, (uint)(15 + huffman.Length)); outer.Write("WSG"u8);
        Le(outer, 2); Le(outer, CRC32.Hash(snapshot.Protobuf, 0, snapshot.Protobuf.Length));
        Le(outer, (uint)snapshot.Protobuf.Length); outer.Write(huffman);
        byte[] bytes = outer.ToArray();
        PcSaveReader.Require(bytes.Length <= PcSaveReader.MaxDecodedBytes, "LIMIT", "重编码后的数据超过安全上限。");
        using var body = new MemoryStream(); Be(body, (uint)bytes.Length);
        if (bytes.Length <= PcSaveReader.BlockSize) body.Write(codec.Compress(bytes));
        else
        {
            var blocks = bytes.Chunk(PcSaveReader.BlockSize).Select(codec.Compress).ToArray();
            Be(body, (uint)blocks.Length);
            foreach (var block in blocks) { Be(body, (uint)block.Length); Be(body, PcSaveReader.BlockSize); }
            foreach (var block in blocks) body.Write(block);
        }
        byte[] wrapped = body.ToArray();
        PcSaveReader.Require(wrapped.Length + 20 <= PcSaveReader.MaxFileBytes, "LIMIT", "重编码后的文件超过安全上限。");
        byte[] output = SHA1.HashData(wrapped).Concat(wrapped).ToArray();
        Verify(snapshot, new PcSaveReader(codec).Open(output));
        return output;
    }

    public static void Verify(SaveSnapshot expected, SaveSnapshot actual)
    {
        PcSaveReader.Require(expected.Protobuf.AsSpan().SequenceEqual(actual.Protobuf)
            && expected.Inspection.Character == actual.Inspection.Character,
            "VERIFY", "重编码校验失败：角色数据发生变化。");
        int oldTail = expected.Huffman.Length * 8 - expected.UsedBits;
        int newTail = actual.Huffman.Length * 8 - actual.UsedBits;
        PcSaveReader.Require(newTail >= oldTail && newTail - oldTail <= 7,
            "VERIFY", "重编码校验失败：尾部数据长度不符。");
        for (int i = 0; i < newTail; i++)
        {
            int want = i < oldTail ? Bit(expected.Huffman, expected.UsedBits + i) : 0;
            PcSaveReader.Require(Bit(actual.Huffman, actual.UsedBits + i) == want,
                "VERIFY", "重编码校验失败：尾部数据发生变化。");
        }
    }

    private static byte[] Encode(SaveSnapshot snapshot)
    {
        var frequencies = new int[256];
        foreach (byte b in snapshot.Protobuf) frequencies[b]++;
        var queue = new PriorityQueue<Node, (int Frequency, int Order)>(); int order = 0;
        for (int i = 0; i < 256; i++)
            if (frequencies[i] > 0) queue.Enqueue(new((byte)i, null, null), (frequencies[i], order++));
        while (queue.Count > 1)
        {
            queue.TryDequeue(out var left, out var lp); queue.TryDequeue(out var right, out var rp);
            queue.Enqueue(new(0, left, right), (lp.Frequency + rp.Frequency, order++));
        }
        var root = queue.Dequeue(); var bits = new BitWriter(); var codes = new Dictionary<byte, bool[]>();
        void Tree(Node node, List<bool> path)
        {
            bits.Write(node.Left == null);
            if (node.Left == null)
            {
                for (int i = 7; i >= 0; i--) bits.Write((node.Symbol & (1 << i)) != 0);
                codes[node.Symbol] = path.ToArray(); return;
            }
            path.Add(false); Tree(node.Left, path); path[^1] = true; Tree(node.Right, path); path.RemoveAt(path.Count - 1);
        }
        Tree(root, new());
        foreach (byte b in snapshot.Protobuf) foreach (bool bit in codes[b]) bits.Write(bit);
        // Preserve every unused source bit, including nonzero game-specific tail data.
        for (int i = snapshot.UsedBits; i < snapshot.Huffman.Length * 8; i++) bits.Write(Bit(snapshot.Huffman, i) != 0);
        return bits.Finish();
    }

    private sealed record Node(byte Symbol, Node Left, Node Right);
    private sealed class BitWriter
    {
        private readonly MemoryStream stream = new(); private byte current; private int count;
        public void Write(bool value)
        {
            if (value) current |= (byte)(1 << (7 - count));
            if (++count == 8) { stream.WriteByte(current); current = 0; count = 0; }
        }
        public byte[] Finish() { if (count != 0) stream.WriteByte(current); return stream.ToArray(); }
    }
    private static int Bit(byte[] data, int offset) => (data[offset / 8] >> (7 - offset % 8)) & 1;
    private static void Be(Stream s, uint value) { Span<byte> b = stackalloc byte[4]; BinaryPrimitives.WriteUInt32BigEndian(b, value); s.Write(b); }
    private static void Le(Stream s, uint value) { Span<byte> b = stackalloc byte[4]; BinaryPrimitives.WriteUInt32LittleEndian(b, value); s.Write(b); }
}
