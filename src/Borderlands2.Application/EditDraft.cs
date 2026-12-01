using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Borderlands2.Core;

namespace Borderlands2.Application;

public sealed class EditDraft : INotifyPropertyChanged
{
    private readonly Dictionary<string,string> values = new();
    private string Get([CallerMemberName] string key="") => values.GetValueOrDefault(key, "");
    private void Set(string? value,[CallerMemberName] string key="")
    {
        value ??= "";
        if (Get(key)==value) return;
        values[key]=value; PropertyChanged?.Invoke(this,new(key));
    }
    public event PropertyChangedEventHandler? PropertyChanged;
    public string Name {get=>Get();set=>Set(value);}
    public string Level {get=>Get();set=>Set(value);}
    public string Experience {get=>Get();set=>Set(value);}
    public string SkillPoints {get=>Get();set=>Set(value);}
    public string Money {get=>Get();set=>Set(value);}
    public string Eridium {get=>Get();set=>Set(value);}
    public string SeraphCrystals {get=>Get();set=>Set(value);}
    public string TorgueTokens {get=>Get();set=>Set(value);}
    public string OverpowerUnlocked {get=>Get();set=>Set(value);}
    public string OverpowerSelected {get=>Get();set=>Set(value);}
    public string Fingerprint => JsonSerializer.Serialize(new[]{OverpowerUnlocked,OverpowerSelected,Name,Level,Experience,SkillPoints,Money,Eridium,SeraphCrystals,TorgueTokens});
    private static string Text(int? n)=>n?.ToString(CultureInfo.InvariantCulture)??"";
    public static EditDraft From(CharacterSummary c)=>new(){OverpowerUnlocked=Text(c.OverpowerUnlocked),OverpowerSelected=Text(c.OverpowerSelected),Name=c.Name,Level=Text(c.Level),Experience=Text(c.Experience),SkillPoints=Text(c.SkillPoints),Money=Text(c.Money),Eridium=Text(c.Eridium),SeraphCrystals=Text(c.SeraphCrystals),TorgueTokens=Text(c.TorgueTokens)};
    public BasicEdits ChangesFrom(CharacterSummary c)
    {
        int? Number(string text,int? original,string label,int min,int max)
        {
            if(text==Text(original))return null;
            if(!int.TryParse(text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int value)||value<min||value>max)
                throw new ArgumentException($"{label}请输入 {min}–{max} 范围内的整数。");
            return value;
        }
        return new(Name==c.Name?null:Name,
            Number(SkillPoints,c.SkillPoints,"未分配技能点",0,100),Number(Money,c.Money,"金钱",0,BasicFieldEditor.MaxMoney),
            Number(Eridium,c.Eridium,"镒矿",0,500),Number(SeraphCrystals,c.SeraphCrystals,"炽天使水晶",0,999),
            Number(TorgueTokens,c.TorgueTokens,"托格代币",0,999),Number(Level,c.Level,"等级",1,BasicFieldEditor.MaxBaseLevel),
            Number(Experience,c.Experience,"经验",0,int.MaxValue),
            Number(OverpowerUnlocked,c.OverpowerUnlocked,"已解锁 OP 等级",0,10),Number(OverpowerSelected,c.OverpowerSelected,"上次选择 OP 等级",0,10));
    }
}
