using System.Buffers.Binary;
using Gibbed.Gearbox.Common;
namespace Borderlands2.Core;

/// <summary>Canonical PC BL2 code export (unique ID zero); never changes the original serial.</summary>
public static class EquipmentCode
{
    internal static string FromValidatedPayload(byte[] plain,int usedBits)
    {
        var data=(byte[])plain.Clone();data.AsSpan(1,4).Clear();data[5]=data[6]=255;
        // Match upstream BitWriter: unused high bits in the final byte are zero;
        // subsequent full bytes are FF padding. Never copy unknown tail bits into a code.
        if(usedBits%8!=0)data[usedBits/8]&=(byte)((1<<(usedBits%8))-1);
        data.AsSpan((usedBits+7)/8).Fill(255);
        uint crc=CRC32.Hash(data,0,40);BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(5,2),(ushort)((crc>>16)^(crc&65535)));
        int length=40;while(length>7&&data[length-1]==255)length--;
        return "BL2("+Convert.ToBase64String(data,0,length)+")";
    }
    public static string Export(byte[] serial)
    {
        var info=EquipmentSerialReader.Read(serial);
        if(!info.IsDecoded)throw new SaveReadException("CODE",info.Status);return info.ExportCode;
    }
    public static int UniqueId(byte[] serial)
    {
        Export(serial);return BinaryPrimitives.ReadInt32LittleEndian(serial.AsSpan(1,4));
    }
    public static byte[] WithUniqueId(byte[] serial,int id)
    {
        if(id==0)throw new ArgumentOutOfRangeException(nameof(id),"新增装备编号不能为零。");
        // Export supplies validated canonical plaintext with zero seed and FF padding.
        byte[] canonical=InspectCode(Export(serial));var plain=new byte[40];plain.AsSpan().Fill(255);canonical.CopyTo(plain,0);
        BinaryPrimitives.WriteInt32LittleEndian(plain.AsSpan(1,4),id);plain[5]=plain[6]=255;
        uint crc=CRC32.Hash(plain,0,40);BinaryPrimitives.WriteUInt16BigEndian(plain.AsSpan(5,2),(ushort)((crc>>16)^(crc&65535)));
        int length=40;while(length>7&&plain[length-1]==255)length--;
        var result=plain[..length];uint seed=BinaryPrimitives.ReadUInt32BigEndian(result.AsSpan(1,4));
        var tail=result[5..];int right=(int)((seed%32)%(uint)tail.Length);
        var rotated=tail[right..].Concat(tail[..right]).ToArray();uint xor=unchecked((uint)((int)seed>>5));
        for(int i=0;i<rotated.Length;i++){xor=(uint)(((ulong)xor*0x10A860C1UL)%0xFFFFFFFBUL);rotated[i]^=(byte)xor;}
        rotated.CopyTo(result,5);
        if(Export(result)!=Export(serial))throw new SaveReadException("CODE","新增编号后的装备校验不一致。");
        return result;
    }
    public static byte[] WithLevels(byte[] serial,int grade,int stage)
    {
        if(grade is <0 or >127||stage is <0 or >127)throw new ArgumentOutOfRangeException(nameof(grade),"序列等级字段范围为0–127，游戏可用范围需另行验证。");
        var info=EquipmentSerialReader.Read(serial);if(!info.IsDecoded)throw new SaveReadException("CODE",info.Status);
        if(info.ManufacturerGrade==grade&&info.GameStage==stage)return (byte[])serial.Clone();
        int id=UniqueId(serial);byte[] canonical=InspectCode(Export(serial));var plain=new byte[40];plain.AsSpan().Fill(255);canonical.CopyTo(plain,0);
        int offset=64+(info.IsWeapon==true?13:17)+20+11;
        void Put(int start,int value){for(int i=0;i<7;i++){int bit=start+i;plain[bit/8]=(byte)((plain[bit/8]&~(1<<(bit%8)))|(((value>>i)&1)<<(bit%8)));}}
        Put(offset,grade);Put(offset+7,stage);
        byte[] changed=InspectCode(FromValidatedPayload(plain,info.IsWeapon==true?309:302));
        return id==0?changed:WithUniqueId(changed,id);
    }
    public static byte[] WithAsset(byte[] serial,EquipmentAsset replacement)
    {
        var info=EquipmentSerialReader.Read(serial);if(!info.IsDecoded)throw new SaveReadException("CODE",info.Status);
        int index=info.Assets.ToList().FindIndex(a=>a.Field==replacement.Field);
        if(index<0||replacement.Group!=info.Assets[index].Group)throw new ArgumentException("资源字段与当前装备不匹配。");
        int typeBits=info.IsWeapon==true?13:17;
        int width=index switch {0=>typeBits,1=>20,2=>11,_=>info.IsWeapon==true?17:16};
        int assetBits=index switch {0=>info.IsWeapon==true?6:8,1=>10,2=>7,_=>info.IsWeapon==true?11:10};
        int subBits=width-assetBits;uint raw;
        if(replacement.IsNone){if(index<=2)throw new ArgumentException("类型、平衡定义与制造商不能设为无。");raw=(1u<<width)-1;}
        else
        {
            if(replacement.SetId!=0&&replacement.SetId!=info.SetId||replacement.Asset<0||replacement.Asset>=(1<<assetBits)||replacement.Sublibrary<0||replacement.Sublibrary>=(1<<(subBits-1)))throw new ArgumentException("资源引用超出当前装备可编码范围。");
            raw=(uint)(replacement.Asset|(replacement.Sublibrary<<assetBits)|(replacement.SetId!=0?1<<(width-1):0));
            if(raw==(1u<<width)-1)throw new ArgumentException("资源索引与无部件编码冲突。");
        }
        var old=info.Assets[index];
        if(old.IsNone==replacement.IsNone&&(old.IsNone||(old.SetId==replacement.SetId&&old.Sublibrary==replacement.Sublibrary&&old.Asset==replacement.Asset)))return (byte[])serial.Clone();
        int id=UniqueId(serial);byte[] canonical=InspectCode(Export(serial));var plain=new byte[40];plain.AsSpan().Fill(255);canonical.CopyTo(plain,0);
        int offset=index switch {0=>64,1=>64+typeBits,2=>64+typeBits+20,_=>64+typeBits+20+11+14+(index-3)*width};
        for(int i=0;i<width;i++){int bit=offset+i;plain[bit/8]=(byte)(((uint)plain[bit/8]&~(1u<<(bit%8)))|(((raw>>i)&1)<<(bit%8)));}
        byte[] changed=InspectCode(FromValidatedPayload(plain,info.IsWeapon==true?309:302));
        return id==0?changed:WithUniqueId(changed,id);
    }
    public static byte[] InspectCode(string text)
    {
        if(text==null||text.Length>80)throw new SaveReadException("CODE","装备代码过长或为空。");
        text=text.Trim();
        if(!text.StartsWith("BL2(",StringComparison.Ordinal)||!text.EndsWith(')'))throw new SaveReadException("CODE","装备代码应使用 BL2(...) 格式。");
        byte[] bytes;
        try{bytes=Convert.FromBase64String(text[4..^1]);}
        catch(FormatException e){throw new SaveReadException("CODE","装备代码的 Base64 无效。",e);}
        Export(bytes);return bytes;
    }
}
