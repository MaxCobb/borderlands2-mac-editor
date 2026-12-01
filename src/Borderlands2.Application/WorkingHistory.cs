using Borderlands2.Core;
namespace Borderlands2.Application;
public sealed partial class EditSession
{
    private SaveSnapshot? baseline;
    private sealed record WorkingState(SaveSnapshot Snapshot,IReadOnlyList<FieldChange> Changes);
    private readonly List<WorkingState> undo=new(),redo=new();
    private IReadOnlyList<FieldChange> workChanges=Array.Empty<FieldChange>();
    public bool CanUndo=>!busy&&undo.Count>0;
    public bool CanRedo=>!busy&&redo.Count>0;
    public string HistoryNote=>$"撤销 {undo.Count} 步 / 重做 {redo.Count} 步（最多32步，估算128 MiB）；未确认的输入不计入历史。";
    private void CommitWorking(SaveSnapshot snapshot,IReadOnlyList<FieldChange> changes,bool reset=false)
    {
        if(source==null)return;
        if(snapshot.ProtobufSha256!=source.ProtobufSha256)
        {
            undo.Add(new(source,workChanges));redo.Clear();
            while(undo.Count>32||undo.Count>0&&undo.Sum(s=>(long)s.Snapshot.Inspection.FileBytes+s.Snapshot.Inspection.ProtobufBytes+s.Snapshot.Inspection.OuterBytes)>128L*1024*1024)undo.RemoveAt(0);
        }
        var all=reset?Array.Empty<FieldChange>():workChanges.Concat(changes).ToArray();
        RestoreWorking(snapshot,Array.AsReadOnly(all));
    }
    private void RestoreWorking(SaveSnapshot snapshot,IReadOnlyList<FieldChange> changes)
    {
        revision++;source=snapshot;workChanges=changes;
        AssignDraft(snapshot.Inspection.Character);prepared=snapshot;preparedFingerprint=Draft.Fingerprint;Changes=changes;
        var old=selectedInventory;Inventory=InventoryReader.Read(snapshot,catalog);
        selectedInventory=Inventory.Entries.FirstOrDefault(e=>e.Location==old?.Location&&e.Kind==old.Kind&&e.Index==old.Index)??Inventory.Entries.FirstOrDefault();
        RefreshInventoryView();SyncLevelInputs();SyncProgressionInputs();Error="";Changed();
    }
    public void Undo()
    {
        if(!CanUndo||source==null)return;
        redo.Add(new(source,workChanges));var state=undo[^1];undo.RemoveAt(undo.Count-1);RestoreWorking(state.Snapshot,state.Changes);
        Status="已撤销；尚未确认的输入已恢复为工作副本值。";Changed();
    }
    public void Redo()
    {
        if(!CanRedo||source==null)return;
        undo.Add(new(source,workChanges));var state=redo[^1];redo.RemoveAt(redo.Count-1);RestoreWorking(state.Snapshot,state.Changes);
        Status="已重做。";Changed();
    }
}
