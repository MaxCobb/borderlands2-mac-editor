using Borderlands2.Core;
using System.Security.Cryptography;
namespace Borderlands2.Infrastructure;

public sealed record CatalogLoadResult(EquipmentCatalog? Catalog,string Status);
public static class LocalEquipmentCatalog
{
    // Fixed Borderlands2Dumps commit 08c9a885...; external local reference, not bundled.
    public const string ExpectedSha256="aec92f6d3c7fc3930119574ba79e834b790b57dd4935760b08e7f9cfea7373be";
    public static CatalogLoadResult LoadDefault()
    {
        string? env = Environment.GetEnvironmentVariable("BL2_ASSET_CATALOG");
        if (!string.IsNullOrWhiteSpace(env)) return Load(env);
        string bundled = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "Resources", "catalog", "Asset Library Manager.json"));
        if (File.Exists(bundled)) return Load(bundled);
        return Load(null);
    }
    public static CatalogLoadResult Load(string? path)
    {
        if(string.IsNullOrWhiteSpace(path))return new(null,"未加载资源表，仅显示索引。");
        try
        {
            using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
            if(stream.Length>2*1024*1024)throw new SaveReadException("CATALOG","资源表过大。");
            var bytes=new byte[(int)stream.Length];stream.ReadExactly(bytes);
            if(stream.ReadByte()!=-1||!Convert.ToHexString(SHA256.HashData(bytes)).Equals(ExpectedSha256,StringComparison.OrdinalIgnoreCase))
                return new(null,"资源表校验不符，保留索引显示。");
            var catalog=EquipmentCatalog.Load(bytes);
            try
            {
                string directory=Path.GetDirectoryName(Path.GetFullPath(path))!;
                byte[] Names(string file,string expected)
                {
                    using var input=new FileStream(Path.Combine(directory,file),FileMode.Open,FileAccess.Read,FileShare.Read);
                    if(input.Length>2*1024*1024)throw new SaveReadException("NAMES","名称表过大。");
                    var data=new byte[(int)input.Length];input.ReadExactly(data);
                    if(input.ReadByte()!=-1||!Convert.ToHexString(SHA256.HashData(data)).Equals(expected,StringComparison.OrdinalIgnoreCase))
                        throw new SaveReadException("NAMES","名称表校验失败。");
                    return data;
                }
                catalog=catalog.WithPartTypes(
                    Names("Weapon Parts.json","3461e251e2e58ec4d426819bd336adc20e57accee00f4243981d5330a6119c17"),
                    Names("Item Parts.json","6321358f66233eb7d5324d912bb41d9f08983cb76bb27e2cd187615b5b4c3395"));
                var names=EquipmentNames.Load(
                    Names("Weapon Name Parts.json","6f1e6b285c2b193eb46e89cf7c2631d6f49ad8bdd85b48c34ee2e4d3436dc5a1"),
                    Names("Item Name Parts.json","ad573b467dbe2e0a706ed68fa7b628fd153e1d375594a026d0362597803ddc45"),
                    Names("Items.json","2d403748ae04e0936cf6cd1144e2a44a332a865058df250bc4cfbc4f7c9c048d"));
                string? zhPath=Environment.GetEnvironmentVariable("BL2_ZH_NAMES");
                if(string.IsNullOrWhiteSpace(zhPath)||!File.Exists(zhPath))
                    zhPath=Path.Combine(directory,"zh-CN-names.json");
                bool hasZh=false;
                if(File.Exists(zhPath))
                {
                    try{names=names.WithLocalized(File.ReadAllBytes(zhPath));hasZh=true;}
                    catch(Exception e)when(e is IOException or UnauthorizedAccessException or SaveReadException){}
                }
                return new(catalog.WithNames(names),hasZh?"已加载固定资源与中英文名称表。":"已加载固定资源与英文名称表。");
            }
            catch(Exception e)when(e is IOException or UnauthorizedAccessException or SaveReadException)
            {return new(catalog,"资源路径可用；部件分类或名称表不可用，部分候选可能为空。");}
        }
        catch(Exception e)when(e is IOException or UnauthorizedAccessException or SaveReadException or ArgumentException)
        {return new(null,"资源表不可用，保留索引显示。");}
    }
}
