using Borderlands2.Core;

namespace Borderlands2.Application;

public sealed record ProgressionPreview(SaveSnapshot Snapshot, string Path, string Fingerprint, int Revision, string Title, string Description);
public sealed record BatchImportPreview(SaveSnapshot Snapshot, string SourcePath, string DraftFingerprint, string CodeInput, int Revision, string TargetLocation, int ImportedCount, int Before, int After, int Capacity, IReadOnlyList<string> Names);

public sealed partial class EditSession
{
    private string backpackSlotsInput="12",bankSlotsInput="6";
    private int weaponSlotsIndex,playthroughCompletedIndex,lastPlaythroughIndex;

    public ProgressionSummary Progression {get;private set;}=ProgressionSummary.Empty;
    public string BackpackSlotsInput {get=>backpackSlotsInput;set{if(backpackSlotsInput==value)return;backpackSlotsInput=value??"";revision++;Changed();}}
    public string BankSlotsInput {get=>bankSlotsInput;set{if(bankSlotsInput==value)return;bankSlotsInput=value??"";revision++;Changed();}}
    public int WeaponSlotsIndex {get=>weaponSlotsIndex;set{if(value is <0 or >2||weaponSlotsIndex==value)return;weaponSlotsIndex=value;revision++;Changed();}}
    public int PlaythroughCompletedIndex
    {
        get=>playthroughCompletedIndex;
        set
        {
            if(value is <0 or >2||playthroughCompletedIndex==value)return;
            playthroughCompletedIndex=value;
            if(lastPlaythroughIndex>playthroughCompletedIndex)lastPlaythroughIndex=playthroughCompletedIndex;
            revision++;Changed();
        }
    }
    public int LastPlaythroughIndex {get=>lastPlaythroughIndex;set{if(value is <0 or >2||lastPlaythroughIndex==value)return;lastPlaythroughIndex=value;revision++;Changed();}}
    public string FastTravelStatus=>IsLoaded?$"主线快速旅行点：已解锁 {Progression.MainGameVisitedCount} / {ProgressionEditor.MainGameStations.Count}（存档总计 {Progression.VisitedTeleporters.Count} 个）":"打开存档后查看快速旅行点状态。";
    public string CapacitySummary=>IsLoaded?$"当前容量：背包 {Progression.BackpackSlots} 格 · 武器槽 {Progression.WeaponSlots} 格 · 仓库 {Progression.BankSlots} 格":"";

    private void SyncProgressionInputs()
    {
        Progression=source==null?ProgressionSummary.Empty:ProgressionEditor.Read(source);
        backpackSlotsInput=Progression.BackpackSlots.ToString();
        bankSlotsInput=Progression.BankSlots.ToString();
        weaponSlotsIndex=Math.Clamp(Progression.WeaponSlots-2,0,2);
        playthroughCompletedIndex=Math.Clamp(Progression.PlaythroughsCompleted,0,2);
        lastPlaythroughIndex=Math.Clamp(Progression.LastPlaythroughNumber,0,2);
    }

    public async Task<ProgressionPreview?> CreateCapacityPreviewAsync(bool maxAmmoSdu=false,bool maxPreset=false)
    {
        if(!CanEdit||source==null)return null;
        int expected=revision;string path=SourcePath,fp=Draft.Fingerprint;
        try
        {
            int bp,ws,bk;
            if(maxPreset)
            {
                bp=39;ws=4;bk=24;maxAmmoSdu=true;
            }
            else
            {
                if(!int.TryParse(backpackSlotsInput,out bp)||bp is <ProgressionEditor.MinBackpackSlots or >ProgressionEditor.MaxBackpackSlots)
                    throw new ArgumentException($"背包容量请输入 {ProgressionEditor.MinBackpackSlots}–{ProgressionEditor.MaxBackpackSlots} 的整数。");
                if(!int.TryParse(bankSlotsInput,out bk)||bk is <ProgressionEditor.MinBankSlots or >ProgressionEditor.MaxBankSlots)
                    throw new ArgumentException($"仓库容量请输入 {ProgressionEditor.MinBankSlots}–{ProgressionEditor.MaxBankSlots} 的整数。");
                ws=weaponSlotsIndex+2;
            }
            var edits=Draft.ChangesFrom(source.Inspection.Character);
            busy=true;Error="";Changed();
            var current=await Task.Run(()=>BasicFieldEditor.Apply(source,edits));
            var before=ProgressionEditor.Read(current);
            var next=await Task.Run(()=>ProgressionEditor.SetCapacities(current,bp,ws,bk,maxAmmoSdu));
            if(expected!=revision||path!=SourcePath)throw new SaveReadException("STALE","输入已改变，请重新预览。");
            var after=ProgressionEditor.Read(next);
            string title=maxPreset?"一键满级黑市扩容":"修改背包与仓库容量";
            string desc=$"背包容量：{before.BackpackSlots} → {after.BackpackSlots} 格\n武器快捷槽：{before.WeaponSlots} → {after.WeaponSlots} 格\n仓库容量：{before.BankSlots} → {after.BankSlots} 格"
                +(maxAmmoSdu?"\n弹药黑市升级（SDU）：全部拉满至 9 级":"");
            return new(next,path,fp,expected,title,desc);
        }
        catch(Exception e){Fail("progression-capacity",e);return null;}
        finally{busy=false;Changed();}
    }

    public async Task<ProgressionPreview?> CreatePlaythroughPreviewAsync()
    {
        if(!CanEdit||source==null)return null;
        int expected=revision;string path=SourcePath,fp=Draft.Fingerprint;
        int completed=playthroughCompletedIndex,last=lastPlaythroughIndex;
        try
        {
            var edits=Draft.ChangesFrom(source.Inspection.Character);
            busy=true;Error="";Changed();
            var current=await Task.Run(()=>BasicFieldEditor.Apply(source,edits));
            var before=ProgressionEditor.Read(current);
            var next=await Task.Run(()=>ProgressionEditor.SetPlaythrough(current,completed,last));
            if(expected!=revision||path!=SourcePath)throw new SaveReadException("STALE","输入已改变，请重新预览。");
            var after=ProgressionEditor.Read(next);
            string[] names={"普通周目","真秘藏猎人模式 (TVHM)","终极秘藏猎人模式 (UVHM)"};
            string desc=$"已解锁周目：{before.PlaythroughSummary} → {after.PlaythroughSummary}\n当前选定周目：{names[Math.Clamp(before.LastPlaythroughNumber,0,2)]} → {names[Math.Clamp(after.LastPlaythroughNumber,0,2)]}\n\n提示：仅修改周目解锁标志，不会改写主线任务进度。";
            return new(next,path,fp,expected,"修改周目解锁状态",desc);
        }
        catch(Exception e){Fail("progression-playthrough",e);return null;}
        finally{busy=false;Changed();}
    }

    public async Task<ProgressionPreview?> CreateUnlockFastTravelPreviewAsync()
    {
        if(!CanEdit||source==null)return null;
        int expected=revision;string path=SourcePath,fp=Draft.Fingerprint;
        try
        {
            var edits=Draft.ChangesFrom(source.Inspection.Character);
            busy=true;Error="";Changed();
            var current=await Task.Run(()=>BasicFieldEditor.Apply(source,edits));
            var (next,added)=await Task.Run(()=>ProgressionEditor.UnlockMainGameTeleporters(current));
            if(expected!=revision||path!=SourcePath)throw new SaveReadException("STALE","输入已改变，请重新预览。");
            if(added==0){Notify("全部 26 个主线快速旅行点均已解锁，无需修改。");return null;}
            var after=ProgressionEditor.Read(next);
            string desc=$"新增主线快速旅行点：{added} 个\n主线已解锁：{after.MainGameVisitedCount} / {ProgressionEditor.MainGameStations.Count}\n存档已有传送点（含 DLC）全部保留不变。";
            return new(next,path,fp,expected,"解锁全部主线快速旅行点",desc);
        }
        catch(Exception e){Fail("progression-fasttravel",e);return null;}
        finally{busy=false;Changed();}
    }

    public bool AcceptProgressionPreview(ProgressionPreview preview)
    {
        if(!CanEdit||source==null||preview.Path!=SourcePath||preview.Fingerprint!=Draft.Fingerprint||preview.Revision!=revision)return false;
        var changes=EditPreview.Changes(source,preview.Snapshot).Concat(new[]{new FieldChange(preview.Title,"操作前",preview.Description)}).ToArray();
        CommitWorking(preview.Snapshot,Array.AsReadOnly(changes));
        Status=$"「{preview.Title}」已加入工作副本，可撤销；请保存。";Changed();return true;
    }

    public async Task<BatchImportPreview?> CreateBatchImportPreviewAsync()
    {
        if(!CanPreviewImport||source==null||CodePreview.ValidCodes.Count==0)return null;
        busy=true;Error="";Changed();
        string input=CodePreview.Input,fingerprint=Draft.Fingerprint,path=SourcePath,dest=ImportDestination;
        int expected=revision;var codes=CodePreview.ValidCodes.ToArray();
        try
        {
            var edits=Draft.ChangesFrom(source.Inspection.Character);
            var result=await Task.Run(()=>
            {
                var current=BasicFieldEditor.Apply(source,edits);
                int before=0,after=0,capacity=0;
                var names=new List<string>();
                for(int i=0;i<codes.Length;i++)
                {
                    var plan=InventoryImport.Prepare(current,codes[i],catalog,targetLocation:dest);
                    if(i==0){before=plan.Before;capacity=plan.Capacity;}
                    after=plan.After;
                    names.Add($"{plan.Name}（{plan.Kind}）");
                    current=plan.Snapshot;
                }
                return (Snapshot:current,Before:before,After:after,Capacity:capacity,Names:names);
            });
            if(expected!=revision||input!=CodePreview.Input||path!=SourcePath||dest!=ImportDestination)
                throw new SaveReadException("STALE","输入已改变，请重新预览导入。");
            return new(result.Snapshot,path,fingerprint,input,expected,dest,codes.Length,result.Before,result.After,result.Capacity,result.Names.AsReadOnly());
        }
        catch(Exception error){Fail("batch-import-preview",error);return null;}
        finally{busy=false;Changed();}
    }

    public bool AcceptBatchImportPreview(BatchImportPreview preview)
    {
        if(busy||source==null)return false;
        if(preview.SourcePath!=SourcePath||preview.Revision!=revision||preview.DraftFingerprint!=Draft.Fingerprint||preview.CodeInput!=CodePreview.Input||preview.TargetLocation!=ImportDestination||preview.Snapshot.Inspection.SourceSha256!=source.Inspection.SourceSha256)
        {Notify("输入或来源已变化，请重新预览导入。");return false;}
        prepared=preview.Snapshot;AssignDraft(prepared.Inspection.Character);preparedFingerprint=Draft.Fingerprint;
        var changes=EditPreview.Changes(source,prepared).Concat(new[]{new FieldChange($"{preview.TargetLocation}批量导入 {preview.ImportedCount} 件",preview.Before,preview.After)}).ToArray();
        CommitWorking(prepared,Array.AsReadOnly(changes));
        Error="";Status=$"已批量导入 {preview.ImportedCount} 件装备到工作副本，尚未写入文件；可撤销或保存。";Changed();return true;
    }
}
