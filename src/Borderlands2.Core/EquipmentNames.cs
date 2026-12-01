using System.Text.Json;
namespace Borderlands2.Core;

/// <summary>Upstream English naming rules; data remains an external local reference.</summary>
public sealed class EquipmentNames
{
    private sealed record Name(string Text,bool Full,string Type);
    private readonly Dictionary<string,Name> weapons,parts,items;
    private EquipmentNames(Dictionary<string,Name> weapons,Dictionary<string,Name> parts,Dictionary<string,Name> items)
    {this.weapons=weapons;this.parts=parts;this.items=items;}
    public static EquipmentNames Load(byte[] weapons,byte[] parts,byte[] items)=>new(Parse(weapons),Parse(parts),Parse(items));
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
        var title=Field("名称后缀");var prefix=Field("前缀");string name=null;bool complete=true;
        if(info.IsWeapon==true)name=Lookup(table,title)?.Text;
        else
        {
            var item=Lookup(items,Field("类型"));name=item?.Text;
            if(item?.Full!=true)
            {
                var titled=Lookup(table,title);
                if(titled!=null)name=titled.Text;
                else if(!title.IsNone)complete=false;
            }
        }
        if(string.IsNullOrWhiteSpace(name))return info with{DisplayName="未知装备",NameStatus="名称未识别，保留资源路径与索引。"};
        var prefixed=Lookup(table,prefix)?.Text;
        if(!string.IsNullOrWhiteSpace(prefixed))name=prefixed+" "+name;
        else if(!prefix.IsNone)complete=false;
        return info with{DisplayName=name,NameStatus=complete?"上游英文名称（未汉化）。":"上游英文名称可能不完整（部分名称资源未知）。"};
    }
}
