using System.Text;
using Gibbed.Borderlands2.GameInfo;

namespace Borderlands2.Core;

public sealed record BasicEdits(string Name = null, int? SkillPoints = null, int? Money = null,
    int? Eridium = null, int? SeraphCrystals = null, int? TorgueTokens = null,
    int? Level = null, int? ExperiencePoints = null, int? OverpowerUnlocked = null, int? OverpowerSelected = null);

/// <summary>Conservative wire editing. Ambiguous/missing fields are rejected, never inserted.</summary>
public static class BasicFieldEditor
{
    // Application policy, not a universal game/DLC legality guarantee.
    public const int MaxSkillPoints = 100;
    public const int MaxMoney = 99999999;
    public const int MaxBaseLevel = 80;
    public static SaveSnapshot WithSkillPoints(SaveSnapshot source, int value) => Apply(source, new(SkillPoints: value));

    public static SaveSnapshot Apply(SaveSnapshot source, BasicEdits edits)
    {
        ArgumentNullException.ThrowIfNull(source); ArgumentNullException.ThrowIfNull(edits);
        byte[] bytes = (byte[])source.Protobuf.Clone(); var summary = source.Inspection.Character;
        if (edits.Name != null)
        {
            var name = new UTF8Encoding(false, true).GetBytes(edits.Name);
            if (name.Length is < 1 or > 32 || string.IsNullOrWhiteSpace(edits.Name) || edits.Name.Any(char.IsControl)) throw new ArgumentException("名称需为 1–32 个 UTF-8 字节，且不含控制字符。", nameof(edits));
            var ui = Single(bytes, 19, 2); byte[] payload = bytes[ui.Body..ui.End];
            var field = Single(payload, 1, 2);
            payload = ReplaceDelimited(payload, field, name);
            bytes = ReplaceDelimited(bytes, ui, payload); summary = summary with { Name = edits.Name };
        }
        if (edits.SkillPoints is int skill)
        {
            Range(skill, MaxSkillPoints); bytes = Scalar(bytes, 4, skill); summary = summary with { SkillPoints = skill };
        }
        var values = new[] { edits.Money, edits.Eridium, edits.SeraphCrystals, edits.TorgueTokens };
        int[] indices = [0, 1, 2, 4], maxima = [MaxMoney, 500, 999, 999];
        for (int i = 0; i < values.Length; i++)
        {
            if (values[i] is not int value) continue;
            Range(value, maxima[i]); bytes = Currency(bytes, indices[i], value);
            summary = i switch { 0 => summary with { Money = value }, 1 => summary with { Eridium = value },
                2 => summary with { SeraphCrystals = value }, _ => summary with { TorgueTokens = value } };
        }
        if (edits.Level != null || edits.ExperiencePoints != null)
        {
            int level = edits.Level ?? summary.Level;
            if (summary.Level is < 1 or > MaxBaseLevel || level is < 1 or > MaxBaseLevel)
                throw new ArgumentException("基础等级修改支持 1–80；现有等级超出此范围时保持只读。");
            int xp = edits.ExperiencePoints ?? (level == summary.Level ? summary.Experience : MinimumExperience(level));
            if (xp < MinimumExperience(level) || xp >= MinimumExperience(level + 1))
                throw new ArgumentException("经验值与选定等级区间不一致。");
            Single(bytes, 2, 0);
            if (level != summary.Level) bytes = Scalar(bytes, 2, level);
            bytes = Scalar(bytes, 3, xp);
            summary = summary with { Level = level, Experience = xp };
        }
        if(edits.OverpowerUnlocked!=null||edits.OverpowerSelected!=null)
        {
            bytes=OverpowerEditor.Apply(bytes,edits.OverpowerUnlocked,edits.OverpowerSelected);
            var op=OverpowerEditor.Read(bytes);summary=summary with{OverpowerUnlocked=op.Unlocked,OverpowerSelected=op.Selected};
        }
        var inspection = source.Inspection with { Character = summary, ProtobufBytes = bytes.Length };
        return new SaveSnapshot(inspection, (byte[])source.Original.Clone(), bytes,
            (byte[])source.Huffman.Clone(), source.UsedBits);
    }

    public static int GetSaveGameId(SaveSnapshot source)
    {
        var field = Single(source.Protobuf, 20, 0); int offset = field.Value;
        ulong value = Read(source.Protobuf, ref offset, field.End);
        if (value > 65535) throw new SaveReadException("SLOT", "人物编号超出当前支持范围。");
        return (int)value;
    }
    public static SaveSnapshot WithSaveGameId(SaveSnapshot source, int id)
    {
        if (id is < 1 or > 65535) throw new ArgumentOutOfRangeException(nameof(id));
        GetSaveGameId(source);
        byte[] bytes = Scalar(source.Protobuf, 20, id);
        return new SaveSnapshot(source.Inspection with { ProtobufBytes = bytes.Length },
            (byte[])source.Original.Clone(), bytes, (byte[])source.Huffman.Clone(), source.UsedBits);
    }

    public static int MinimumExperience(int level)
    {
        if (level is < 1 or > MaxBaseLevel + 1) throw new ArgumentOutOfRangeException(nameof(level));
        return Experience.GetPointsForLevel(level);
    }
    private static void Range(int value, int maximum)
    { if (value < 0 || value > maximum) throw new ArgumentOutOfRangeException(nameof(value), $"允许范围为 0–{maximum}。"); }
    internal static byte[] Scalar(byte[] bytes, int tag, int value)
    {
        var f = Single(bytes, tag, 0); int offset = f.Value;
        if (Read(bytes, ref offset, f.End) == (ulong)value) return bytes;
        return Patch(bytes, f.Value, f.End, Varint((uint)value));
    }
    private static byte[] Currency(byte[] bytes, int index, int value)
    {
        var f = Single(bytes, 6, 2); int offset = f.Body, at = offset;
        for (int i = 0; i <= index; i++) { at = offset; Read(bytes, ref offset, f.End); }
        byte[] body = Patch(bytes[f.Body..f.End], at - f.Body, offset - f.Body, Varint((uint)value));
        return ReplaceDelimited(bytes, f, body);
    }
    internal sealed record Field(int Tag, int Wire, int Value, int Body, int End);
    internal static Field Single(byte[] bytes, int tag, int wire)
    {
        var matches = Fields(bytes).Where(f => f.Tag == tag).ToArray();
        if (matches.Length != 1 || matches[0].Wire != wire)
            throw new SaveReadException("EDIT", "字段缺失、重复或编码存在歧义，禁止编辑。");
        return matches[0];
    }
    internal static List<Field> Fields(byte[] bytes)
    {
        var result = new List<Field>(); int offset = 0;
        while (offset < bytes.Length)
        {
            ulong key = Read(bytes, ref offset, bytes.Length); int wire = (int)(key & 7), value = offset, body = offset;
            if (wire == 0) Read(bytes, ref offset, bytes.Length);
            else if (wire == 2)
            {
                ulong size = Read(bytes, ref offset, bytes.Length); body = offset;
                if (size > (ulong)(bytes.Length - offset)) throw new SaveReadException("EDIT", "字段长度无效。");
                offset += (int)size;
            }
            else if (wire is 1 or 5) offset += wire == 1 ? 8 : 4;
            else throw new SaveReadException("EDIT", "不支持编辑此编码。");
            if (offset > bytes.Length) throw new SaveReadException("EDIT", "字段被截断。");
            result.Add(new((int)(key >> 3), wire, value, body, offset));
        }
        return result;
    }
    internal static ulong Read(byte[] bytes, ref int offset, int end)
    {
        ulong value = 0;
        for (int shift = 0; shift <= 63; shift += 7)
        {
            if (offset >= end) throw new SaveReadException("EDIT", "缺少待编辑元素或 varint 被截断。");
            byte b = bytes[offset++];
            if (shift == 63 && b > 1) throw new SaveReadException("EDIT", "varint 溢出。");
            value |= (ulong)(b & 127) << shift; if (b < 128) return value;
        }
        throw new SaveReadException("EDIT", "varint 无效。");
    }
    internal static byte[] Varint(uint value)
    {
        using var s = new MemoryStream();
        while (value >= 128) { s.WriteByte((byte)(value | 128)); value >>= 7; }
        s.WriteByte((byte)value); return s.ToArray();
    }
    internal static byte[] ReplaceDelimited(byte[] bytes, Field field, byte[] body)
    {
        if (bytes.AsSpan(field.Body, field.End - field.Body).SequenceEqual(body)) return bytes;
        byte[] length = body.Length == field.End - field.Body ? bytes[field.Value..field.Body] : Varint((uint)body.Length);
        return Patch(bytes, field.Value, field.End, length.Concat(body).ToArray());
    }
    private static byte[] Patch(byte[] bytes, int start, int end, byte[] replacement) =>
        bytes[..start].Concat(replacement).Concat(bytes[end..]).ToArray();
}
