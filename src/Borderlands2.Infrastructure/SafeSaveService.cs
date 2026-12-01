using Borderlands2.Core;
using System.Security.Cryptography;

namespace Borderlands2.Infrastructure;

public interface ISaveFileSystem
{
    byte[] Read(string path);
    Stream CreateNew(string path);
    void MoveNew(string source, string destination);
    void MoveOverwrite(string source, string destination) => File.Move(source, destination, overwrite: true);
    void Delete(string path);
}

public class PhysicalSaveFileSystem : ISaveFileSystem
{
    public virtual byte[] Read(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (file.Length > PcSaveReader.MaxFileBytes) throw new SaveReadException("LIMIT", "文件超过安全上限。");
        var data = new byte[(int)file.Length]; file.ReadExactly(data);
        if (file.ReadByte() != -1) throw new SaveReadException("CHANGED", "读取过程中源文件发生变化。");
        return data;
    }
    public virtual Stream CreateNew(string path)
    {
        var options = new FileStreamOptions
        {
            Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None,
            Options = FileOptions.WriteThrough
        };
        if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        return new FileStream(path, options);
    }
    public virtual void MoveNew(string source, string destination) => File.Move(source, destination, overwrite: false);
    public virtual void MoveOverwrite(string source, string destination) => File.Move(source, destination, overwrite: true);
    public virtual void Delete(string path) => File.Delete(path);
}

public sealed record SaveAsResult(string OutputPath, string FileSha256, string ProtobufSha256);
public sealed record OverwriteBackupResult(string OutputPath, string BackupPath, string FileSha256, string ProtobufSha256);

/// <summary>Verified save-as, optionally using an edited snapshot bound to the source hash.</summary>
public sealed class SafeSaveService(IBlockCodec codec, ISaveFileSystem? fileSystem = null)
{
    public SaveAsResult SaveAs(string sourcePath, string destinationPath, SaveSnapshot? edited = null)
    {
        var fs = fileSystem ?? new PhysicalSaveFileSystem();
        string source = Path.GetFullPath(sourcePath), destination = Path.GetFullPath(destinationPath);
        if (source == destination || File.Exists(destination) || Directory.Exists(destination))
            throw new SaveReadException("DESTINATION", "目标不能是源文件或任何已存在的文件，请选择新名称。");
        var reader = new PcSaveReader(codec);
        var original = reader.Open(fs.Read(source));
        if (edited != null && edited.Inspection.SourceSha256 != original.Inspection.SourceSha256)
            throw new SaveReadException("CHANGED", "编辑快照与当前源文件不匹配，已取消另存。");
        var snapshot = edited ?? original;
        byte[] encoded = new PcSaveWriter(codec).Reencode(snapshot);
        string temp = Path.Combine(Path.GetDirectoryName(destination)!, ".bl2-" + Guid.NewGuid().ToString("N") + ".tmp");
        bool owned = false;
        try
        {
            using (Stream stream = fs.CreateNew(temp))
            {
                owned = true;
                stream.Write(encoded);
                if (stream is FileStream file) file.Flush(flushToDisk: true); else stream.Flush();
            }
            byte[] persisted = fs.Read(temp);
            if (!persisted.AsSpan().SequenceEqual(encoded))
                throw new SaveReadException("VERIFY", "临时文件写入校验失败，未生成目标文件。");
            PcSaveWriter.Verify(snapshot, reader.Open(persisted));
            if (Convert.ToHexString(SHA256.HashData(fs.Read(source))).ToLowerInvariant() != snapshot.Inspection.SourceSha256)
                throw new SaveReadException("CHANGED", "源文件已变化，已取消另存。");
            // Same-directory commit; overwrite:false also rejects targets created during verification.
            fs.MoveNew(temp, destination);
            owned = false;
            return new(destination, Convert.ToHexString(SHA256.HashData(encoded)).ToLowerInvariant(), snapshot.ProtobufSha256);
        }
        finally
        {
            if (owned)
            {
                try { fs.Delete(temp); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                { throw new SaveReadException("CLEANUP", "另存未确认完成，临时文件清理失败，请检查目标目录。", e); }
            }
        }
    }

    /// <summary>Creates a verified timestamped .bak copy of the source file before atomically replacing it.</summary>
    public OverwriteBackupResult SaveOverwriteWithBackup(string sourcePath, SaveSnapshot edited)
    {
        ArgumentNullException.ThrowIfNull(edited);
        var fs = fileSystem ?? new PhysicalSaveFileSystem();
        string source = Path.GetFullPath(sourcePath);
        string dir = Path.GetDirectoryName(source)!;
        var reader = new PcSaveReader(codec);
        byte[] originalBytes = fs.Read(source);
        var original = reader.Open(originalBytes);
        if (edited.Inspection.SourceSha256 != original.Inspection.SourceSha256)
            throw new SaveReadException("CHANGED", "编辑快照与当前源文件不匹配，已取消覆盖保存。");

        string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        string backup = $"{source}.bak.{stamp}";
        for (int n = 1; File.Exists(backup); n++) backup = $"{source}.bak.{stamp}-{n}";

        // Step 1: Write and verify backup before touching the source file.
        using (Stream backupStream = fs.CreateNew(backup))
        {
            backupStream.Write(originalBytes);
            if (backupStream is FileStream bf) bf.Flush(flushToDisk: true); else backupStream.Flush();
        }
        if (!fs.Read(backup).AsSpan().SequenceEqual(originalBytes))
            throw new SaveReadException("BACKUP", "自动备份校验失败，原存档未被修改。");

        // Step 2: Encode, write temp file, read back and verify.
        byte[] encoded = new PcSaveWriter(codec).Reencode(edited);
        string temp = Path.Combine(dir, ".bl2-" + Guid.NewGuid().ToString("N") + ".tmp");
        bool owned = false;
        try
        {
            using (Stream stream = fs.CreateNew(temp))
            {
                owned = true;
                stream.Write(encoded);
                if (stream is FileStream file) file.Flush(flushToDisk: true); else stream.Flush();
            }
            byte[] persisted = fs.Read(temp);
            if (!persisted.AsSpan().SequenceEqual(encoded))
                throw new SaveReadException("VERIFY", "临时文件写入校验失败，原存档未被修改。");
            PcSaveWriter.Verify(edited, reader.Open(persisted));
            if (Convert.ToHexString(SHA256.HashData(fs.Read(source))).ToLowerInvariant() != edited.Inspection.SourceSha256)
                throw new SaveReadException("CHANGED", "源文件已变化，已取消覆盖保存（备份已保留）。");
            fs.MoveOverwrite(temp, source);
            owned = false;
            return new(source, backup, Convert.ToHexString(SHA256.HashData(encoded)).ToLowerInvariant(), edited.ProtobufSha256);
        }
        finally
        {
            if (owned)
            {
                try { fs.Delete(temp); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                { throw new SaveReadException("CLEANUP", "覆盖保存未确认完成，临时文件清理失败，请检查目标目录。", e); }
            }
        }
    }
}
