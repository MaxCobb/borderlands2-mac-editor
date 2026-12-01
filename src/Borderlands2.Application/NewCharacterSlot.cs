using Borderlands2.Core;

namespace Borderlands2.Application;

public sealed record NewCharacterSlot(string Path, int Id)
{
    // Scan every .sav, including exported copies with nonstandard filenames.
    // Unreadable saves fail closed; never assume their internal slot is available.
    public static NewCharacterSlot Find(string directory, IEditorBackend backend)
    {
        if (!Directory.Exists(directory)) throw new IOException("目录不存在。");
        var used = new HashSet<int>();
        var names = Directory.EnumerateFileSystemEntries(directory).Select(System.IO.Path.GetFileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (string file in Directory.EnumerateFiles(directory).Where(p=>System.IO.Path.GetExtension(p).Equals(".sav",StringComparison.OrdinalIgnoreCase)))
            used.Add(BasicFieldEditor.GetSaveGameId(backend.Open(file)));
        for (int id=1;id<=65535;id++)
        {
            string name=$"Save{id:X4}.sav";
            if (!used.Contains(id) && !names.Contains(name) && !names.Contains(name+".bak"))
                return new(System.IO.Path.Combine(System.IO.Path.GetFullPath(directory),name),id);
        }
        throw new SaveReadException("SLOT","没有可用的人物槽位。");
    }
}
