using Borderlands2.Core;
namespace Borderlands2.Application;
public sealed record EquipmentAssetPreview(SaveSnapshot Snapshot,string Path,string Fingerprint,int Revision,string Serial,int Index,bool Weapon,EquipmentAsset Old,EquipmentAsset Replacement,string Location="背包",EquipmentAsset? SyncedOldPrefix=null,EquipmentAsset? SyncedNewPrefix=null);
public sealed partial class EditSession
{
    private EquipmentAsset? assetField,assetChoice;
    private string assetFilter="";
    private bool autoSyncPrefix=true;
    private IReadOnlyList<EquipmentAsset> assetFields=Array.Empty<EquipmentAsset>(),assetOptions=Array.Empty<EquipmentAsset>();
    public bool CanEditAsset=>CanEdit&&catalog!=null&&SelectedInventory is {Equipment.IsDecoded:true};
    public bool AutoSyncPrefix{get=>autoSyncPrefix;set{if(autoSyncPrefix==value)return;autoSyncPrefix=value;revision++;Changed();}}
    public IReadOnlyList<EquipmentAsset> AssetFields=>assetFields;
    public EquipmentAsset? SelectedAssetField
    {
        get=>assetField;
        set{if(assetField==value)return;revision++;assetField=value;assetChoice=null;assetFilter="";RefreshAssetChoices();Changed();}
    }
    public string AssetFilter{get=>assetFilter;set{if(assetFilter==value)return;revision++;assetFilter=value??"";assetChoice=null;RefreshAssetChoices();Changed();}}
    public EquipmentAsset? SelectedAssetChoice{get=>assetChoice;set{if(assetChoice==value)return;revision++;assetChoice=value;Changed();}}
    public string CurrentAsset=>assetField?.Description??"请选择字段。";
    public IReadOnlyList<EquipmentAsset> AssetChoices=>assetOptions;
    private int matchingAssetCount;
    public string AssetChoiceSummary=>WeaponFilterNote+$"匹配 {matchingAssetCount} 项，显示前 {assetOptions.Count} 项。可输入内部资源名进一步缩小范围。";
    private string WeaponFilterNote=>assetField?.Group=="WeaponParts"&&SelectedInventory?.Equipment is {IsWeapon:true} equipment
        ?catalog?.WeaponFamily(equipment) is {Length:>0} family?$"已按{family}筛选。":"武器类型未识别，暂不提供部件替换候选。"
        :assetField?.Group=="ItemParts"&&SelectedInventory?.Equipment is {IsWeapon:false} itemEq
            &&catalog?.ItemFamily(itemEq) is {Length:>0} itemFamily?$"已按{itemFamily}筛选。":"";
    private void RefreshAssetChoices()
    {
        var matches=catalog==null||assetField==null?Array.Empty<EquipmentAsset>():(assetField.Field is "类型" or "平衡定义" or "制造商"?catalog.RawChoices(assetField.Field,assetField.Group,SelectedInventory!.Equipment.SetId??0):catalog.Choices(assetField,SelectedInventory!.Equipment.SetId??0,SelectedInventory.Equipment)).Where(a=>a.IsNone||a.ChoiceLabel.Contains(assetFilter,StringComparison.OrdinalIgnoreCase)||a.FriendlyChoiceLabel.Contains(assetFilter,StringComparison.OrdinalIgnoreCase)).ToArray();
        matchingAssetCount=matches.Length;assetOptions=matches.Take(200).ToArray();
    }

    public bool CanPreviewAsset=>CanEditAsset&&assetField!=null&&assetChoice!=null;
    private void SyncAssetInputs(){assetFields=SelectedInventory?.Equipment.Assets.ToArray()??Array.Empty<EquipmentAsset>();assetField=assetFields.FirstOrDefault(a=>a.Field=="制造商");assetChoice=null;assetFilter="";RefreshAssetChoices();}
    public async Task<EquipmentAssetPreview?> CreateAssetPreviewAsync()
    {
        if(!CanPreviewAsset||source==null||SelectedInventory==null)return null;
        var item=SelectedInventory;var old=assetField!;var choice=assetChoice!;string fp=Draft.Fingerprint,path=SourcePath;int rev=revision;
        try
        {
            if(old.IsNone==choice.IsNone&&(old.IsNone||(old.SetId==choice.SetId&&old.Sublibrary==choice.Sublibrary&&old.Asset==choice.Asset))) {Notify("资源没有实际变化。");return null;}
            var edits=Draft.ChangesFrom(source.Inspection.Character);busy=true;Error="";Changed();
            EquipmentAsset? syncedOld=null,syncedNew=null;
            var snapshot=await Task.Run(()=>
            {
                var next=InventoryManagement.SetAsset(BasicFieldEditor.Apply(source,edits),item,choice,catalog!);
                if(autoSyncPrefix&&item.Equipment.IsWeapon==true&&old.Field=="附件 1")
                {
                    var oldPrefix=item.Equipment.Assets.FirstOrDefault(a=>a.Field=="前缀");
                    var matched=catalog!.FindMatchingWeaponPrefix(item.Equipment,choice);
                    if(matched!=null&&oldPrefix!=null&&(oldPrefix.IsNone||oldPrefix.SetId!=matched.SetId||oldPrefix.Sublibrary!=matched.Sublibrary||oldPrefix.Asset!=matched.Asset))
                    {
                        var refreshed=InventoryReader.Read(next,catalog).Entries.Single(e=>e.Location==item.Location&&e.Kind==item.Kind&&e.Index==item.Index);
                        next=InventoryManagement.SetAsset(next,refreshed,matched,catalog);
                        syncedOld=oldPrefix;syncedNew=matched;
                    }
                }
                return next;
            });
            if(rev!=revision||SelectedInventory!=item)throw new SaveReadException("STALE","输入已改变，请重新预览。");
            return new(snapshot,path,fp,rev,item.RawSerialBase64,item.Index,item.Equipment.IsWeapon==true,old,choice,item.Location,syncedOld,syncedNew);
        }
        catch(Exception error){Fail("equipment-asset",error);return null;}
        finally{busy=false;Changed();}
    }
    public bool AcceptAssetPreview(EquipmentAssetPreview preview)
    {
        if(!CanPreviewAsset||source==null||preview.Path!=SourcePath||preview.Revision!=revision||preview.Fingerprint!=Draft.Fingerprint||preview.Serial!=SelectedInventory?.RawSerialBase64||preview.Index!=SelectedInventory.Index||preview.Replacement!=assetChoice||preview.Location!=SelectedInventory.Location)return false;
        prepared=preview.Snapshot;pendingDuplicate=true;

        AssignDraft(prepared.Inspection.Character);preparedFingerprint=Draft.Fingerprint;
        Changes=Array.AsReadOnly(EditPreview.Changes(source,prepared).Concat(new[]{new FieldChange("装备 "+preview.Old.Field,preview.Old.ChoiceLabel,preview.Replacement.ChoiceLabel)}).ToArray());
        CommitWorking(prepared,Changes);
        Status="单件资源修改已加入预览；兼容性尚需游戏验证，请另存。";Error="";Changed();return true;
    }
}
