using Borderlands2.Core;
namespace Borderlands2.Infrastructure;

// Local research dependency only. See docs/上游与依赖.md for distribution restrictions.
public sealed class MiniLzoDecoder : IBlockCodec
{
    public byte[] Decompress(byte[] input, int expectedSize)
    {
        var output = new byte[expectedSize];
        int actual = expectedSize;
        var result = MiniLZO.LZO.DecompressSafe(input, 0, input.Length, output, 0, ref actual);
        if (result != MiniLZO.ErrorCode.Success || actual != expectedSize)
            throw new SaveReadException("LZO", "存档压缩数据损坏或解压长度不符。");
        return output;
    }
    public byte[] Compress(byte[] input)
    {
        var output = new byte[input.Length + input.Length / 16 + 128];
        int actual = output.Length;
        var result = MiniLZO.LZO.Compress(input, 0, input.Length, output, 0, ref actual, new MiniLZO.CompressWorkBuffer());
        if (result != MiniLZO.ErrorCode.Success)
            throw new SaveReadException("LZO", "存档压缩失败。");
        return output[..actual];
    }
}
