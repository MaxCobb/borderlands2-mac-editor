namespace Borderlands2.Core;

/// <summary>Creates a version-7 serial from explicit references. This does not validate game balance rules.</summary>
public static class EquipmentCreation
{
    public static byte[] Create(bool weapon,int setId,int grade,int stage,EquipmentAsset type,
        EquipmentAsset balance,EquipmentAsset manufacturer,EquipmentCatalog catalog,IEnumerable<EquipmentAsset> parts=null)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        if(setId is <0 or >255||!catalog.ResourceSetIds.Contains(setId))throw new ArgumentException("请选择已加载的资源集。");
        if(grade is <0 or >127||stage is <0 or >127)throw new ArgumentOutOfRangeException(nameof(grade),"编码等级范围为0–127。");
        Validate(type,"类型",weapon?"WeaponTypes":"ItemTypes");Validate(balance,"平衡定义","BalanceDefs");Validate(manufacturer,"制造商","Manufacturers");
        var plain=new byte[40];plain.AsSpan().Fill(255);int position=0;
        void Put(uint value,int count)
        {
            for(int i=0;i<count;i++,position++)plain[position/8]=(byte)(((uint)plain[position/8]&~(1u<<(position%8)))|(((value>>i)&1u)<<(position%8)));
        }
        void Reference(EquipmentAsset asset,int subBits,int assetBits)
        {
            int width=subBits+assetBits;
            if(asset.SetId!=0&&asset.SetId!=setId||asset.Sublibrary<0||asset.Sublibrary>=(1<<(subBits-1))||asset.Asset<0||asset.Asset>=(1<<assetBits))
                throw new ArgumentException("资源引用不能由所选资源集或字段编码。");
            uint raw=(uint)(asset.Asset|(asset.Sublibrary<<assetBits)|(asset.SetId==0?0:1<<(width-1)));
            if(raw==(1u<<width)-1)throw new ArgumentException("资源引用与无部件编码冲突。");
            Put(raw,width);
        }
        Put(7,7);Put(weapon?1u:0u,1);Put(0,32);Put(65535,16);Put((uint)setId,8);
        Reference(type,weapon?7:9,weapon?6:8);Reference(balance,10,10);Reference(manufacturer,4,7);
        Put((uint)grade,7);Put((uint)stage,7);
        int partWidth=weapon?17:16;for(int i=0;i<11;i++)Put((1u<<partWidth)-1,partWidth);
        byte[] serial=EquipmentCode.InspectCode(EquipmentCode.FromValidatedPayload(plain,position));
        var supplied=new HashSet<string>(StringComparer.Ordinal);
        foreach(var part in parts??Array.Empty<EquipmentAsset>())
        {
            if(!supplied.Add(part.Field)||part.Field is "类型" or "平衡定义" or "制造商")throw new ArgumentException("部件字段重复或不是可选部件。");
            if(!part.IsNone&&catalog.Resolve(part).ResourcePath==null)throw new SaveReadException("CREATE","所选部件资源未识别。");
            serial=EquipmentCode.WithAsset(serial,part);
        }
        return serial;
        void Validate(EquipmentAsset asset,string field,string group)
        {
            if(asset==null||asset.IsNone||asset.Field!=field||asset.Group!=group||catalog.Resolve(asset).ResourcePath==null)
                throw new SaveReadException("CREATE","请选择已识别的"+field+"资源。");
        }
    }
}
