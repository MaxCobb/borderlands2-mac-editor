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

    private static readonly (string Token, string Chinese)[] AccessoryEffects =
    {
        ("Bayonet", "+近战刺刀"),
        ("Melee", "+近战"),
        ("Double", "双发"),
        ("TwoFer", "双发"),
        ("VerticalGrip", "+弹片数"),
        ("Damage", "+伤害"),
        ("FireRate", "+射速"),
        ("MagSize", "+弹匣"),
        ("Magazine", "+弹匣"),
        ("Accuracy", "+精准"),
        ("Reload", "+换弹"),
        ("Stability", "+稳定"),
        ("BulletSpeed", "+弹速"),
        ("RocketSpeed", "+弹速"),
        ("Critical", "+暴击"),
        ("Crit", "+暴击"),
        ("Wild", "+伤害/降准"),
        ("SwapSpeed", "+切枪速度"),
        ("None", "无附件"),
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
        string[] segments = resourcePath.Split('.', StringSplitOptions.RemoveEmptyEntries);
        string shortName = segments.Length > 0 ? segments[^1] : resourcePath;
        if (group == "Manufacturers") return FriendlyManufacturer(resourcePath);

        string displayName = (field is "前缀" or "名称后缀" && segments.Length >= 2)
            ? $"{segments[^2]}.{shortName}"
            : shortName;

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

        if (field is "附件 1" or "附件 2" or "前缀")
        {
            foreach (var (token, zh) in AccessoryEffects)
                if (shortName.Contains(token, StringComparison.OrdinalIgnoreCase))
                {
                    hints.Add(zh);
                    break;
                }
        }

        if (group is "WeaponParts" or "ItemParts" or "BalanceDefs" or "WeaponTypes" or "ItemTypes")
        {
            var fullTokens = resourcePath.Split(new[] { '.', '_' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var (token, zh) in Manufacturers)
                if (fullTokens.Any(t => t.Equals(token, StringComparison.OrdinalIgnoreCase)))
                {
                    hints.Add(zh);
                    break;
                }
            foreach (var (token, zh) in ItemTypes)
                if (resourcePath.Contains(token, StringComparison.OrdinalIgnoreCase) && !hints.Contains(zh))
                {
                    hints.Add(zh);
                    break;
                }
        }

        return hints.Count > 0 ? $"[{string.Join(" · ", hints.Distinct())}] {displayName}" : displayName;
    }
}
