using Borderlands2.Core;
namespace Borderlands2.Application;
public sealed partial class EditSession
{
    private int navigationIndex=1,inventoryFilterIndex;
    private string inventorySearch="";
    private IReadOnlyList<InventoryEntry> visibleInventory=Array.Empty<InventoryEntry>();
    public int NavigationIndex
    {
        get=>navigationIndex;
        set{if(value is <0 or >3||value==navigationIndex)return;navigationIndex=value;inventorySearch="";inventoryFilterIndex=0;RefreshInventoryView();Changed();}
    }
    public bool IsBankPage=>navigationIndex==2;
    public bool ShowCharacterPage=>navigationIndex==0;
    public bool ShowEquipmentPage=>navigationIndex is 1 or 2;
    public bool ShowOtherPage=>navigationIndex==3;
    public string EquipmentPageTitle=>navigationIndex==2?"仓库":"背包";
    public string EquipmentPageNote=>navigationIndex==2?"仓库支持编辑、复制、删除及取回背包；转移时请核对数量。":"选择装备，在右侧编辑；确认后累积到工作副本。";
    public string InventorySearch{get=>inventorySearch;set{if(value==inventorySearch)return;inventorySearch=value??"";RefreshInventoryView();Changed();}}
    public int InventoryFilterIndex{get=>inventoryFilterIndex;set{if(value is <0 or >2||value==inventoryFilterIndex)return;inventoryFilterIndex=value;RefreshInventoryView();Changed();}}
    public IReadOnlyList<InventoryEntry> VisibleInventory=>visibleInventory;
    public bool HasVisibleInventory=>visibleInventory.Count>0;
    public string InventoryCountLabel=>$"显示 {visibleInventory.Count} / {Inventory.Entries.Count(e=>e.Location==(navigationIndex==2?"仓库":"背包"))} 件";
    public string SelectedEquipmentName=>SelectedInventory?.Equipment.DisplayName??"请选择装备";
    public string SelectedEquipmentMeta=>SelectedInventory==null?"从列表选择一件装备查看属性。":$"{SelectedInventory.Location} · {SelectedInventory.Kind} #{SelectedInventory.Index} · {SelectedInventory.Equipped}";
    public string SelectedManufacturer=>EquipmentLabels.FriendlyManufacturer(SelectedInventory?.Equipment.Assets.FirstOrDefault(a=>a.Field=="制造商")?.ResourcePath??"");
    public string CurrentAssetShort=>SelectedAssetField?.IsNone==true?"当前：无":"当前："+(SelectedAssetField?.FriendlyChoiceLabel??"未识别");
    private void RefreshInventoryView()
    {
        var oldSelection=selectedInventory;
        string location=navigationIndex==2?"仓库":"背包",query=inventorySearch.Trim();
        visibleInventory=Array.AsReadOnly(Inventory.Entries.Where(e=>e.Location==location)
            .Where(e=>inventoryFilterIndex==0||(inventoryFilterIndex==1?e.Equipment.IsWeapon==true:e.Equipment.IsWeapon==false))
            .Where(e=>query.Length==0||e.Label.Contains(query,StringComparison.OrdinalIgnoreCase)||e.DisplayMeta.Contains(query,StringComparison.OrdinalIgnoreCase)||e.Mark.Contains(query,StringComparison.OrdinalIgnoreCase)||e.Equipment.Assets.Any(a=>a.ResourcePath?.Contains(query,StringComparison.OrdinalIgnoreCase)==true||a.FriendlyChoiceLabel.Contains(query,StringComparison.OrdinalIgnoreCase))).ToArray());
        if(selectedInventory==null||!visibleInventory.Contains(selectedInventory))selectedInventory=visibleInventory.FirstOrDefault();
        if(!ReferenceEquals(oldSelection,selectedInventory))SyncLevelInputs();
    }
}
