using System.ComponentModel;
using System.Globalization;
using System.Text;
using Borderlands2.Core;
using Borderlands2.Infrastructure;

namespace Borderlands2.Application;

public sealed record EquipmentImportPreview(InventoryImportPlan Plan,string SourcePath,string DraftFingerprint,string CodeInput,int Revision,int? DuplicateWeaponIndex=null,string SelectedSerial="",string TargetLocation="背包");

public interface IEditorBackend
{
    SaveSnapshot Open(string path);
    SaveAsResult Save(string source,string target,SaveSnapshot edited);
    OverwriteBackupResult SaveOverwriteWithBackup(string source,SaveSnapshot edited)=>throw new NotSupportedException("当前后端未启用备份覆盖保存。");
}
public sealed class EditorBackend : IEditorBackend
{
    private readonly MiniLzoDecoder codec=new();
    public SaveSnapshot Open(string path)=>new PcSaveReader(codec).Open(new PhysicalSaveFileSystem().Read(path));
    public SaveAsResult Save(string source,string target,SaveSnapshot edited)=>new SafeSaveService(codec).SaveAs(source,target,edited);
    public OverwriteBackupResult SaveOverwriteWithBackup(string source,SaveSnapshot edited)=>new SafeSaveService(codec).SaveOverwriteWithBackup(source,edited);
}
public interface IDiagnosticLog { void Error(string operation,Exception exception); }
public sealed class LocalDiagnosticLog(string? directoryOverride=null) : IDiagnosticLog
{
    public void Error(string operation,Exception exception)
    {
        try
        {
            var folder=directoryOverride??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Borderlands2MacEditor","Logs");
            Directory.CreateDirectory(folder);
            // Deliberately exclude messages/stacks, file paths, hashes, names and save content.
            string code=exception is SaveReadException e?e.Code:exception.GetType().Name;
            File.AppendAllText(Path.Combine(folder,"errors.log"),$"{DateTimeOffset.UtcNow:O} {operation} {code} HResult={exception.HResult}\n");
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException) { }
    }
}

/// <summary>UI-independent single-document state machine. All public operations are awaited by the view.</summary>
public sealed partial class EditSession : INotifyPropertyChanged
{
    private readonly IEditorBackend backend;
    private readonly IDiagnosticLog? log;
    private readonly EquipmentCatalog? catalog;
    public string CatalogStatus {get;}
    public EquipmentCodePreview CodePreview {get;}
    private SaveSnapshot? source,prepared;
    private bool pendingDuplicate;
    public bool CanDuplicateWeapon=>CanEdit&&SelectedInventory is {Location:"背包",Kind:"武器",Equipment.IsDecoded:true};
    public bool CanPreviewImport=>CanEdit&&CodePreview.HasResult;
    public string PendingImportNote=>workChanges.Count==0?"":$"工作副本已累积 {workChanges.Count} 项变化；可继续编辑、撤销或另存。";
    private string checkpoint="";
    private bool busy;
    private int revision;
    private string preparedFingerprint="";
    public EditSession(IEditorBackend backend,IDiagnosticLog? log=null, CatalogLoadResult? resources=null)
    { this.backend=backend;this.log=log;catalog=resources?.Catalog;CodePreview=new(catalog);CodePreview.PropertyChanged+=CodePreviewChanged;CatalogStatus=resources?.Status??"未加载资源表，仅显示索引。";InitializeCreation();Draft.PropertyChanged+=DraftChanged; }
    public event PropertyChangedEventHandler? PropertyChanged;
    public EditDraft Draft {get;private set;}=new();
    public InventorySummary Inventory {get;private set;}=InventorySummary.Empty;
    private InventoryEntry? selectedInventory;
    public InventoryEntry? SelectedInventory
    {
        get=>selectedInventory;
        set
        {
            // ListBox clears SelectedItem while its item source is replaced.
            // Keep the work-snapshot selection until the new list is bound.
            if(value==null&&VisibleInventory.Count>0)return;
            if(selectedInventory==value)return;
            selectedInventory=value;SyncLevelInputs();Changed();
        }
    }
    public string InventoryDetail=>SelectedInventory?.Detail??"选择一个条目查看详情。";
    public string InventoryEquipment=>SelectedInventory?.Equipment.Description??"";
    public string InventoryCode=>SelectedInventory?.Equipment.ExportCode??"";
    public bool CanCopyInventoryCode=>!busy&&SelectedInventory?.Equipment.IsDecoded==true;
    public string InventorySerial=>SelectedInventory?.RawSerialBase64??"";
    public string SourcePath {get;private set;}="";
    public string SourceFileName=>IsLoaded?Path.GetFileName(SourcePath):"尚未打开存档";
    public string LastSavedPath {get;private set;}="";
    public string Status {get;private set;}="选择一个角色存档副本开始。";
    public string Error {get;private set;}="";
    public string LevelNote {get;private set;}="";
    public bool HasError=>Error.Length>0;
    public bool IsBusy=>busy;
    public bool CanOpen=>!busy;
    public bool IsLoaded=>source!=null;
    public bool CanEdit=>IsLoaded&&!busy;
    public bool CanEditLevel=>CanEdit&&source!.Inspection.Character.Level is >=1 and <=BasicFieldEditor.MaxBaseLevel;
    public bool CanEditMoney=>CanEdit&&source!.Inspection.Character.Money!=null;
    public bool CanEditEridium=>CanEdit&&source!.Inspection.Character.Eridium!=null;
    public bool CanEditSeraph=>CanEdit&&source!.Inspection.Character.SeraphCrystals!=null;
    public bool CanEditTorgue=>CanEdit&&source!.Inspection.Character.TorgueTokens!=null;
    public bool HasUnsavedChanges=>IsLoaded&&(Draft.Fingerprint!=checkpoint||source!.ProtobufSha256!=baseline!.ProtobufSha256);
    public bool HasUnconfirmedCharacterDraft=>IsLoaded&&source!=null&&Draft.Fingerprint!=EditDraft.From(source.Inspection.Character).Fingerprint;
    public string UnconfirmedDraftNote=>HasUnconfirmedCharacterDraft?"你有尚未确认的人物属性修改，请先点击「预览并确认人物修改」再保存。":"";
    public string DirtyLabel=>HasUnconfirmedCharacterDraft?"有人物草稿待确认":HasUnsavedChanges?"有未保存修改":IsLoaded?"当前修改已保存或无待保存修改":"";
    public bool HasPreview=>prepared!=null;
    public bool CanPreview=>CanEdit;
    public bool CanSave=>!busy&&prepared!=null&&HasUnsavedChanges&&preparedFingerprint==Draft.Fingerprint;
    public IReadOnlyList<FieldChange> Changes {get;private set;}=Array.Empty<FieldChange>();
    public string RoleLabel=>source?.Inspection.Character.ClassPath switch
    {
        string s when s.Contains("Siren",StringComparison.OrdinalIgnoreCase)=>"魔女",
        string s when s.Contains("Assassin",StringComparison.OrdinalIgnoreCase)=>"刺客",
        string s when s.Contains("Soldier",StringComparison.OrdinalIgnoreCase)=>"突击兵",
        string s when s.Contains("Mercenary",StringComparison.OrdinalIgnoreCase)=>"狂枪手",
        string s when s.Contains("Mechromancer",StringComparison.OrdinalIgnoreCase)=>"机械术士",
        string s when s.Contains("Psycho",StringComparison.OrdinalIgnoreCase)||s.Equals("GD_Lilac_PlayerClass.Character.CharClass_LilacPlayerClass",StringComparison.OrdinalIgnoreCase)=>"疯子",
        null=>"",_=>"未知职业（只读）"
    };
    private void Changed()=>PropertyChanged?.Invoke(this,new(string.Empty));
    private void DraftChanged(object? sender,PropertyChangedEventArgs e)
    { revision++;prepared=null;Changes=workChanges;Error="";LevelNote="";Status="已有工作副本保留；新基础输入请预览后确认。";Changed(); }
    private void CodePreviewChanged(object? sender,PropertyChangedEventArgs e)=>Changed();
    public async Task<EquipmentImportPreview?> CreateImportPreviewAsync()
    {
        if(!CanPreviewImport||source==null)return null;
        busy=true;Error="";Changed();
        string input=CodePreview.Input,fingerprint=Draft.Fingerprint,path=SourcePath;int expected=revision;
        try
        {
            var edits=Draft.ChangesFrom(source.Inspection.Character);
            var plan=await Task.Run(()=>InventoryImport.Prepare(BasicFieldEditor.Apply(source,edits),input,catalog,targetLocation:ImportDestination));
            if(expected!=revision||input!=CodePreview.Input||path!=SourcePath)throw new SaveReadException("STALE","输入已改变，请重新预览导入。");
            return new(plan,path,fingerprint,input,expected,TargetLocation:ImportDestination);
        }
        catch(Exception error){Fail("import-preview",error);return null;}
        finally{busy=false;Changed();}
    }
    public async Task<EquipmentImportPreview?> CreateDuplicateWeaponPreviewAsync()
    {
        if(!CanDuplicateWeapon||source==null||SelectedInventory==null)return null;
        busy=true;Error="";Changed();
        int index=SelectedInventory.Index,expected=revision;string serial=SelectedInventory.RawSerialBase64;
        string path=SourcePath,fingerprint=Draft.Fingerprint;
        try
        {
            var edits=Draft.ChangesFrom(source.Inspection.Character);
            var plan=await Task.Run(()=>InventoryImport.DuplicateWeapon(BasicFieldEditor.Apply(source,edits),index,catalog));
            if(expected!=revision||path!=SourcePath||SelectedInventory?.Index!=index||SelectedInventory.RawSerialBase64!=serial)
                throw new SaveReadException("STALE","输入或选择已改变，请重新预览复制。");
            return new(plan,path,fingerprint,"",expected,index,serial);
        }
        catch(Exception error){Fail("duplicate-preview",error);return null;}
        finally{busy=false;Changed();}
    }
    public bool AcceptImportPreview(EquipmentImportPreview preview)
    {
        if(busy||source==null)return false;
        if(preview.SourcePath!=SourcePath||preview.Revision!=revision||preview.DraftFingerprint!=Draft.Fingerprint||(preview.DuplicateWeaponIndex==null?(preview.CodeInput!=CodePreview.Input||preview.TargetLocation!=ImportDestination):SelectedInventory?.Location!="背包"||SelectedInventory.Kind!="武器"||SelectedInventory.Index!=preview.DuplicateWeaponIndex||SelectedInventory.RawSerialBase64!=preview.SelectedSerial)||preview.Plan.Snapshot.Inspection.SourceSha256!=source.Inspection.SourceSha256)
        {Notify("输入或来源已变化，请重新预览导入。");return false;}
        pendingDuplicate=preview.DuplicateWeaponIndex!=null;prepared=preview.Plan.Snapshot;
        AssignDraft(prepared.Inspection.Character);preparedFingerprint=Draft.Fingerprint;
        Changes=Array.AsReadOnly(EditPreview.Changes(source,prepared).Concat(new[]{new FieldChange((pendingDuplicate?"背包复制 ":preview.TargetLocation+"新增 ")+preview.Plan.Kind,preview.Plan.Before,preview.Plan.After)}).ToArray());
        CommitWorking(prepared,Changes);
        LevelNote=prepared.Inspection.Character.Level!=source.Inspection.Character.Level?"等级改变不会自动增加技能点，也不会调整装备等级。":"";
        Error="";Status="装备操作已加入工作副本，尚未写入文件；可继续编辑或另存。";Changed();return true;
    }
    public void Notify(string message){Status=message;Changed();}
    public void ReportExternalError(Exception e)=>Fail("dialog",e);
    public void Reset()
    {
        if(busy||baseline==null)return;
        CommitWorking(baseline,Array.Empty<FieldChange>(),reset:true);
        Status="工作副本已恢复到最近打开或保存的状态，可撤销此次恢复。";Changed();
    }
    private void AssignDraft(CharacterSummary c)
    { Draft.PropertyChanged-=DraftChanged;Draft=EditDraft.From(c);Draft.PropertyChanged+=DraftChanged; }
    public async Task<bool> OpenAsync(string path,bool discardConfirmed=false)
    {
        if(busy)return false;
        if(HasUnsavedChanges&&!discardConfirmed){Notify("请先确认是否放弃未保存修改。");return false;}
        busy=true;Error="";Status="正在读取并校验存档…";Changed();
        try
        {
            var loaded=await Task.Run(()=>
            {
                var snapshot=backend.Open(path);
                return (Snapshot:snapshot,Inventory:InventoryReader.Read(snapshot,catalog));
            });
            var next=loaded.Snapshot;
            source=next;baseline=next;undo.Clear();redo.Clear();workChanges=Array.Empty<FieldChange>();Inventory=loaded.Inventory;selectedInventory=Inventory.Entries.FirstOrDefault();RefreshInventoryView();SyncLevelInputs();SyncProgressionInputs();SourcePath=Path.GetFullPath(path);AssignDraft(next.Inspection.Character);checkpoint=Draft.Fingerprint;
            prepared=null;Changes=Array.Empty<FieldChange>();LastSavedPath="";LevelNote="";Status="读取成功。修改后先预览，再另存为新文件。";
            return true;
        }
        catch(Exception e){Fail("open",e);return false;}
        finally{busy=false;Changed();}
    }
    public async Task<bool> PreviewAsync()
    {
        if(!CanEdit||source==null)return false;
        busy=true;Error="";Status="正在检查修改…";Changed();
        try
        {
            int expectedRevision=revision;
            var edits=Draft.ChangesFrom(source.Inspection.Character);
            var next=await Task.Run(()=>BasicFieldEditor.Apply(source,edits));
            if(revision!=expectedRevision)throw new SaveReadException("STALE", "输入已改变，请重新预览。");
            AssignDraft(next.Inspection.Character);
            preparedFingerprint=Draft.Fingerprint;
            prepared=next;Changes=EditPreview.Changes(source,next);
            CommitWorking(next,Changes);
            LevelNote=next.Inspection.Character.Level!=baseline!.Inspection.Character.Level?"等级改变不会自动增加技能点，也不会调整装备等级。":"";
            Status=Changes.Count==0?"没有实际修改。":"预览已更新。请核对原值与新值，再选择另存为。";
            return true;
        }
        catch(Exception e){prepared=null;Changes=Array.Empty<FieldChange>();Fail("preview",e);return false;}
        finally{busy=false;Changed();}
    }
    public async Task<bool> SaveAsync(string target, int? newCharacterId=null)
    {
        if(!CanSave||prepared==null)return false;
        busy=true;Error="";Status="正在写入新文件并读回校验…";Changed();
        var next=prepared;
        try
        {
            var saved=await Task.Run(()=>
            {
                var written=newCharacterId is int id?BasicFieldEditor.WithSaveGameId(next,id):next;
                // Prepare the exact verified output as the next source before committing any file.
                var codec=new MiniLzoDecoder();var rebased=new PcSaveReader(codec).Open(new PcSaveWriter(codec).Reencode(written));
                var result=backend.Save(SourcePath,target,written);
                return (Result:result,Snapshot:rebased);
            });
            LastSavedPath=saved.Result.OutputPath;SourcePath=Path.GetFullPath(saved.Result.OutputPath);
            source=baseline=saved.Snapshot;undo.Clear();redo.Clear();workChanges=Array.Empty<FieldChange>();
            checkpoint=EditDraft.From(source.Inspection.Character).Fingerprint;RestoreWorking(source,workChanges);
            Status="另存成功，已切换至新文件，可继续编辑；保存前的撤销历史已清空。";return true;
        }
        catch(Exception e){Fail("save",e);return false;}
        finally{busy=false;Changed();}
    }
    public async Task<bool> SaveOverwriteWithBackupAsync()
    {
        if(!CanSave||prepared==null||string.IsNullOrEmpty(SourcePath))return false;
        busy=true;Error="";Status="正在自动备份原存档并安全覆盖写入…";Changed();
        var next=prepared;
        try
        {
            var saved=await Task.Run(()=>
            {
                var codec=new MiniLzoDecoder();var rebased=new PcSaveReader(codec).Open(new PcSaveWriter(codec).Reencode(next));
                var result=backend.SaveOverwriteWithBackup(SourcePath,next);
                return (Result:result,Snapshot:rebased);
            });
            LastSavedPath=saved.Result.OutputPath;SourcePath=Path.GetFullPath(saved.Result.OutputPath);
            source=baseline=saved.Snapshot;undo.Clear();redo.Clear();workChanges=Array.Empty<FieldChange>();
            checkpoint=EditDraft.From(source.Inspection.Character).Fingerprint;RestoreWorking(source,workChanges);
            Status=$"覆盖保存成功（原档已自动备份为 {Path.GetFileName(saved.Result.BackupPath)}）；保存前的撤销历史已清空。";return true;
        }
        catch(Exception e){Fail("save",e);return false;}
        finally{busy=false;Changed();}
    }
    private void Fail(string operation,Exception e)
    {
        try{log?.Error(operation,e);}catch{ /* Logging must not destroy the edit session. */ }
        Error=e switch
        {
            SaveReadException s=>s.Message,
            EncoderFallbackException=>"角色名包含无效字符，请重新输入。",
            ArgumentException a=>a.Message.Split('\n')[0],
            UnauthorizedAccessException=>"没有文件访问权限，请选择可读写的位置。",
            IOException=>operation=="save"?"另存失败。请检查目录、磁盘空间及目标文件是否已存在。":"无法读取文件，请检查路径和文件状态。",
            _=>"操作未完成。请保留源文件，稍后重试。"
        };
        Status="操作未完成，当前输入已保留。";Changed();
    }
}
