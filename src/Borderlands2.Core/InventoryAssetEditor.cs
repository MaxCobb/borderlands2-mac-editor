using static Borderlands2.Core.BasicFieldEditor;
namespace Borderlands2.Core;
public static class InventoryAssetEditor
{
    public static SaveSnapshot Apply(SaveSnapshot source,bool weapon,int index,EquipmentAsset replacement,EquipmentCatalog catalog)
    {
        if(catalog==null||(!replacement.IsNone&&catalog.Resolve(replacement).ResourcePath==null))throw new SaveReadException("ASSET","请选择已识别的资源。");
        var fields=Fields(source.Protobuf).Where(f=>f.Tag==(weapon?54:53)).ToArray();
        if(index<1||index>fields.Length)throw new ArgumentOutOfRangeException(nameof(index));
        var entry=fields[index-1];if(entry.Wire!=2)throw new SaveReadException("EDIT","容器编码不受支持。");
        byte[] message=source.Protobuf[entry.Body..entry.End];var field=Single(message,1,2);byte[] serial=message[field.Body..field.End];
        var info=EquipmentSerialReader.Read(serial,weapon);if(!info.IsDecoded)throw new SaveReadException("ASSET",info.Status);
        message=ReplaceDelimited(message,field,EquipmentCode.WithAsset(serial,replacement));byte[] proto=ReplaceDelimited(source.Protobuf,entry,message);
        return new(source.Inspection with{ProtobufBytes=proto.Length},(byte[])source.Original.Clone(),proto,(byte[])source.Huffman.Clone(),source.UsedBits);
    }
}
