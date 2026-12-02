// Modified, bounded read-only implementation based on Gibbed 1.0.46 PackedDataHelper,
// PackedWeapon/PackedItem and AssetLibraryManagerHelpers.
// Copyright (c) 2019 Rick (rick 'at' gibbed 'dot' us).
// Original zlib license and attribution retained in Upstream/LICENSE.txt.
using System.Buffers.Binary;
using Gibbed.Gearbox.Common;

namespace Borderlands2.Core;

public sealed record EquipmentAsset(string Field, string Group, int SetId, int Sublibrary, int Asset, bool IsNone)
{
    public string ShortChoiceLabel=>IsNone?"无":ResourcePath?.Split('.').LastOrDefault()??Resolution;
    public string LocalizedName {get;init;}
    public string FriendlyChoiceLabel
    {
        get
        {
            string label=EquipmentLabels.FriendlyAssetLabel(Field,Group,ResourcePath,IsNone,Resolution);
            return !IsNone&&!string.IsNullOrWhiteSpace(LocalizedName)?$"{LocalizedName} · {label}":label;
        }
    }
    public string ChoiceLabel=>IsNone?"无":ResourcePath??Resolution;
    public string ResourcePath {get;init;}
    public string Resolution {get;init;}="未加载资源表";
    public string Description => IsNone ? $"{Field}：无" : $"{Field}：{(string.IsNullOrWhiteSpace(LocalizedName)?"":LocalizedName+" · ")}{ResourcePath??Resolution}\n  [资源集 {SetId} / 子库 {Sublibrary} / 索引 {Asset}]";
}
public sealed record EquipmentSerialInfo(bool IsDecoded, string Status, bool? IsWeapon, int? Version,
    int? SetId, int? ManufacturerGrade, int? GameStage, IReadOnlyList<EquipmentAsset> Assets)
{
    public string DisplayName {get;init;}="名称未解析";
    public string NameStatus {get;init;}="未加载名称表。";
    public string ExportCode {get;init;}="";
    public string EquipmentType {get;init;}="";
    public string Description => !IsDecoded ? Status :
        $"{DisplayName}\n{NameStatus}\n序列校验通过 · {(IsWeapon==true?"武器":"物品")} · 版本 {Version}\n装备等级字段：{ManufacturerGrade} · 游戏阶段字段：{GameStage}\n"
        +string.Join("\n",Assets.Select(a=>a.Description));
}

/// <summary>Version 7 PC serial decoding; indices only, no game resource or name table is bundled.</summary>
public static class EquipmentSerialReader
{
    public static EquipmentSerialInfo Read(byte[] serial, bool? expectedWeapon=null)
    {
        EquipmentSerialInfo Failed(string message)=>new(false,message,null,null,null,null,null,Array.Empty<EquipmentAsset>());
        if(serial==null||serial.Length is <7 or >40)return Failed("序列长度不受支持（需为 7–40 字节）。");
        var bytes=(byte[])serial.Clone();uint seed=BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(1,4));
        if(seed!=0)
        {
            int length=bytes.Length-5;var temp=bytes[5..];uint xor=unchecked((uint)((int)seed>>5));
            for(int i=0;i<length;i++)
            {
                xor=(uint)(((ulong)xor*0x10A860C1UL)%0xFFFFFFFBUL);temp[i]^=(byte)xor;
            }
            int right=(int)((seed%32)%(uint)length),left=length-right;
            temp.AsSpan(left,right).CopyTo(bytes.AsSpan(5));temp.AsSpan(0,left).CopyTo(bytes.AsSpan(5+right));
        }
        ushort stored=BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(5,2));bytes[5]=bytes[6]=0xFF;
        int originalLength=bytes.Length;Array.Resize(ref bytes,40);bytes.AsSpan(originalLength).Fill(0xFF);
        uint crc=CRC32.Hash(bytes,0,bytes.Length);
        if(stored!=(ushort)((crc>>16)^(crc&0xFFFF)))return Failed("装备序列校验失败，未显示解码字段。");
        int position=0;
        uint Read(int count)
        {
            if(position+count>320)throw new InvalidOperationException("Serial layout exceeds buffer.");
            uint value=0;for(int i=0;i<count;i++,position++)value|=(uint)((bytes[position/8]>>(position%8))&1)<<i;
            return value;
        }
        int version=(int)Read(7);bool weapon=Read(1)!=0;
        if(version!=7)return Failed($"暂不支持装备序列版本 {version}（当前支持 7）。");
        if(expectedWeapon.HasValue&&expectedWeapon!=weapon)return Failed("序列类型与背包容器不一致，未显示解码字段。");
        Read(32);Read(16);int set=(int)Read(8);var assets=new List<EquipmentAsset>();
        void Asset(string label,string group,int subBits,int assetBits)
        {
            uint raw=Read(subBits+assetBits);bool none=raw==((1u<<(subBits+assetBits))-1);
            int asset=(int)(raw&((1u<<assetBits)-1));int sub=(int)((raw>>assetBits)&((1u<<(subBits-1))-1));
            bool useSet=(raw&(1u<<(subBits+assetBits-1)))!=0;
            assets.Add(new(label,group,none?-1:useSet?set:0,none?-1:sub,none?-1:asset,none));
        }
        if(weapon)Asset("类型","WeaponTypes",7,6);else Asset("类型","ItemTypes",9,8);
        Asset("平衡定义","BalanceDefs",10,10);Asset("制造商","Manufacturers",4,7);
        int grade=(int)Read(7),stage=(int)Read(7);
        string[] names=weapon?["枪身","握把","枪管","瞄具","枪托","元素","附件 1","附件 2","材质","前缀","名称后缀"]
            :["Alpha 部件","Beta 部件","Gamma 部件","Delta 部件","Epsilon 部件","Zeta 部件","Eta 部件","Theta 部件","材质","前缀","名称后缀"];
        foreach(string name in names)Asset(name,weapon?"WeaponParts":"ItemParts",6,weapon?11:10);
        return new(true,"序列校验通过",weapon,version,set,grade,stage,assets.AsReadOnly()){ExportCode=EquipmentCode.FromValidatedPayload(bytes,position)};
    }
}
