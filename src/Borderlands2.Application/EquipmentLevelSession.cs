using Borderlands2.Core;
namespace Borderlands2.Application;
public sealed record EquipmentLevelPreview(SaveSnapshot Snapshot,string Path,string Fingerprint,int Revision,string Serial,int Index,bool Weapon,int OldGrade,int OldStage,int Grade,int Stage,string Location="背包");
public sealed partial class EditSession
{
    private string equipmentGrade="",equipmentStage="";
    private bool linkEquipmentLevels=true;
    public bool LinkEquipmentLevels
    {
        get=>linkEquipmentLevels;
        set{if(linkEquipmentLevels==value)return;linkEquipmentLevels=value;if(value)equipmentStage=equipmentGrade;SyncEquipmentOp();InvalidateLevel();}
    }
    public bool CanEditEquipmentLevel=>CanEdit&&SelectedInventory is {Equipment.IsDecoded:true};
    public string EquipmentGrade{get=>equipmentGrade;set{if(equipmentGrade==value)return;equipmentGrade=value;if(linkEquipmentLevels)equipmentStage=value;SyncEquipmentOp();InvalidateLevel();}}
    public string EquipmentStage{get=>equipmentStage;set{if(equipmentStage==value)return;equipmentStage=value;if(linkEquipmentLevels)equipmentGrade=value;SyncEquipmentOp();InvalidateLevel();}}
    private void InvalidateLevel(){revision++;Changed();}
    private void SyncLevelInputs()
    {
        revision++;equipmentGrade=SelectedInventory?.Equipment.ManufacturerGrade?.ToString()??"";equipmentStage=SelectedInventory?.Equipment.GameStage?.ToString()??"";SyncEquipmentOp();SyncAssetInputs();SyncManagementInputs();
    }
    public async Task<EquipmentLevelPreview?> CreateEquipmentLevelPreviewAsync()
    {
        if(!CanEditEquipmentLevel||source==null||SelectedInventory==null)return null;
        var item=SelectedInventory;string fp=Draft.Fingerprint,path=SourcePath;int rev=revision;
        try
        {
            if(invalidEquipmentOp)throw new ArgumentException(EquipmentOpNote);
            if(!int.TryParse(EquipmentGrade,out int grade)||!int.TryParse(EquipmentStage,out int stage)||grade is <0 or >127||stage is <0 or >127)
                throw new ArgumentException("装备等级字段必须为0–127；这是编码范围，不保证游戏可用。");
            if(item.Equipment.ManufacturerGrade==grade&&item.Equipment.GameStage==stage){Notify("装备等级没有实际变化。");return null;}
            var edits=Draft.ChangesFrom(source.Inspection.Character);busy=true;Error="";Changed();
            var snapshot=await Task.Run(()=>InventoryManagement.SetLevels(BasicFieldEditor.Apply(source,edits),item,grade,stage));
            if(rev!=revision||path!=SourcePath||SelectedInventory!=item)throw new SaveReadException("STALE","输入已变化，请重新预览。");
            return new(snapshot,path,fp,rev,item.RawSerialBase64,item.Index,item.Equipment.IsWeapon==true,item.Equipment.ManufacturerGrade!.Value,item.Equipment.GameStage!.Value,grade,stage,item.Location);
        }
        catch(Exception error){Fail("equipment-level",error);return null;}
        finally{busy=false;Changed();}
    }
    public bool AcceptEquipmentLevelPreview(EquipmentLevelPreview preview)
    {
        if(!CanEditEquipmentLevel||source==null||preview.Path!=SourcePath||preview.Revision!=revision||preview.Fingerprint!=Draft.Fingerprint||preview.Serial!=SelectedInventory?.RawSerialBase64||preview.Index!=SelectedInventory.Index||preview.Weapon!=(SelectedInventory.Equipment.IsWeapon==true)||preview.Location!=SelectedInventory.Location)return false;
        prepared=preview.Snapshot;pendingDuplicate=true;

        AssignDraft(prepared.Inspection.Character);preparedFingerprint=Draft.Fingerprint;
        Changes=Array.AsReadOnly(EditPreview.Changes(source,prepared).Concat(new[]{new FieldChange("装备等级",preview.OldGrade,preview.Grade),new FieldChange("装备阶段",preview.OldStage,preview.Stage)}).Where(c=>!Equals(c.Before,c.After)).ToArray());
        CommitWorking(prepared,Changes);
        Status="单件装备等级已加入修改预览；其他装备不变，请另存。";Error="";Changed();return true;
    }
}
