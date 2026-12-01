using Borderlands2.Core;
namespace Borderlands2.Application;
public sealed partial class EditSession
{
    private int creationKindIndex,creationSetId,creationFieldIndex;
    private string creationLevel="1",creationFilter="",creationCode="";
    private readonly Dictionary<string,EquipmentAsset> creationAssets=new();
    private EquipmentAsset? creationChoice;
    private IReadOnlyList<EquipmentAsset> creationOptions=Array.Empty<EquipmentAsset>();
    public int ImportDestinationIndex{get=>importDestinationIndex;set{if(value is <0 or >1||value==importDestinationIndex)return;importDestinationIndex=value;revision++;Changed();}}
    private int importDestinationIndex;
    public string ImportDestination=>importDestinationIndex==1?"仓库":"背包";
    public IReadOnlyList<int> CreationSetIds=>catalog?.ResourceSetIds??Array.Empty<int>();
    public int CreationKindIndex{get=>creationKindIndex;set{if(value is <0 or >1||value==creationKindIndex)return;creationKindIndex=value;ResetCreation();}}
    public int CreationSetId{get=>creationSetId;set{if(value==creationSetId)return;creationSetId=value;ResetCreation();}}
    public int CreationFieldIndex{get=>creationFieldIndex;set{if(value is <0 or >13||value==creationFieldIndex)return;creationFieldIndex=value;creationFilter="";creationChoice=null;RefreshCreationChoices();Changed();}}
    public string CreationLevel{get=>creationLevel;set{if(value==creationLevel)return;creationLevel=value;InvalidateCreationCode();Changed();}}
    public string CreationFilter{get=>creationFilter;set{if(value==creationFilter)return;creationFilter=value??"";creationChoice=null;RefreshCreationChoices();Changed();}}
    public EquipmentAsset? CreationChoice{get=>creationChoice;set{if(value==creationChoice)return;creationChoice=value;Changed();}}
    public IReadOnlyList<EquipmentAsset> CreationChoices=>creationOptions;
    public string CreationCode=>creationCode;
    public bool CanCreateEquipment=>CanEdit&&catalog!=null;
    public bool CanChooseCreationAsset=>CanCreateEquipment&&creationChoice!=null;
    public IReadOnlyList<string> CreationFields=>creationKindIndex==0
        ?new[]{"类型","平衡定义","制造商","枪身","握把","枪管","瞄具","枪托","元素","附件 1","附件 2","材质","前缀","名称后缀"}
        :new[]{"类型","平衡定义","制造商","Alpha 部件","Beta 部件","Gamma 部件","Delta 部件","Epsilon 部件","Zeta 部件","Eta 部件","Theta 部件","材质","前缀","名称后缀"};
    public string CreationCurrent=>creationAssets.TryGetValue(CreationFields[creationFieldIndex],out var asset)?"当前："+asset.FriendlyChoiceLabel:"当前：未选择（基础三项必选，其他默认无）";
    public string CreationSummary=>string.Join("\n",CreationFields.Select(f=>f+"："+(creationAssets.TryGetValue(f,out var a)?a.FriendlyChoiceLabel:"未选择")));
    private string CreationGroup=>creationFieldIndex switch{0=>creationKindIndex==0?"WeaponTypes":"ItemTypes",1=>"BalanceDefs",2=>"Manufacturers",_=>creationKindIndex==0?"WeaponParts":"ItemParts"};
    private void InvalidateCreationCode()
    {
        if(creationCode.Length>0&&CodePreview.Input==creationCode)CodePreview.Clear();
        creationCode="";revision++;
    }
    private void ResetCreation(){InvalidateCreationCode();creationAssets.Clear();creationChoice=null;creationFilter="";RefreshCreationChoices();Changed();}
    private void RefreshCreationChoices()
    {
        if(catalog==null){creationOptions=Array.Empty<EquipmentAsset>();return;}
        var field=new EquipmentAsset(CreationFields[creationFieldIndex],CreationGroup,creationSetId,0,0,false);
        var context=new EquipmentSerialInfo(true,"",creationKindIndex==0,7,creationSetId,1,1,creationAssets.Values.ToArray());
        var options=creationFieldIndex<3?catalog.RawChoices(field.Field,field.Group,creationSetId):catalog.Choices(field,creationSetId,context);
        creationOptions=options.Where(a=>a.IsNone||a.ChoiceLabel.Contains(creationFilter,StringComparison.OrdinalIgnoreCase)||a.FriendlyChoiceLabel.Contains(creationFilter,StringComparison.OrdinalIgnoreCase)).Take(200).ToArray();
    }
    public void ChooseCreationAsset()
    {
        if(creationChoice==null)return;creationAssets[creationChoice.Field]=creationChoice;InvalidateCreationCode();Changed();
    }
    public void InitializeCreation(){RefreshCreationChoices();Changed();}
    public void GenerateCreationCode()
    {
        if(!CanCreateEquipment)return;
        try
        {
            if(!int.TryParse(creationLevel,out int level)||level is <0 or >127)throw new ArgumentException("装备等级请输入0–127整数。");
            EquipmentAsset Required(string f)=>creationAssets.GetValueOrDefault(f)??throw new ArgumentException("请先选择"+f+"。");
            byte[] serial=EquipmentCreation.Create(creationKindIndex==0,creationSetId,level,level,Required("类型"),Required("平衡定义"),Required("制造商"),catalog!,creationAssets.Values.Where(a=>a.Field is not ("类型" or "平衡定义" or "制造商")));
            creationCode=EquipmentCode.Export(serial);CodePreview.Input=creationCode;CodePreview.Check();
            Status="已生成装备代码草稿。请核对部件，再预览导入选定位置；尚未加入存档。";Error="";Changed();
        }
        catch(Exception e){Fail("equipment-create",e);}
    }
}
