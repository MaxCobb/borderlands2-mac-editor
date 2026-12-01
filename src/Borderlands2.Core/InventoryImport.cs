using System.Buffers.Binary;
using System.Security.Cryptography;
using static Borderlands2.Core.BasicFieldEditor;
namespace Borderlands2.Core;

public sealed record InventoryImportPlan(SaveSnapshot Snapshot,string Name,string Kind,int Capacity,int Before,int After,int UniqueId,string NormalizedCode);

/// <summary>Pure-memory single packed entry append; no filesystem access, no existing entry rewriting.</summary>
public static class InventoryImport
{
    public static InventoryImportPlan Prepare(SaveSnapshot source,string code,EquipmentCatalog catalog,Func<int> nextId=null,string targetLocation="背包")
    {
        if(catalog==null)throw new SaveReadException("IMPORT","导入需要可用的固定资源表。");
        var serial=EquipmentCode.InspectCode(code);var info=catalog.Resolve(EquipmentSerialReader.Read(serial));
        if(info.Assets.Take(3).Any(a=>a.IsNone)||info.Assets.Any(a=>!a.IsNone&&a.ResourcePath==null))
            throw new SaveReadException("IMPORT","导入需要可识别的类型、平衡定义、制造商及部件资源。");
        if(info.IsWeapon!=true&&info.EquipmentType is not ("Shield" or "GrenadeMod" or "ClassMod" or "Artifact"))
            throw new SaveReadException("IMPORT","此物品类型尚未开放导入。");
        // All version-7 encoded levels (0–127) and known resource sets are supported.
        // Recognized references do not imply a playable balance/type/part combination.
        return Append(source,serial,info,nextId,targetLocation:targetLocation);
    }
    public static InventoryImportPlan DuplicateWeapon(SaveSnapshot source,int index,EquipmentCatalog catalog=null,Func<int> nextId=null)
    {
        var weapons=Fields(source.Protobuf).Where(f=>f.Tag==54).ToArray();
        if(index<1||index>weapons.Length)throw new ArgumentOutOfRangeException(nameof(index),"请选择有效的背包武器。");
        var field=weapons[index-1];if(field.Wire!=2)throw new SaveReadException("COPY","武器容器编码不受支持。");
        byte[] template=source.Protobuf[field.Body..field.End];var serialField=Single(template,1,2);
        byte[] serial=template[serialField.Body..serialField.End];var info=EquipmentSerialReader.Read(serial,true);
        if(!info.IsDecoded)throw new SaveReadException("COPY",info.Status);
        info=catalog?.Resolve(info)??info;
        return Append(source,serial,info,nextId,template);
    }
    private static InventoryImportPlan Append(SaveSnapshot source,byte[] serial,EquipmentSerialInfo info,Func<int> nextId,byte[] template=null,string targetLocation="背包")
    {
        var fields=Fields(source.Protobuf);
        if(fields.Any(f=>f.Tag is 12 or 14))throw new SaveReadException("IMPORT","旧格式或混合背包尚不支持导入。");
        if(targetLocation is not ("背包" or "仓库"))throw new ArgumentException("目标位置必须为背包或仓库。");
        bool bank=targetLocation=="仓库";ulong size;
        if(bank)
        {
            var capacity=Single(source.Protobuf,56,0);int pos=capacity.Value;size=Read(source.Protobuf,ref pos,capacity.End);
        }
        else
        {
            var capacityField=Single(source.Protobuf,13,2);var capacityData=source.Protobuf[capacityField.Body..capacityField.End];
            var capacityScalar=Single(capacityData,1,0);int pos=capacityScalar.Value;size=Read(capacityData,ref pos,capacityScalar.End);
        }
        if(size is <1 or >1000)throw new SaveReadException("IMPORT",targetLocation+"容量字段超出当前可确认范围。");
        int count=bank?fields.Count(f=>f.Tag==41):fields.Count(f=>f.Tag==54||(f.Tag==53&&(f.Wire!=2||!OverpowerEditor.IsExpansionRecord(source.Protobuf[f.Body..f.End]))));
        if(count>=(int)size)throw new SaveReadException("IMPORT",targetLocation+"保守占用计数已满，不能新增。");
        var used=new HashSet<int>();
        foreach(var f in fields.Where(f=>f.Tag is 41 or 53 or 54))
        {
            if(f.Wire!=2)throw new SaveReadException("IMPORT","装备容器编码不受支持。");
            byte[] message=source.Protobuf[f.Body..f.End];
            if(f.Tag==53&&OverpowerEditor.IsExpansionRecord(message))continue;
            var serialField=Single(message,1,2);
            byte[] existing=message[serialField.Body..serialField.End];
            var existingInfo=EquipmentSerialReader.Read(existing,f.Tag==54?true:f.Tag==53?false:null);
            if(!existingInfo.IsDecoded)throw new SaveReadException("IMPORT","现有装备无法完整校验，已取消新增。");
            int existingId=EquipmentCode.UniqueId(existing);
            // Some legitimate customization entries share an ID. Preserve them;
            // reserve every observed ID and require only the new ID to be distinct.
            used.Add(existingId);
        }
        int id=0;
        for(int i=0;i<64;i++)
        {
            id=nextId?.Invoke()??BinaryPrimitives.ReadInt32LittleEndian(RandomNumberGenerator.GetBytes(4));
            if(id!=0&&!used.Contains(id))break;id=0;
        }
        if(id==0)throw new SaveReadException("IMPORT","无法分配不重复的装备编号。");
        byte[] added=EquipmentCode.WithUniqueId(serial,id);
        // New nested required fields only; do not serialize or normalize the existing model.
        var payload=new List<byte>{10};payload.AddRange(Varint((uint)added.Length));payload.AddRange(added);
        if(!bank)
        {
            if(info.IsWeapon==true)payload.AddRange(new byte[]{16,0,24,1}); // unequipped / standard
            else payload.AddRange(new byte[]{16,1,24,0,32,1}); // quantity 1 / unequipped / standard
        }
        if(template!=null)
        {
            byte[] copy=ReplaceDelimited(template,Single(template,1,2),added);
            copy=Scalar(copy,2,0);copy=Scalar(copy,3,1);
            payload=copy.ToList(); // Preserve all other nested metadata/unknown fields in the copy.
        }
        int tag=bank?41:info.IsWeapon==true?54:53;var appended=new List<byte>();appended.AddRange(Varint((uint)((tag<<3)|2)));
        appended.AddRange(Varint((uint)payload.Count));appended.AddRange(payload);
        byte[] proto=source.Protobuf.Concat(appended).ToArray();
        if(proto.Length>PcSaveReader.MaxDecodedBytes)throw new SaveReadException("LIMIT","新增后的角色数据过大。");
        var snapshot=new SaveSnapshot(source.Inspection with{ProtobufBytes=proto.Length},(byte[])source.Original.Clone(),proto,(byte[])source.Huffman.Clone(),source.UsedBits);
        return new(snapshot,info.DisplayName,info.IsWeapon==true?"武器":"物品",(int)size,count,count+1,id,info.ExportCode);
    }
}
