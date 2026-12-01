namespace Borderlands2.Core;

public sealed record FieldChange(string Field, object Before, object After);
public static class EditPreview
{
    public static IReadOnlyList<FieldChange> Changes(SaveSnapshot before, SaveSnapshot after)
    {
        var a = before.Inspection.Character; var b = after.Inspection.Character;
        var candidates = new FieldChange[] {
            new("已解锁 OP 等级",a.OverpowerUnlocked,b.OverpowerUnlocked), new("上次选择 OP 等级",a.OverpowerSelected,b.OverpowerSelected),
            new("角色名",a.Name,b.Name), new("等级",a.Level,b.Level), new("经验",a.Experience,b.Experience),
            new("未分配技能点",a.SkillPoints,b.SkillPoints), new("金钱",a.Money,b.Money),
            new("镒矿",a.Eridium,b.Eridium), new("炽天使水晶",a.SeraphCrystals,b.SeraphCrystals), new("托格代币",a.TorgueTokens,b.TorgueTokens)
        };
        return Array.AsReadOnly(candidates.Where(c => !Equals(c.Before,c.After)).ToArray());
    }
}
