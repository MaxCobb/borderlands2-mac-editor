namespace Borderlands2.Application;
public sealed partial class EditSession
{
    // This is an explicit conversion profile, not automatic game-version detection.
    private int equipmentOpProfileIndex;
    private string equipmentOp="";
    private bool invalidEquipmentOp;
    public int EquipmentOpProfileIndex
    {
        get=>equipmentOpProfileIndex;
        set{if(value is <0 or >1||value==equipmentOpProfileIndex)return;equipmentOpProfileIndex=value;SyncEquipmentOp();InvalidateLevel();}
    }
    private int EquipmentOpBase=>equipmentOpProfileIndex==0?80:72;
    private int EquipmentOpMax=>equipmentOpProfileIndex==0?10:8;
    public bool CanEditWeaponOp=>CanEditEquipmentLevel&&SelectedInventory?.Equipment.IsWeapon==true;
    public string EquipmentOp
    {
        get=>equipmentOp;
        set
        {
            if(equipmentOp==value)return;equipmentOp=value??"";
            invalidEquipmentOp=!int.TryParse(equipmentOp,out int op)||op<0||op>EquipmentOpMax;
            if(!invalidEquipmentOp&&CanEditWeaponOp)
            {
                // OP conversion always sets both encoded levels; the advanced unlink is reset.
                equipmentGrade=equipmentStage=(EquipmentOpBase+op).ToString();linkEquipmentLevels=true;
            }
            InvalidateLevel();
        }
    }
    public string EquipmentOpNote=>invalidEquipmentOp?$"请输入 0–{EquipmentOpMax} 的整数。":
        $"手动选择换算规则：{EquipmentOpBase} + OP（0–{EquipmentOpMax}）。输入 OP 会同步两项等级；OP0 对应 {EquipmentOpBase} 级。低于上限时留空，切换规则不会改写等级。";
    private void SyncEquipmentOp()
    {
        invalidEquipmentOp=false;
        equipmentOp=SelectedInventory?.Equipment.IsWeapon==true&&int.TryParse(equipmentGrade,out int grade)
            &&grade>=EquipmentOpBase&&grade<=EquipmentOpBase+EquipmentOpMax?(grade-EquipmentOpBase).ToString():"";
    }
}
