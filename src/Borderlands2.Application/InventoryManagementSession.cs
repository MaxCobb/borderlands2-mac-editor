using Borderlands2.Core;
namespace Borderlands2.Application;
public sealed record InventoryOperationPreview(SaveSnapshot Snapshot,string Path,string Fingerprint,int Revision,string Selection,string Title,string Description);
public sealed partial class EditSession
{
    private string inventoryQuantity="1",batchEquipmentLevel="1";
    private int inventoryMarkIndex=1,inventoryWeaponSlot;
    private bool inventoryEquipped;
    public bool HasInventorySelection=>CanEdit&&SelectedInventory is {Equipment.IsDecoded:true};
    public bool IsBackpackSelection=>HasInventorySelection&&SelectedInventory!.Location=="背包";
    public bool IsBackpackWeapon=>IsBackpackSelection&&SelectedInventory!.Equipment.IsWeapon==true;
    public bool IsBackpackItem=>IsBackpackSelection&&SelectedInventory!.Equipment.IsWeapon==false;
    public string InventoryMoveLabel=>SelectedInventory?.Location=="仓库"?"取回背包…":"存入仓库…";
    public string InventoryQuantity{get=>inventoryQuantity;set{if(inventoryQuantity==value)return;inventoryQuantity=value;revision++;Changed();}}
    public int InventoryMarkIndex{get=>inventoryMarkIndex;set{if(value is <0 or >2||inventoryMarkIndex==value)return;inventoryMarkIndex=value;revision++;Changed();}}
    public int InventoryWeaponSlot{get=>inventoryWeaponSlot;set{if(value is <0 or >4||inventoryWeaponSlot==value)return;inventoryWeaponSlot=value;revision++;Changed();}}
    public bool InventoryEquipped{get=>inventoryEquipped;set{if(inventoryEquipped==value)return;inventoryEquipped=value;revision++;Changed();}}
    public string BatchEquipmentLevel{get=>batchEquipmentLevel;set{if(batchEquipmentLevel==value)return;batchEquipmentLevel=value;revision++;Changed();}}
    public bool CanBatchEquipment=>CanEdit&&Inventory.Entries.Any(e=>e.Location==(NavigationIndex==2?"仓库":"背包"));
    public void UseCharacterBatchLevel()
    {
        if(source==null)return;
        try{var draft=BasicFieldEditor.Apply(source,Draft.ChangesFrom(source.Inspection.Character));BatchEquipmentLevel=Math.Clamp(draft.Inspection.Character.Level+draft.Inspection.Character.OverpowerUnlocked,0,127).ToString();}
        catch(Exception e){Fail("batch-level",e);}
    }
    private string SelectionStamp=>SelectedInventory is {} e?$"{e.Location}:{e.Kind}:{e.Index}:{e.RawSerialBase64}":"";
    private void SyncManagementInputs()
    {
        inventoryQuantity=SelectedInventory?.Quantity??"1";
        inventoryMarkIndex=SelectedInventory?.Mark switch{"垃圾"=>0,"收藏"=>2,_=>1};
        inventoryWeaponSlot=SelectedInventory?.Equipped is {} slot&&slot.StartsWith("武器槽 ")&&int.TryParse(slot[4..],out int n)?n:0;
        inventoryEquipped=SelectedInventory?.Equipped=="已装备";
    }
    public async Task<InventoryOperationPreview?> CreateInventoryOperationAsync(string action)
    {
        if(!CanEdit||source==null)return null;
        var item=SelectedInventory;string location=NavigationIndex==2?"仓库":"背包";
        if(action is not ("sync-all" or "sync-equipped")&&!HasInventorySelection)return null;
        string title=action switch{"delete"=>"删除选中装备","duplicate"=>"复制选中装备","move"=>InventoryMoveLabel.TrimEnd('…'),"metadata"=>"修改装备状态","sync-all"=>"同步全部装备等级","sync-equipped"=>"同步已装备等级",_=>throw new ArgumentException("未知操作")};
        int expected=revision;string path=SourcePath,fp=Draft.Fingerprint,selection=SelectionStamp;
        try
        {
            var edits=Draft.ChangesFrom(source.Inspection.Character);
            if(!int.TryParse(inventoryQuantity,out int quantity)||quantity<1)quantity=0;
            int level=0;if(action.StartsWith("sync-")&&(!int.TryParse(batchEquipmentLevel,out level)||level is <0 or >127))throw new ArgumentException("批量等级请输入0–127的整数。");
            if(action=="metadata"&&IsBackpackItem&&quantity==0)throw new ArgumentException("物品数量请输入正整数。");
            int mark=inventoryMarkIndex,slot=inventoryWeaponSlot;bool equipped=inventoryEquipped;
            busy=true;Error="";Changed();
            var result=await Task.Run(()=>
            {
                var current=BasicFieldEditor.Apply(source,edits);
                return action switch
                {
                    "delete"=>InventoryManagement.Delete(current,item!),
                    "duplicate"=>InventoryManagement.Duplicate(current,item!),
                    "move"=>InventoryManagement.Move(current,item!,item!.Location=="仓库"?"背包":"仓库"),
                    "metadata"=>InventoryManagement.SetMetadata(current,item!,item!.Equipment.IsWeapon==false?quantity:null,mark,item.Equipment.IsWeapon==false?equipped:null,item.Equipment.IsWeapon==true?slot:null,catalog),
                    _=>InventoryManagement.SyncLevels(current,location,action=="sync-equipped",level,level)
                };
            });
            if(expected!=revision||path!=SourcePath||selection!=SelectionStamp)throw new SaveReadException("STALE","输入或选择已改变，请重新预览。");
            var before=InventoryReader.Read(source,catalog);var after=InventoryReader.Read(result,catalog);
            string description=$"{title}\n对象：{(action.StartsWith("sync-")?location+"（整个列表，不受搜索过滤影响）":item!.Equipment.DisplayName)}\n背包：{before.Weapons+before.Items} → {after.Weapons+after.Items} 件\n仓库：{before.Bank} → {after.Bank} 格";
            if(action.StartsWith("sync-"))description+=$"\n等级与阶段：{level}";
            if(action=="metadata")description+=$"\n标记：{new[]{"垃圾","普通","收藏"}[mark]}\n"+(item!.Equipment.IsWeapon==true?$"武器槽：{slot}":$"数量：{quantity}，已装备：{equipped}");
            if(action=="move")description+="\n转移后为未装备状态；仓库仅保留装备序列，数量按1处理。";
            return new(result,path,fp,expected,selection,title,description);
        }
        catch(Exception e){Fail("inventory-management",e);return null;}
        finally{busy=false;Changed();}
    }
    public bool AcceptInventoryOperation(InventoryOperationPreview preview)
    {
        if(!CanEdit||source==null||preview.Path!=SourcePath||preview.Fingerprint!=Draft.Fingerprint||preview.Revision!=revision||preview.Selection!=SelectionStamp)return false;
        var changes=EditPreview.Changes(source,preview.Snapshot).Concat(new[]{new FieldChange(preview.Title,"操作前",preview.Description)}).ToArray();
        CommitWorking(preview.Snapshot,Array.AsReadOnly(changes));Status="装备管理操作已加入工作副本，可撤销；请另存。";Changed();return true;
    }
}
