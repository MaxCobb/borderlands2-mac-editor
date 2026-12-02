using System.Text.Json;
namespace Borderlands2.Core;

/// <summary>Upstream English naming rules with optional Chinese localization overlay.</summary>
public sealed class EquipmentNames
{
    private sealed record Name(string Text,bool Full,string Type);
    private readonly Dictionary<string,Name> weapons,parts,items;
    private readonly Dictionary<string,string> localized;
    private EquipmentNames(Dictionary<string,Name> weapons,Dictionary<string,Name> parts,Dictionary<string,Name> items,Dictionary<string,string> localized=null)
    {this.weapons=weapons;this.parts=parts;this.items=items;this.localized=localized??new(StringComparer.Ordinal);}
    public static EquipmentNames Load(byte[] weapons,byte[] parts,byte[] items)=>new(Parse(weapons),Parse(parts),Parse(items));
    public EquipmentNames WithLocalized(byte[] json)
    {
        if(json==null||json.Length==0)return this;
        if(json.Length>2*1024*1024)throw new SaveReadException("NAMES","中文名称表超过上限。");
        try
        {
            ReadOnlyMemory<byte> data=json;
            if(json.AsSpan().StartsWith(new byte[]{239,187,191}))data=data[3..];
            using var doc=JsonDocument.Parse(data,new(){MaxDepth=4});
            var map=new Dictionary<string,string>(StringComparer.Ordinal);
            foreach(var p in doc.RootElement.EnumerateObject())
            {
                string val=p.Value.GetString();
                if(!string.IsNullOrWhiteSpace(val)&&p.Name.Length<=512&&val.Length<=512&&!val.Any(char.IsControl))
                    map[p.Name]=val;
            }
            return new(weapons,parts,items,map);
        }
        catch(Exception e)when(e is JsonException or InvalidOperationException or FormatException)
        {throw new SaveReadException("NAMES","中文名称表格式不受支持。",e);}
    }
    public string LookupLocalized(string resourcePath)=>resourcePath!=null&&localized.TryGetValue(resourcePath,out var zh)?zh:null;
    private static Dictionary<string,Name> Parse(byte[] bytes)
    {
        if(bytes.Length>2*1024*1024)throw new SaveReadException("NAMES","名称表超过上限。");
        try
        {
            ReadOnlyMemory<byte> data=bytes;
            if(bytes.AsSpan().StartsWith(new byte[]{239,187,191}))data=data[3..];
            using var doc=JsonDocument.Parse(data,new(){MaxDepth=8});var result=new Dictionary<string,Name>(StringComparer.Ordinal);
            foreach(var p in doc.RootElement.EnumerateObject())
            {
                var keys=new HashSet<string>();foreach(var f in p.Value.EnumerateObject())if(!keys.Add(f.Name))throw new FormatException();
                string name=p.Value.TryGetProperty("name",out var n)?n.GetString():null;
                if(p.Name.Length>512||p.Name.Any(char.IsControl)||name?.Length>512||name?.Any(char.IsControl)==true)throw new FormatException();
                bool full=p.Value.TryGetProperty("has_full_name",out var ffull)&&ffull.GetBoolean();
                string type=p.Value.TryGetProperty("type",out var typed)?typed.GetString():null;
                if(!result.TryAdd(p.Name,new(name,full,type)))throw new FormatException();
            }
            return result;
        }
        catch(Exception e)when(e is JsonException or InvalidOperationException or FormatException)
        {throw new SaveReadException("NAMES","名称表格式不受支持。",e);}
    }
    public EquipmentSerialInfo Apply(EquipmentSerialInfo info)
    {
        if(!info.IsDecoded)return info;
        EquipmentAsset Field(string key)=>info.Assets.Single(a=>a.Field==key);
        var table=info.IsWeapon==true?weapons:parts;
        var typePath=Field("类型").ResourcePath;
        info=info with {EquipmentType=info.IsWeapon==true?"Weapon":typePath!=null&&items.TryGetValue(typePath,out var typed)?typed.Type??"":""};
        Name Lookup(Dictionary<string,Name> map,EquipmentAsset field)=>field.ResourcePath!=null&&map.TryGetValue(field.ResourcePath,out var n)?n:null;
        string Zh(EquipmentAsset field)=>LookupLocalized(field.ResourcePath);

        var title=Field("名称后缀");var prefix=Field("前缀");var typeField=Field("类型");
        string enName=null,zhName=null;bool complete=true;
        if(info.IsWeapon==true)
        {
            enName=Lookup(table,title)?.Text;
            zhName=Zh(title);
        }
        else
        {
            var item=Lookup(items,typeField);enName=item?.Text;zhName=Zh(typeField);
            if(item?.Full!=true)
            {
                var titled=Lookup(table,title);
                if(titled!=null){enName=titled.Text;zhName=Zh(title)??zhName;}
                else if(!title.IsNone)complete=false;
            }
        }
        if(string.IsNullOrWhiteSpace(enName)&&string.IsNullOrWhiteSpace(zhName))
            return info with{DisplayName="未知装备",NameStatus="名称未识别，保留资源路径与索引。"};

        var enPrefix=Lookup(table,prefix)?.Text;
        var zhPrefix=Zh(prefix);
        if(string.IsNullOrWhiteSpace(enPrefix)&&string.IsNullOrWhiteSpace(zhPrefix)&&!prefix.IsNone)complete=false;

        string fullEn=string.IsNullOrWhiteSpace(enPrefix)?enName??"":$"{enPrefix} {enName}";
        bool hasZh=!string.IsNullOrWhiteSpace(zhName)||!string.IsNullOrWhiteSpace(zhPrefix);
        if(hasZh)
        {
            string finalTitle=zhName??enName??"";
            string finalPrefix=zhPrefix??enPrefix??"";
            string fullZh=string.IsNullOrWhiteSpace(finalPrefix)?finalTitle:$"{finalPrefix} {finalTitle}";
            string status=string.IsNullOrWhiteSpace(fullEn)?"已应用中文名称。":$"中文名称（英文原名：{fullEn}）。";
            return info with{DisplayName=fullZh,NameStatus=status};
        }
        return info with{DisplayName=fullEn,NameStatus=complete?"上游英文名称。":"上游英文名称可能不完整（部分名称资源未知）。"};
    }
}
