using System.ComponentModel;
using Borderlands2.Core;

namespace Borderlands2.Application;

/// <summary>Isolated read-only code inspector supporting single and multi-line batch BL2(...) codes.</summary>
public sealed class EquipmentCodePreview(EquipmentCatalog? catalog=null) : INotifyPropertyChanged
{
    private string input="";
    private EquipmentSerialInfo? result;
    private IReadOnlyList<string> validCodes=Array.Empty<string>();
    private string batchDetail="";
    private string batchNormalized="";
    public event PropertyChangedEventHandler? PropertyChanged;
    private void Changed()=>PropertyChanged?.Invoke(this,new(string.Empty));
    public string Input
    {
        get=>input;
        set
        {
            if(input==value)return;
            input=value??"";result=null;validCodes=Array.Empty<string>();batchDetail="";batchNormalized="";FailedCount=0;Error="";Changed();
        }
    }
    public string Error {get;private set;}="";
    public bool HasError=>Error.Length>0;
    public bool CanCheck=>!string.IsNullOrWhiteSpace(input);
    public bool HasResult=>result!=null||validCodes.Count>0;
    public bool IsBatch=>validCodes.Count>1||(validCodes.Count>0&&FailedCount>0);
    public int ValidCount=>validCodes.Count;
    public int FailedCount {get;private set;}
    public IReadOnlyList<string> ValidCodes=>validCodes;
    public string Name=>result?.DisplayName??(validCodes.Count>0?$"批量代码（{validCodes.Count} 件有效）":"");
    public string Detail=>result!=null?result.Description:batchDetail;
    public string NormalizedCode=>result!=null?result.ExportCode:batchNormalized;
    public string Kind=>result!=null
        ?(result.IsWeapon switch {true=>"武器",false=>"物品",_=>""})
        :(validCodes.Count>0?$"批量共 {validCodes.Count} 件通过{(FailedCount>0?$"，{FailedCount} 件失败":"")}":"");
    public string Notice=>"支持单条或多行批量粘贴 BL2(...) 装备代码；检查本身不写入，需预览导入并确认后另存。校验通过不代表部件搭配或 DLC 在游戏中可用。";

    public static IReadOnlyList<string> SplitCodes(string raw)
    {
        if(string.IsNullOrWhiteSpace(raw))return Array.Empty<string>();
        var lines=raw.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries)
            .Select(l=>l.Trim()).Where(l=>l.Length>0).ToArray();
        return lines;
    }

    public bool Check()
    {
        result=null;validCodes=Array.Empty<string>();batchDetail="";batchNormalized="";FailedCount=0;Error="";
        try
        {
            var lines=SplitCodes(input);
            if(lines.Count<=1)
            {
                byte[] bytes=EquipmentCode.InspectCode(input);
                var info=EquipmentSerialReader.Read(bytes);
                result=catalog?.Resolve(info)??info;
                validCodes=new[]{input.Trim()};
                return true;
            }

            var ok=new List<string>();
            var details=new List<string>();
            var norms=new List<string>();
            int failed=0;
            for(int i=0;i<lines.Count;i++)
            {
                string line=lines[i];
                try
                {
                    byte[] bytes=EquipmentCode.InspectCode(line);
                    var info=EquipmentSerialReader.Read(bytes);
                    info=catalog?.Resolve(info)??info;
                    ok.Add(line);
                    string kind=info.IsWeapon==true?"武器":"物品";
                    details.Add($"#{i+1} [通过] {info.DisplayName}（{kind} · Lv.{info.ManufacturerGrade}）");
                    if(!string.IsNullOrEmpty(info.ExportCode))norms.Add(info.ExportCode);
                }
                catch(SaveReadException ex)
                {
                    failed++;
                    details.Add($"#{i+1} [失败] {ex.Message}");
                }
            }
            validCodes=ok.AsReadOnly();
            FailedCount=failed;
            batchDetail=string.Join("\n",details);
            batchNormalized=string.Join("\n",norms);
            if(ok.Count==0)
            {
                Error=$"全部 {lines.Count} 条代码均未通过校验：\n"+batchDetail;
                return false;
            }
            if(failed>0)Error=$"共 {lines.Count} 条代码：{ok.Count} 条通过，{failed} 条失败（批量导入将跳过失败项）。";
            return true;
        }
        catch(SaveReadException error){Error=error.Message;return false;}
        finally{Changed();}
    }
    public void Clear(){input="";result=null;validCodes=Array.Empty<string>();batchDetail="";batchNormalized="";FailedCount=0;Error="";Changed();}
}
