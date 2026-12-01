using System.Text;
using static Borderlands2.Core.BasicFieldEditor;

namespace Borderlands2.Core;

public sealed record FastTravelStation(string ResourceName, string ChineseName, string EnglishName);

public sealed record ProgressionSummary(
    int BackpackSlots,
    int WeaponSlots,
    int BankSlots,
    int PlaythroughsCompleted,
    int LastPlaythroughNumber,
    IReadOnlyList<string> VisitedTeleporters,
    IReadOnlyList<int> BlackMarketUpgrades)
{
    public static ProgressionSummary Empty { get; } = new(12, 2, 6, 0, 0, Array.Empty<string>(), Array.Empty<int>());
    public int MainGameVisitedCount => ProgressionEditor.MainGameStations.Count(s => VisitedTeleporters.Contains(s.ResourceName, StringComparer.Ordinal));
    public string PlaythroughSummary => PlaythroughsCompleted switch
    {
        0 => "普通周目（未通关）",
        1 => "已解锁真秘藏猎人模式 (TVHM)",
        >= 2 => "已解锁终极秘藏猎人模式 (UVHM)",
        _ => $"未知 ({PlaythroughsCompleted})"
    };
}

/// <summary>Raw Protobuf wire editor for capacities, Black Market SDUs, playthrough unlocks and Fast Travel stations.</summary>
public static class ProgressionEditor
{
    public const int MinBackpackSlots = 12;
    public const int MaxBackpackSlots = 100;
    public const int MinBankSlots = 6;
    public const int MaxBankSlots = 100;
    public const int MaxSduLevel = 9;

    public static readonly IReadOnlyList<FastTravelStation> MainGameStations = Array.AsReadOnly(new FastTravelStation[]
    {
        new("Sanctuary", "避难所", "Sanctuary"),
        new("GlacialIgloo", "小吵闹的家", "Claptrap's Place"),
        new("SouthernShelfTown", "南部大陆 · 骗子山", "Southern Shelf"),
        new("IceEast", "三角号分界点", "Three Horns Divide"),
        new("IceWest", "三角号山谷", "Three Horns Valley"),
        new("SouthpawFactory", "南爪蒸汽动力厂", "Southpaw Steam & Power"),
        new("IceCanyon", "霜火峡谷", "Frostburn Canyon"),
        new("Interlude", "尘埃之地", "The Dust"),
        new("GoshDam", "血枪大坝", "Bloodshot Stronghold"),
        new("TundraExpress", "苔原快车", "Tundra Express"),
        new("TundraExpressSecret", "苔原快车 · 农舍", "Tundra Express - Farmhouse"),
        new("TheFridge", "冰库", "The Fridge"),
        new("Outwash", "高地 · 冲积平原", "The Highlands - Outwash"),
        new("Grass_A", "高地 · 采掘厂", "The Highlands - Extraction Plant"),
        new("Grass_B", "高地 · 眺望镇", "The Highlands - Overlook"),
        new("Grass_C", "高地 · 亥伯龙大桥", "The Highlands - Hyperion Bridge"),
        new("Caverns", "腐蚀洞穴", "Caustic Caverns"),
        new("PandoraPark", "野生动物保护区", "Wildlife Exploitation Preserve"),
        new("Cliffs", "千刀谷", "Thousand Cuts"),
        new("Lynchwood", "林奇伍德", "Lynchwood"),
        new("HyperionCity", "机遇城", "Opportunity"),
        new("Ash", "镒矿荒原", "Eridium Blight"),
        new("CraterLake", "锯齿大锅", "Sawtooth Cauldron"),
        new("OnFireStone", "干旱枢纽 · 骨场", "Arid Nexus - Boneyard"),
        new("FyrestoneOneWay", "干旱枢纽 · 荒地", "Arid Nexus - Badlands"),
        new("FinalBossAscent", "英雄通道", "Hero's Pass"),
    });

    public static ProgressionSummary Read(SaveSnapshot source)
    {
        ArgumentNullException.ThrowIfNull(source);
        byte[] bytes = source.Protobuf;
        var fields = Fields(bytes);

        int backpack = 12, weapons = 2;
        var slotField = fields.SingleOrDefault(f => f.Tag == 13 && f.Wire == 2);
        if (slotField != null)
        {
            byte[] slotBody = bytes[slotField.Body..slotField.End];
            backpack = ReadOptionalScalar(slotBody, 1, 12);
            weapons = ReadOptionalScalar(slotBody, 2, 2);
        }

        int bank = ReadOptionalScalar(bytes, 56, 6);
        int completed = ReadOptionalScalar(bytes, 7, 0);
        int lastPt = ReadOptionalScalar(bytes, 49, 0);

        var visited = new List<string>();
        foreach (var f in fields.Where(f => f.Tag == 16 && f.Wire == 2))
            visited.Add(Encoding.UTF8.GetString(bytes, f.Body, f.End - f.Body));

        var sdu = new List<int>();
        var sduField = fields.SingleOrDefault(f => f.Tag == 36 && f.Wire == 2);
        if (sduField != null)
        {
            int pos = sduField.Body;
            while (pos < sduField.End)
                sdu.Add((int)BasicFieldEditor.Read(bytes, ref pos, sduField.End));
        }

        return new ProgressionSummary(backpack, weapons, bank, completed, lastPt, visited.AsReadOnly(), sdu.AsReadOnly());
    }

    public static SaveSnapshot SetCapacities(SaveSnapshot source, int? backpackSlots = null, int? weaponSlots = null, int? bankSlots = null, bool maxAmmoSdu = false)
    {
        ArgumentNullException.ThrowIfNull(source);
        byte[] bytes = (byte[])source.Protobuf.Clone();

        if (backpackSlots is int bp)
        {
            if (bp is < MinBackpackSlots or > MaxBackpackSlots)
                throw new ArgumentOutOfRangeException(nameof(backpackSlots), $"背包容量范围为 {MinBackpackSlots}–{MaxBackpackSlots}。");
            var slotField = Single(bytes, 13, 2);
            byte[] body = Scalar(bytes[slotField.Body..slotField.End], 1, bp);
            bytes = ReplaceDelimited(bytes, slotField, body);
        }

        if (weaponSlots is int ws)
        {
            if (ws is < 2 or > 4)
                throw new ArgumentOutOfRangeException(nameof(weaponSlots), "武器快捷槽数量范围为 2–4。");
            var slotField = Single(bytes, 13, 2);
            byte[] body = Scalar(bytes[slotField.Body..slotField.End], 2, ws);
            bytes = ReplaceDelimited(bytes, slotField, body);
        }

        if (bankSlots is int bk)
        {
            if (bk is < MinBankSlots or > MaxBankSlots)
                throw new ArgumentOutOfRangeException(nameof(bankSlots), $"仓库容量范围为 {MinBankSlots}–{MaxBankSlots}。");
            bytes = Scalar(bytes, 56, bk);
        }

        if (maxAmmoSdu || backpackSlots != null || bankSlots != null)
        {
            var sduMatches = Fields(bytes).Where(f => f.Tag == 36).ToArray();
            if (sduMatches.Length == 1 && sduMatches[0].Wire == 2)
            {
                var sduField = sduMatches[0];
                var values = new List<int>();
                int pos = sduField.Body;
                while (pos < sduField.End)
                    values.Add((int)BasicFieldEditor.Read(bytes, ref pos, sduField.End));

                bool changed = false;
                if (maxAmmoSdu && values.Count >= 7)
                {
                    for (int i = 0; i < 7; i++)
                        if (values[i] < MaxSduLevel) { values[i] = MaxSduLevel; changed = true; }
                }
                if (backpackSlots is int bpVal && values.Count > 7)
                {
                    int target = Math.Clamp((bpVal - 12) / 3, 0, MaxSduLevel);
                    if (values[7] != target) { values[7] = target; changed = true; }
                }
                if (bankSlots is int bkVal && values.Count > 8)
                {
                    int target = Math.Clamp((bkVal - 6) / 2, 0, MaxSduLevel);
                    if (values[8] != target) { values[8] = target; changed = true; }
                }

                if (changed)
                {
                    using var packed = new MemoryStream();
                    foreach (int v in values) packed.Write(Varint((uint)v));
                    bytes = ReplaceDelimited(bytes, sduField, packed.ToArray());
                }
            }
        }

        return Build(source, bytes);
    }

    public static SaveSnapshot SetPlaythrough(SaveSnapshot source, int completed, int lastPlaythrough)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (completed is < 0 or > 2)
            throw new ArgumentOutOfRangeException(nameof(completed), "已完成周目数范围为 0–2（0=普通，1=解锁真秘藏猎人，2=解锁终极秘藏猎人）。");
        if (lastPlaythrough is < 0 or > 2)
            throw new ArgumentOutOfRangeException(nameof(lastPlaythrough), "当前周目范围为 0–2。");
        if (lastPlaythrough > completed)
            throw new ArgumentException("当前选定周目不可超过已解锁的周目上限。");

        byte[] bytes = Scalar(source.Protobuf, 7, completed);
        bytes = Scalar(bytes, 49, lastPlaythrough);
        return Build(source, bytes);
    }

    public static (SaveSnapshot Snapshot, int AddedCount) UnlockMainGameTeleporters(SaveSnapshot source)
    {
        ArgumentNullException.ThrowIfNull(source);
        byte[] bytes = source.Protobuf;
        var existing = new HashSet<string>(
            Fields(bytes).Where(f => f.Tag == 16 && f.Wire == 2)
                .Select(f => Encoding.UTF8.GetString(bytes, f.Body, f.End - f.Body)),
            StringComparer.Ordinal);

        var appended = new List<byte>();
        int added = 0;
        foreach (var station in MainGameStations)
        {
            if (existing.Contains(station.ResourceName)) continue;
            byte[] utf8 = Encoding.UTF8.GetBytes(station.ResourceName);
            appended.AddRange(Varint((16u << 3) | 2));
            appended.AddRange(Varint((uint)utf8.Length));
            appended.AddRange(utf8);
            existing.Add(station.ResourceName);
            added++;
        }

        if (added == 0) return (source, 0);
        byte[] updated = bytes.Concat(appended).ToArray();
        return (Build(source, updated), added);
    }

    private static int ReadOptionalScalar(byte[] bytes, int tag, int fallback)
    {
        var matches = Fields(bytes).Where(f => f.Tag == tag && f.Wire == 0).ToArray();
        if (matches.Length != 1) return fallback;
        int pos = matches[0].Value;
        ulong value = BasicFieldEditor.Read(bytes, ref pos, matches[0].End);
        return value > int.MaxValue ? fallback : (int)value;
    }

    private static SaveSnapshot Build(SaveSnapshot source, byte[] bytes)
    {
        if (bytes.Length > PcSaveReader.MaxDecodedBytes)
            throw new SaveReadException("LIMIT", "修改后的存档超过安全大小上限。");
        return new SaveSnapshot(
            source.Inspection with { ProtobufBytes = bytes.Length },
            (byte[])source.Original.Clone(),
            bytes,
            (byte[])source.Huffman.Clone(),
            source.UsedBits);
    }
}
