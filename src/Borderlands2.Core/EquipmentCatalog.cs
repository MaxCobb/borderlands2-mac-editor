using System.Text.Json;

namespace Borderlands2.Core;

/// <summary>Immutable PC asset index. Resource paths are not localized display names.</summary>
public sealed class EquipmentCatalog
{
    private EquipmentNames names;
    private Dictionary<string,string> partTypes=new(StringComparer.Ordinal);
    public bool HasPartTypes=>partTypes.Count>0;
    public EquipmentCatalog WithPartTypes(byte[] weapons,byte[] items)
    {
        var result=new EquipmentCatalog(libraries){names=names};
        foreach(var bytes in new[]{weapons,items})
        {
            if(bytes.Length>2*1024*1024)throw new SaveReadException("CATALOG","部件分类表过大。");
            try
            {
                using var doc=JsonDocument.Parse(bytes.AsMemory(bytes.AsSpan().StartsWith(new byte[]{239,187,191})?3:0),new(){MaxDepth=8});
                foreach(var entry in doc.RootElement.EnumerateObject())
                    if(!result.partTypes.TryAdd(entry.Name,entry.Value.GetProperty("type").GetString()!))throw new FormatException();
            }
            catch(Exception e)when(e is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
            {throw new SaveReadException("CATALOG","部件分类表格式不受支持。",e);}
        }
        return result;
    }
    private bool MatchesSlot(EquipmentAsset field,string path)
    {
        if(field.Group is not ("WeaponParts" or "ItemParts"))return true;
        string type=field.Field switch
        {
            "枪身"=>"Body","握把"=>"Grip","枪管"=>"Barrel","瞄具"=>"Sight","枪托"=>"Stock",
            "元素"=>"Elemental","附件 1"=>"Accessory1","附件 2"=>"Accessory2","材质"=>"Material",
            "Alpha 部件"=>"Alpha","Beta 部件"=>"Beta","Gamma 部件"=>"Gamma","Delta 部件"=>"Delta",
            "Epsilon 部件"=>"Epsilon","Zeta 部件"=>"Zeta","Eta 部件"=>"Eta","Theta 部件"=>"Theta",_=>""
        };
        if(type.Length>0)return partTypes.TryGetValue(path,out var actual)&&actual==type
            &&(field.Group!="WeaponParts"||field.Field!="元素"||path.Split('.').Last().Contains("_Elemental_",StringComparison.OrdinalIgnoreCase));
        if(field.Field=="前缀")return path.Contains(".Prefix",StringComparison.OrdinalIgnoreCase);
        if(field.Field=="名称后缀")return path.Contains(".Title",StringComparison.OrdinalIgnoreCase);
        return false;
    }
    // Match whole resource-name tokens, never substrings (e.g. AR inside Barrel).
    public static string WeaponFamily(string path)
    {
        if(string.IsNullOrEmpty(path))return "";
        var tokens=path.Split(new[]{'.','_'},StringSplitOptions.RemoveEmptyEntries);
        string[][] families={new[]{"突击步枪","AR","AssaultRifle","AssaultRifles"},new[]{"狙击步枪","SR","Sniper","SniperRifle","SniperRifles"},
            new[]{"冲锋枪","SMG"},new[]{"火箭筒","RL","Launcher","Launchers"},new[]{"手枪","Pistol","Pistols"},new[]{"霰弹枪","SG","Shotgun","Shotguns"}};
        var matches=families.Where(f=>tokens.Any(t=>f.Skip(1).Contains(t,StringComparer.OrdinalIgnoreCase))).ToArray();
        return matches.Length==1?matches[0][0]:"";
    }
    public string WeaponFamily(EquipmentSerialInfo equipment)=>equipment.IsWeapon==true
        ?WeaponFamily(equipment.Assets.FirstOrDefault(a=>a.Field=="类型") is {} type?Resolve(type).ResourcePath:null):"";
    public static string ItemFamily(string path)
    {
        if(string.IsNullOrEmpty(path))return "";
        var tokens=path.Split(new[]{'.','_'},StringSplitOptions.RemoveEmptyEntries);
        string[][] families={
            new[]{"护盾","Shield","Shields"},
            new[]{"手雷模组","GrenadeMod","GrenadeMods","Grenade"},
            new[]{"职业模组","ClassMod","ClassMods"},
            new[]{"圣物","Artifact","Artifacts","Relic","Relics"}
        };
        var matches=families.Where(f=>tokens.Any(t=>f.Skip(1).Contains(t,StringComparer.OrdinalIgnoreCase))).ToArray();
        return matches.Length==1?matches[0][0]:"";
    }
    public string ItemFamily(EquipmentSerialInfo equipment)
    {
        if(equipment?.IsWeapon!=false)return "";
        string fromType=EquipmentLabels.FriendlyItemType(equipment.EquipmentType);
        if(fromType.Length>0)return fromType;
        return ItemFamily(equipment.Assets.FirstOrDefault(a=>a.Field=="类型") is {} type?Resolve(type).ResourcePath:null);
    }
    public EquipmentCatalog WithNames(EquipmentNames value)=>new(libraries){names=value,partTypes=partTypes};
    private readonly Dictionary<(int Set,string Group),string[][]> libraries;
    public IReadOnlyList<int> ResourceSetIds=>Array.AsReadOnly(libraries.Keys.Select(k=>k.Set).Distinct().Order().ToArray());
    private EquipmentCatalog(Dictionary<(int,string),string[][]> libraries)=>this.libraries=libraries;
    public static EquipmentCatalog Load(ReadOnlySpan<byte> json)
    {
        if(json.Length>2*1024*1024)throw new SaveReadException("CATALOG","资源表超过大小上限。");
        if(json.StartsWith(new byte[]{0xEF,0xBB,0xBF}))json=json[3..];
        try
        {
            using var doc=JsonDocument.Parse(json.ToArray(),new(){MaxDepth=16});
            void Unique(JsonElement e)
            {
                if(e.ValueKind==JsonValueKind.Object)
                {
                    var keys=new HashSet<string>(StringComparer.Ordinal);
                    foreach(var p in e.EnumerateObject()){if(!keys.Add(p.Name))throw new FormatException();Unique(p.Value);}
                }
                else if(e.ValueKind==JsonValueKind.Array)foreach(var child in e.EnumerateArray())Unique(child);
            }
            Unique(doc.RootElement);
            var root=doc.RootElement;if(root.GetProperty("version").GetInt32()!=7)throw new FormatException();
            var result=new Dictionary<(int,string),string[][]>();var setIds=new HashSet<int>();
            foreach(var set in root.GetProperty("sets").EnumerateArray())
            {
                int id=set.GetProperty("id").GetInt32();if(id is <0 or >255||!setIds.Add(id))throw new FormatException();
                foreach(var group in set.GetProperty("libraries").EnumerateObject())
                {
                    var subs=new List<string[]>();
                    foreach(var sub in group.Value.GetProperty("sublibraries").EnumerateArray())
                    {
                        // Empty placeholders reserve indices; never compact them away.
                        if(!sub.TryGetProperty("assets",out var assets)||assets.GetArrayLength()==0)
                        {subs.Add(Array.Empty<string>());continue;}
                        string package=Text(sub.GetProperty("package"));
                        subs.Add(assets.EnumerateArray().Select(a=>package+"."+Text(a)).ToArray());
                    }
                    if(!result.TryAdd((id,group.Name),subs.ToArray()))throw new FormatException();
                }
            }
            return new(result);
        }
        catch(Exception e)when(e is JsonException or FormatException or InvalidOperationException or KeyNotFoundException or OverflowException)
        {throw new SaveReadException("CATALOG","资源表格式或版本不受支持。",e);}
    }
    private static string Text(JsonElement value)
    {
        string text=value.GetString();
        if(string.IsNullOrWhiteSpace(text)||text.Length>512||text.Any(char.IsControl))throw new FormatException();return text;
    }
    public IReadOnlyList<EquipmentAsset> Choices(EquipmentAsset field,int setId,EquipmentSerialInfo equipment=null)
    {
        var result=new List<EquipmentAsset>();
        string family=equipment==null?"":WeaponFamily(equipment);
        string itemFamily=equipment==null?"":ItemFamily(equipment);
        if(field.Group is not ("Manufacturers" or "WeaponTypes" or "ItemTypes" or "BalanceDefs"))
            result.Add(new(field.Field,field.Group,-1,-1,-1,true));
        foreach(int set in new[]{0,setId}.Distinct())
        {
            if(!libraries.TryGetValue((set,field.Group),out var subs))continue;
            for(int sub=0;sub<subs.Length;sub++)for(int asset=0;asset<subs[sub].Length;asset++)
                if(MatchesSlot(field,subs[sub][asset])
                    &&(equipment?.IsWeapon!=true||field.Group!="WeaponParts"
                        ||(family.Length>0&&WeaponFamily(subs[sub][asset])==family))
                    &&(equipment?.IsWeapon!=false||field.Group!="ItemParts"
                        ||itemFamily.Length==0||ItemFamily(subs[sub][asset])==itemFamily))result.Add(new(field.Field,field.Group,set,sub,asset,false){ResourcePath=subs[sub][asset],LocalizedName=names?.LookupLocalized(subs[sub][asset]),Resolution="已解析资源路径"});
        }
        // An explicit non-elemental resource is preferable to a duplicate null reference in the UI.
        if(field.Group=="WeaponParts"&&field.Field=="元素"&&result.Any(a=>a.ResourcePath?.EndsWith("_Elemental_None",StringComparison.OrdinalIgnoreCase)==true))
            result.RemoveAll(a=>a.IsNone);
        return result.AsReadOnly();
    }
    /// <summary>Unfiltered resource choices for defining a new item or changing its basic fields.</summary>
    public IReadOnlyList<EquipmentAsset> RawChoices(string field,string group,int setId)
    {
        var result=new List<EquipmentAsset>();
        foreach(int set in new[]{0,setId}.Distinct())
        {
            if(!libraries.TryGetValue((set,group),out var subs))continue;
            for(int sub=0;sub<subs.Length;sub++)for(int asset=0;asset<subs[sub].Length;asset++)
                result.Add(new(field,group,set,sub,asset,false){ResourcePath=subs[sub][asset],Resolution="已解析资源路径"});
        }
        return result.AsReadOnly();
    }
    public EquipmentAsset Resolve(EquipmentAsset asset)
    {
        if(asset.IsNone)return asset;
        string path=null,status;
        if(!libraries.TryGetValue((asset.SetId,asset.Group),out var subs))status="未知资源集或分类";
        else if(asset.Sublibrary<0||asset.Sublibrary>=subs.Length)status="未知子库";
        else if(asset.Asset<0||asset.Asset>=subs[asset.Sublibrary].Length)status="未知资源索引";
        else{path=subs[asset.Sublibrary][asset.Asset];status="已解析资源路径";}
        return asset with {ResourcePath=path,LocalizedName=names?.LookupLocalized(path),Resolution=status};
    }
    public EquipmentSerialInfo Resolve(EquipmentSerialInfo info)=>!info.IsDecoded?info:
        ApplyNames(info with {Assets=Array.AsReadOnly(info.Assets.Select(Resolve).ToArray())});
    private EquipmentSerialInfo ApplyNames(EquipmentSerialInfo info)=>names?.Apply(info)??info;

    /// <summary>Finds the matching weapon Prefix asset for a chosen Accessory 1 (or Elemental when Accessory 1 is None).</summary>
    public EquipmentAsset FindMatchingWeaponPrefix(EquipmentSerialInfo equipment, EquipmentAsset newAccessory)
    {
        if (equipment is not { IsDecoded: true, IsWeapon: true }) return null;
        var prefixField = equipment.Assets.FirstOrDefault(a => a.Field == "前缀");
        if (prefixField == null) return null;

        string mfrPath = equipment.Assets.FirstOrDefault(a => a.Field == "制造商")?.ResourcePath ?? "";
        string mfr = mfrPath.Split('.').LastOrDefault() ?? "";
        var candidates = Choices(prefixField, equipment.SetId ?? 0, equipment).Where(c => !c.IsNone && !string.IsNullOrEmpty(c.ResourcePath)).ToArray();
        if (candidates.Length == 0) return null;

        bool IsMfrPrefix(string path) => !string.IsNullOrEmpty(mfr) && path.Contains($".Prefix_{mfr}.", StringComparison.OrdinalIgnoreCase);
        static bool IsGenericPrefix(string path) => path.Contains(".Prefix.", StringComparison.OrdinalIgnoreCase);

        if (!newAccessory.IsNone && !string.IsNullOrEmpty(newAccessory.ResourcePath))
        {
            string accShort = newAccessory.ResourcePath.Split('.').LastOrDefault() ?? "";
            int idx = accShort.IndexOf("_Accessory_", StringComparison.OrdinalIgnoreCase);
            string suffix = idx >= 0 ? accShort[(idx + "_Accessory_".Length)..] : accShort;
            string lastToken = suffix.Split('_', StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? suffix;

            EquipmentAsset Match(Func<string, bool> predicate) =>
                candidates.FirstOrDefault(c => IsMfrPrefix(c.ResourcePath) && predicate(c.ResourcePath))
                ?? candidates.FirstOrDefault(c => IsGenericPrefix(c.ResourcePath) && predicate(c.ResourcePath));

            return Match(p => p.EndsWith(".Prefix_" + suffix, StringComparison.OrdinalIgnoreCase))
                ?? Match(p => p.EndsWith("_" + suffix, StringComparison.OrdinalIgnoreCase))
                ?? (lastToken.Length >= 4 ? Match(p => p.EndsWith("_" + lastToken, StringComparison.OrdinalIgnoreCase)) : null);
        }

        // Accessory 1 cleared -> fall back to weapon's Elemental prefix if present.
        string elemPath = equipment.Assets.FirstOrDefault(a => a.Field == "元素")?.ResourcePath ?? "";
        foreach (var elem in new[] { "Fire", "Corrosive", "Shock", "Slag" })
        {
            if (elemPath.Contains("_" + elem, StringComparison.OrdinalIgnoreCase))
            {
                return candidates.FirstOrDefault(c => IsMfrPrefix(c.ResourcePath) && c.ResourcePath.EndsWith("_Elemental_" + elem, StringComparison.OrdinalIgnoreCase))
                    ?? candidates.FirstOrDefault(c => IsGenericPrefix(c.ResourcePath) && c.ResourcePath.EndsWith("_Elemental_" + elem, StringComparison.OrdinalIgnoreCase));
            }
        }
        return null;
    }
}
