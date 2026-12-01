using Gibbed.Borderlands2.ProtoBufFormats.WillowTwoSave;

namespace Borderlands2.Core;

public sealed record InventoryEntry(string Location, int Index, string Kind, string Equipped,
    string Quantity, string Mark, int SerialBytes, string RawSerialBase64)
{
    public EquipmentSerialInfo Equipment {get;init;} = EquipmentSerialReader.Read(Array.Empty<byte>());
    public string DisplayName=>Equipment.DisplayName;
    public string DisplayMeta
    {
        get
        {
            string type=Equipment.IsWeapon==true?"武器":Equipment.IsWeapon==false?(EquipmentLabels.FriendlyItemType(Equipment.EquipmentType) is {Length:>0} zh?zh:"物品"):Kind;
            string qty=Quantity is not ("—" or "1")?$" ×{Quantity}":"";
            return $"{type}{qty} · {Equipped}";
        }
    }
    public string DisplayLevel=>Equipment.ManufacturerGrade is int level?$"Lv.{level}":"—";
    public bool IsFavorite=>Mark=="收藏";
    public bool IsJunk=>Mark=="垃圾";
    public bool IsEquippedItem=>Equipped is not ("未装备" or "—");
    public double ListOpacity=>IsJunk?0.55:1.0;
    public string DisplayBadge=>string.Join(" ",new[]{IsFavorite?"★ 收藏":null,IsJunk?"垃圾":null,IsEquippedItem?Equipped:null}.Where(s=>!string.IsNullOrEmpty(s)));
    public bool HasBadge=>DisplayBadge.Length>0;
    public string Label => $"{Location} · {Kind} #{Index} · {Equipment.DisplayName} · {Equipped}";
    public string Detail => $"位置：{Location} / {Kind} #{Index}\n装备状态：{Equipped}\n数量：{Quantity}\n标记：{Mark}\n序列数据：{SerialBytes} 字节";
}
public sealed record InventorySummary(IReadOnlyList<InventoryEntry> Entries, int Weapons, int Items,
    int Bank, int LegacyWeapons, int LegacyItems)
{
    public string Description => $"背包武器 {Weapons} 件 · 背包物品 {Items} 件 · 仓库 {Bank} 格";
    public string Note => "只读浏览；校验通过后显示装备等级字段与部件索引，资源路径与英文名称由本地表解析，部分名称可能未识别。"
        + (LegacyWeapons+LegacyItems>0 ? $" 此外有旧格式武器 {LegacyWeapons} 件、物品 {LegacyItems} 件，暂未展开，未计入下方列表。" : "");
    public static InventorySummary Empty {get;} = new(Array.Empty<InventoryEntry>(),0,0,0,0,0);
}

/// <summary>Read-only projection; never serializes the typed model back into the save.</summary>
public static class InventoryReader
{
    public static InventorySummary Read(SaveSnapshot source, EquipmentCatalog catalog=null)
    {
        ArgumentNullException.ThrowIfNull(source);
        using var stream = new MemoryStream(source.Protobuf, writable:false);
        var game = ProtoBuf.Serializer.Deserialize<WillowTwoPlayerSaveGame>(stream);
        var entries = new List<InventoryEntry>();
        static string Mark(int mark) => mark switch {0=>"垃圾",1=>"普通",2=>"收藏",_=>$"未知标记（{mark}）"};
        void Add(string location,int index,string kind,string equipped,string quantity,string mark,byte[] serial)
        {
            entries.Add(new(location,index,kind,equipped,quantity,mark,serial?.Length??0,
                serial is {Length:>0}?Convert.ToBase64String(serial):"无序列数据")
            {Equipment=Decode(serial,kind)});
        }
        EquipmentSerialInfo Decode(byte[] serial,string kind)
        {
            var decoded=EquipmentSerialReader.Read(serial,kind=="武器"?true:kind=="物品"?false:null);
            return catalog?.Resolve(decoded)??decoded;
        }
        for(int i=0;i<game.PackedWeaponData.Count;i++)
        {
            var item=game.PackedWeaponData[i];int slot=(int)item.QuickSlot;
            Add("背包",i+1,"武器",slot switch {0=>"未装备",>=1 and <=4=>$"武器槽 {slot}",_=>$"未知武器槽（{slot}）"},"—",Mark((int)item.Mark),item.InventorySerialNumber);
        }
        for(int i=0;i<game.PackedItemData.Count;i++)
        {
            var item=game.PackedItemData[i];
            if(OverpowerEditor.IsExpansion(item.InventorySerialNumber,item.Quantity))continue;
            Add("背包",i+1,"物品",item.Equipped?"已装备":"未装备",item.Quantity.ToString(System.Globalization.CultureInfo.InvariantCulture),Mark(item.Mark),item.InventorySerialNumber);
        }
        for(int i=0;i<game.BankSlots.Count;i++)
            Add("仓库",i+1,"条目","—","—","—",game.BankSlots[i].InventorySerialNumber);
        return new(entries.AsReadOnly(),game.PackedWeaponData.Count,game.PackedItemData.Count(i=>!OverpowerEditor.IsExpansion(i.InventorySerialNumber,i.Quantity)),
            game.BankSlots.Count,game.WeaponData.Count,game.ItemData.Count);
    }
}
