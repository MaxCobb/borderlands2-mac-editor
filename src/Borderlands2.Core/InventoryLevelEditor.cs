using static Borderlands2.Core.BasicFieldEditor;
namespace Borderlands2.Core;
public static class InventoryLevelEditor
{
    public static SaveSnapshot Apply(SaveSnapshot source,bool weapon,int index,int grade,int stage)
    {
        var entries=Fields(source.Protobuf).Where(f=>f.Tag==(weapon?54:53)).ToArray();
        if(index<1||index>entries.Length)throw new ArgumentOutOfRangeException(nameof(index));
        var entry=entries[index-1];if(entry.Wire!=2)throw new SaveReadException("EDIT","装备容器编码不受支持。");
        byte[] message=source.Protobuf[entry.Body..entry.End];var field=Single(message,1,2);byte[] serial=message[field.Body..field.End];
        var info=EquipmentSerialReader.Read(serial,weapon);if(!info.IsDecoded)throw new SaveReadException("EDIT",info.Status);
        byte[] changed=EquipmentCode.WithLevels(serial,grade,stage);
        message=ReplaceDelimited(message,field,changed);byte[] proto=ReplaceDelimited(source.Protobuf,entry,message);
        if(proto.Length>PcSaveReader.MaxDecodedBytes)throw new SaveReadException("LIMIT","修改后的数据过大。");
        return new(source.Inspection with{ProtobufBytes=proto.Length},(byte[])source.Original.Clone(),proto,(byte[])source.Huffman.Clone(),source.UsedBits);
    }
}
