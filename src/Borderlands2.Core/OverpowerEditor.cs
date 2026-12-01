using static Borderlands2.Core.BasicFieldEditor;
namespace Borderlands2.Core;

// OP expansion format follows Gibbed FileFormats/SaveExpansion.cs (zlib upstream).
// Patch the raw packed-item record; do not reserialize the character model.
public static class OverpowerEditor
{
    private static readonly byte[] Signature=new byte[]{7,0,0,0,0,0x39,0x2a,0xff}.Concat(new byte[32]).ToArray();
    public static bool IsExpansion(byte[] serial,int quantity)=>quantity<0&&serial.AsSpan().SequenceEqual(Signature);
    internal static bool IsExpansionRecord(byte[] body)
    {
        var serial=Single(body,1,2);var quantity=Single(body,2,0);int offset=quantity.Value;
        int q=unchecked((int)BasicFieldEditor.Read(body,ref offset,quantity.End));
        return IsExpansion(body[serial.Body..serial.End],q);
    }
    public static (int Unlocked,int Selected) Read(byte[] bytes)
    {
        var entries=Entries(bytes);return(entries.SingleOrDefault(e=>e.Id==4)?.Value??0,entries.SingleOrDefault(e=>e.Id==5)?.Value??0);
    }
    private sealed record Entry(int Id,int Value,Field Outer,byte[] Body,Field Quantity);
    private static List<Entry> Entries(byte[] bytes)
    {
        var result=new List<Entry>();
        foreach(var outer in Fields(bytes).Where(f=>f.Tag==53))
        {
            if(outer.Wire!=2)throw new SaveReadException("OP","物品容器编码异常。");
            byte[] body=bytes[outer.Body..outer.End];var quantity=Single(body,2,0);int offset=quantity.Value;
            int q=unchecked((int)BasicFieldEditor.Read(body,ref offset,quantity.End));if(q>=0)continue;
            long encoded=-(long)q;int id=(int)(encoded&255);if(id is not (4 or 5))continue;
            var serial=Single(body,1,2);
            if(!IsExpansion(body[serial.Body..serial.End],q)||encoded>int.MaxValue||result.Any(e=>e.Id==id))
                throw new SaveReadException("OP","OP 扩展记录重复或格式异常，禁止编辑。");
            result.Add(new(id,(int)(encoded>>8),outer,body,quantity));
        }
        return result;
    }
    internal static byte[] Apply(byte[] bytes,int? unlocked,int? selected)
    {
        var before=Read(bytes);int u=unlocked??before.Unlocked,s=selected??before.Selected;
        if(unlocked is <0 or >10||selected is <0 or >10||s>u)throw new ArgumentException("OP 输入范围为0–10，上次选择不可超过已解锁等级。");
        foreach(var (id,value,requested) in new[]{(4,u,unlocked),(5,s,selected)})
        {
            if(requested==null)continue;var entry=Entries(bytes).SingleOrDefault(e=>e.Id==id);
            if(entry?.Value==value||(entry==null&&value==0))continue;
            int quantity=-(id|(value<<8));byte[] encoded=Signed(quantity);
            if(entry!=null)
                bytes=ReplaceDelimited(bytes,entry.Outer,entry.Body[..entry.Quantity.Value].Concat(encoded).Concat(entry.Body[entry.Quantity.End..]).ToArray());
            else
            {
                byte[] body=new byte[]{10,40}.Concat(Signature).Concat(new byte[]{16}).Concat(encoded).Concat(new byte[]{24,0,32,0}).ToArray();
                bytes=bytes.Concat(Varint((53u<<3)|2)).Concat(Varint((uint)body.Length)).Concat(body).ToArray();
            }
        }
        return bytes;
    }
    private static byte[] Signed(int value)
    {
        ulong n=unchecked((ulong)(long)value);var bytes=new List<byte>();while(n>=128){bytes.Add((byte)((n&127)|128));n>>=7;}bytes.Add((byte)n);return bytes.ToArray();
    }
}
