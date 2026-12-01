using System.Security.Cryptography;
using System.Buffers.Binary;
using static Borderlands2.Core.BasicFieldEditor;
namespace Borderlands2.Core;

/// <summary>Packed inventory wire operations. Physical indices are snapshot-relative; callers must bind confirmations to a snapshot revision.</summary>
public static class InventoryManagement
{
    private sealed record Record(int Tag,int Index,int Start,Field Outer,byte[] Body,byte[] Serial,EquipmentSerialInfo Info);
    private static SaveReadException Error(string text)=>new("INVENTORY",text);
    private static void Supported(SaveSnapshot source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if(Fields(source.Protobuf).Any(f=>f.Tag is 12 or 14))throw Error("旧格式或混合背包暂不支持管理操作。");
    }
    private static List<Record> Records(SaveSnapshot source)
    {
        Supported(source);var result=new List<Record>();var indices=new Dictionary<int,int>();int start=0;
        foreach(var f in Fields(source.Protobuf))
        {
            int at=start;start=f.End;if(f.Tag is not (41 or 53 or 54))continue;
            if(f.Wire!=2)throw Error("装备容器编码不受支持。");
            int index=indices.GetValueOrDefault(f.Tag)+1;indices[f.Tag]=index;
            byte[] body=source.Protobuf[f.Body..f.End];var serialField=Single(body,1,2);byte[] serial=body[serialField.Body..serialField.End];
            if(f.Tag==53&&OverpowerEditor.IsExpansionRecord(body))continue;
            var info=EquipmentSerialReader.Read(serial,f.Tag==54?true:f.Tag==53?false:null);
            result.Add(new(f.Tag,index,at,f,body,serial,info));
        }
        return result;
    }
    private static Record Selected(SaveSnapshot source,InventoryEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        int tag=entry.Location switch{"仓库"=>41,"背包"=>entry.Kind switch{"武器"=>54,"物品"=>53,_=>throw Error("未知背包类型。")},_=>throw Error("未知装备位置。")};
        var record=Records(source).SingleOrDefault(r=>r.Tag==tag&&r.Index==entry.Index);
        if(record==null||Convert.ToBase64String(record.Serial)!=entry.RawSerialBase64)throw Error("所选装备已改变，请重新选择。");
        Valid(record);return record;
    }
    private static void Valid(Record record)
    {if(!record.Info.IsDecoded)throw Error("装备无法完整解码，已取消操作。");}
    private static int Number(byte[] body,int tag)
    {
        var f=Single(body,tag,0);int offset=f.Value;ulong value=Read(body,ref offset,f.End);
        if(value>int.MaxValue)throw Error("装备元数据字段超出支持范围。");return (int)value;
    }
    private static SaveSnapshot Build(SaveSnapshot source,byte[] bytes)
    {
        if(bytes.Length>PcSaveReader.MaxDecodedBytes)throw Error("修改后的存档超过大小上限。");
        return new(source.Inspection with{ProtobufBytes=bytes.Length},(byte[])source.Original.Clone(),bytes,(byte[])source.Huffman.Clone(),source.UsedBits);
    }
    private static byte[] Remove(byte[] bytes,Record record)=>bytes[..record.Start].Concat(bytes[record.Outer.End..]).ToArray();
    private static byte[] Append(byte[] bytes,int tag,byte[] body)=>bytes.Concat(Varint((uint)((tag<<3)|2))).Concat(Varint((uint)body.Length)).Concat(body).ToArray();
    private static byte[] SerialBody(byte[] serial)=>new byte[]{10}.Concat(Varint((uint)serial.Length)).Concat(serial).ToArray();
    private static byte[] NewBody(byte[] serial,bool weapon)=>SerialBody(serial).Concat(weapon?new byte[]{16,0,24,1}:new byte[]{16,1,24,0,32,1}).ToArray();
    private static void Room(SaveSnapshot source,string location)
    {
        var records=Records(source);int max,count;
        if(location=="仓库")
        {max=Number(source.Protobuf,56);count=records.Count(r=>r.Tag==41);}
        else if(location=="背包")
        {var f=Single(source.Protobuf,13,2);max=Number(source.Protobuf[f.Body..f.End],1);count=records.Count(r=>r.Tag is 53 or 54);}
        else throw Error("目标位置必须是背包或仓库。");
        if(max is <1 or >1000)throw Error("目标容量缺失或超出当前支持范围。");
        if(count>=max)throw Error(location+"容量已满，已取消新增（背包按含已装备条目保守计数）。");
    }
    private static int NewId(SaveSnapshot source,Func<int> nextId)
    {
        var used=new HashSet<int>();foreach(var record in Records(source)){Valid(record);used.Add(EquipmentCode.UniqueId(record.Serial));}
        for(int i=0;i<64;i++)
        {int id=nextId?.Invoke()??BinaryPrimitives.ReadInt32LittleEndian(RandomNumberGenerator.GetBytes(4));if(id!=0&&!used.Contains(id))return id;}
        throw Error("无法分配不重复的装备编号。");
    }
    public static SaveSnapshot Delete(SaveSnapshot source,InventoryEntry entry)
    {var record=Selected(source,entry);return Build(source,Remove(source.Protobuf,record));}

    public static SaveSnapshot Duplicate(SaveSnapshot source,InventoryEntry entry,Func<int> nextId=null)
    {
        var record=Selected(source,entry);Room(source,entry.Location);int id=NewId(source,nextId);
        byte[] serial=EquipmentCode.WithUniqueId(record.Serial,id);var field=Single(record.Body,1,2);byte[] body=ReplaceDelimited(record.Body,field,serial);
        if(record.Tag==54){body=Scalar(body,2,0);body=Scalar(body,3,1);}
        else if(record.Tag==53)
        {
            // Duplicating an existing stack preserves its quantity, other metadata and unknown fields.
            if(Number(body,2)<1)throw Error("物品数量异常，不能复制。");
            body=Scalar(body,3,0);body=Scalar(body,4,1);
        }
        return Build(source,Append(source.Protobuf,record.Tag,body));
    }

    public static SaveSnapshot Move(SaveSnapshot source,InventoryEntry entry,string targetLocation)
    {
        var record=Selected(source,entry);
        if(targetLocation==entry.Location)throw Error("装备已在目标位置。");Room(source,targetLocation);
        // Different container schemas cannot safely carry arbitrary unknown child fields.
        int[] known=record.Tag==41?new[]{1}:record.Tag==54?new[]{1,2,3}:new[]{1,2,3,4};
        var children=Fields(record.Body);
        if(children.Any(f=>!known.Contains(f.Tag))||children.GroupBy(f=>f.Tag).Any(g=>g.Count()!=1))
            throw Error("此条目含无法安全跨容器保留的额外嵌套数据，为防丢失已取消移动。");
        if(record.Tag==53&&Number(record.Body,2) is int qty&&qty!=1)
            throw Error($"堆叠物品数量为 {qty}（不为 1），存入仓库会丢失数量，已取消移动。请先在「数量、标记与装备状态」中将数量改为 1 后再试。");
        if(record.Tag==54&&(Number(record.Body,2)>4||Number(record.Body,3)>2))throw Error("此武器包含未知快捷槽或标记，已取消跨容器移动。");
        if(record.Tag==53&&(Number(record.Body,3)>1||Number(record.Body,4)>2))throw Error("此物品包含未知装备状态或标记，已取消跨容器移动。");
        int id=EquipmentCode.UniqueId(record.Serial);
        foreach(var other in Records(source).Where(r=>r.Tag!=record.Tag||r.Index!=record.Index))
        {Valid(other);if(EquipmentCode.UniqueId(other.Serial)==id)throw Error("此装备编号与其他条目重复，已取消移动（可先复制一份生成独立编号，再移动副本）。");}
        bool weapon=record.Info.IsWeapon==true;int targetTag=targetLocation=="仓库"?41:weapon?54:53;
        byte[] body=targetTag==41?SerialBody(record.Serial):NewBody(record.Serial,weapon);
        return Build(source,Append(Remove(source.Protobuf,record),targetTag,body));
    }

    public static SaveSnapshot SetMetadata(SaveSnapshot source,InventoryEntry entry,int? quantity=null,int? mark=null,bool? equipped=null,int? weaponSlot=null,EquipmentCatalog catalog=null)
    {
        var record=Selected(source,entry);if(record.Tag==41)throw Error("仓库条目不包含背包状态或数量。");
        if(mark is <0 or >2)throw new ArgumentOutOfRangeException(nameof(mark),"标记范围为0垃圾、1普通、2收藏。");
        byte[] body=record.Body;
        if(record.Tag==54)
        {
            if(quantity!=null||equipped!=null)throw Error("武器请使用快捷槽，不能修改物品数量或装备开关。");
            if(weaponSlot is <0 or >4)throw new ArgumentOutOfRangeException(nameof(weaponSlot));
            if(weaponSlot is >0)
            {
                var f=Single(source.Protobuf,13,2);int ready=Number(source.Protobuf[f.Body..f.End],2);
                if(ready is <0 or >4||weaponSlot>ready)throw Error("该武器快捷槽尚未解锁。");
                foreach(var other in Records(source).Where(r=>r.Tag==54&&r.Index!=record.Index))
                    if(Number(other.Body,2)==weaponSlot)throw Error("此快捷槽已被其他武器占用，请先卸下。");
            }
            if(weaponSlot is int slot)body=Scalar(body,2,slot);
            if(mark is int m)body=Scalar(body,3,m);
        }
        else
        {
            if(weaponSlot!=null)throw Error("物品不使用武器快捷槽。");
            if(quantity is <1)throw new ArgumentOutOfRangeException(nameof(quantity),"物品数量必须为正整数。");
            if(equipped==true)
            {
                string type=catalog?.Resolve(record.Info).EquipmentType;
                if(type is not ("Shield" or "GrenadeMod" or "ClassMod" or "Artifact"))throw Error("只有已识别的护盾、手雷、职业模组或遗物可设为装备。");
                foreach(var other in Records(source).Where(r=>r.Tag==53&&r.Index!=record.Index&&Number(r.Body,3)!=0))
                {
                    Valid(other);string otherType=catalog.Resolve(other.Info).EquipmentType;
                    if(string.IsNullOrEmpty(otherType)||otherType==type)throw Error("同类装备槽已占用或无法识别，请先卸下原物品。");
                }
            }
            if(quantity is int q)body=Scalar(body,2,q);
            if(equipped is bool e)body=Scalar(body,3,e?1:0);
            if(mark is int m)body=Scalar(body,4,m);
        }
        return Build(source,ReplaceDelimited(source.Protobuf,record.Outer,body));
    }

    public static SaveSnapshot SetLevels(SaveSnapshot source,InventoryEntry entry,int grade,int stage)
    {
        var record=Selected(source,entry);byte[] serial=EquipmentCode.WithLevels(record.Serial,grade,stage);
        return Build(source,ReplaceDelimited(source.Protobuf,record.Outer,ReplaceDelimited(record.Body,Single(record.Body,1,2),serial)));
    }
    public static SaveSnapshot SetAsset(SaveSnapshot source,InventoryEntry entry,EquipmentAsset replacement,EquipmentCatalog catalog)
    {
        var record=Selected(source,entry);
        if(catalog==null||(!replacement.IsNone&&catalog.Resolve(replacement).ResourcePath==null))throw Error("请选择已识别的资源。");
        byte[] serial=EquipmentCode.WithAsset(record.Serial,replacement);
        return Build(source,ReplaceDelimited(source.Protobuf,record.Outer,ReplaceDelimited(record.Body,Single(record.Body,1,2),serial)));
    }
    public static SaveSnapshot SyncLevels(SaveSnapshot source,string location,bool equippedOnly,int grade,int stage)
    {
        if(grade is <0 or >127||stage is <0 or >127)throw new ArgumentOutOfRangeException(nameof(grade));
        if(location is not ("背包" or "仓库")||location=="仓库"&&equippedOnly)throw Error("请选择背包全部、已装备或仓库全部。");
        var records=Records(source).Where(r=>location=="仓库"?r.Tag==41:r.Tag is 53 or 54).ToArray();
        byte[] bytes=source.Protobuf;
        foreach(var record in records.Reverse())
        {
            Valid(record);
            if(equippedOnly&&Number(record.Body,record.Tag==54?2:3)==0)continue;
            if(record.Info.ManufacturerGrade+record.Info.GameStage<2)continue;
            byte[] serial=EquipmentCode.WithLevels(record.Serial,grade,stage);
            bytes=ReplaceDelimited(bytes,record.Outer,ReplaceDelimited(record.Body,Single(record.Body,1,2),serial));
        }
        return Build(source,bytes);
    }
}
