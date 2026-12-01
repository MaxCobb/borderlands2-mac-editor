namespace Borderlands2.Core;

/// <summary>Human-readable Chinese labels for manufacturers, weapon families, elements and common parts.
/// Never affects wire serialization, resource paths or export codes.</summary>
public static class EquipmentLabels
{
    private static readonly (string Token, string Chinese)[] Manufacturers =
    {
        ("Jakobs", "雅各布斯"),
        ("Hyperion", "亥伯龙"),
        ("Maliwan", "马里旺"),
        ("Vladof", "弗拉多夫"),
        ("Dahl", "达尔"),
        ("Torgue", "托格"),
        ("Tediore", "泰迪尔"),
        ("Bandit", "强盗"),
        ("Anshin", "安信"),
        ("Pangolin", "穿山甲"),
        ("Eridian", "镒星"),
    };

    private static readonly (string Token, string Chinese)[] Elements =
    {
        ("Fire", "火焰"),
        ("Incendiary", "火焰"),
        ("Corrosive", "腐蚀"),
        ("Shock", "电击"),
        ("Slag", "矿渣"),
        ("Explosive", "爆炸"),
        ("None", "无元素"),
    };

    private static readonly (string Token, string Chinese)[] ItemTypes =
    {
        ("Shield", "护盾"),
        ("GrenadeMod", "手雷模组"),
        ("ClassMod", "职业模组"),
        ("Artifact", "圣物"),
    };

    public static string FriendlyManufacturer(string resourcePath)
    {
        if (string.IsNullOrWhiteSpace(resourcePath)) return "未识别";
        string shortName = resourcePath.Split('.').LastOrDefault() ?? resourcePath;
        var tokens = shortName.Split(new[] { '_', '-' }, StringSplitOptions.RemoveEmptyEntries);
        foreach (var (token, zh) in Manufacturers)
            if (tokens.Any(t => t.Equals(token, StringComparison.OrdinalIgnoreCase))
                || shortName.Contains(token, StringComparison.OrdinalIgnoreCase))
                return $"{zh} ({shortName})";
        return shortName;
    }

    public static string FriendlyItemType(string equipmentType) => equipmentType switch
    {
        "Shield" => "护盾",
        "GrenadeMod" => "手雷模组",
        "ClassMod" => "职业模组",
        "Artifact" => "圣物",
        _ => ""
    };

    public static string FriendlyAssetLabel(string field, string group, string resourcePath, bool isNone, string fallback)
    {
        if (isNone) return "无";
        if (string.IsNullOrWhiteSpace(resourcePath)) return fallback;
        string shortName = resourcePath.Split('.').LastOrDefault() ?? resourcePath;
        if (group == "Manufacturers") return FriendlyManufacturer(resourcePath);

        var hints = new List<string>();
        string family = EquipmentCatalog.WeaponFamily(resourcePath);
        if (family.Length > 0) hints.Add(family);

        if (field == "元素" || shortName.Contains("_Elemental_", StringComparison.OrdinalIgnoreCase))
        {
            var tokens = shortName.Split('_', StringSplitOptions.RemoveEmptyEntries);
            foreach (var (token, zh) in Elements)
                if (tokens.Any(t => t.Equals(token, StringComparison.OrdinalIgnoreCase)))
                {
                    hints.Add(zh);
                    break;
                }
        }

        if (group is "WeaponParts" or "ItemParts" or "BalanceDefs" or "WeaponTypes" or "ItemTypes")
        {
            var tokens = shortName.Split('_', StringSplitOptions.RemoveEmptyEntries);
            foreach (var (token, zh) in Manufacturers)
                if (tokens.Any(t => t.Equals(token, StringComparison.OrdinalIgnoreCase)))
                {
                    hints.Add(zh);
                    break;
                }
            foreach (var (token, zh) in ItemTypes)
                if (shortName.Contains(token, StringComparison.OrdinalIgnoreCase) && !hints.Contains(zh))
                {
                    hints.Add(zh);
                    break;
                }
        }

        return hints.Count > 0 ? $"[{string.Join(" · ", hints.Distinct())}] {shortName}" : shortName;
    }
}
