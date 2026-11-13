using TestMaker.Core;

namespace TestMaker.Tests.Core;

/// <summary>OneDrive가 읽기 전용으로 표시한 폴더·파일도 지우고 비운다(Directory.Delete는 Access denied).</summary>
public sealed class FoldersTests : IDisposable
{
    readonly string root = Directory.CreateTempSubdirectory("testmaker_folders_").FullName;

    public void Dispose()
    {
        try { Folders.Delete(root); } catch (IOException) { }
    }

    string ReadOnlyTree()
    {
        var dir = Path.Combine(root, "revise");
        var sub = Directory.CreateDirectory(Path.Combine(dir, "sub")).FullName;
        File.WriteAllText(Path.Combine(dir, "a.json"), "{}");
        File.WriteAllText(Path.Combine(sub, "b.png"), "x");
        File.SetAttributes(Path.Combine(sub, "b.png"), FileAttributes.ReadOnly);
        new DirectoryInfo(sub).Attributes |= FileAttributes.ReadOnly;
        new DirectoryInfo(dir).Attributes |= FileAttributes.ReadOnly;
        return dir;
    }

    [Fact]
    public void Plain_delete_fails_on_read_only_folder()
    {
        var dir = ReadOnlyTree();
        Assert.ThrowsAny<Exception>(() => Directory.Delete(dir, recursive: true));
    }

    [Fact]
    public void Delete_removes_read_only_tree()
    {
        var dir = ReadOnlyTree();
        Folders.Delete(dir);
        Assert.False(Directory.Exists(dir));
    }

    [Fact]
    public void Clear_keeps_folder_and_empties_it()
    {
        var dir = ReadOnlyTree();
        Folders.Clear(dir);
        Assert.True(Directory.Exists(dir));
        Assert.Empty(Directory.EnumerateFileSystemEntries(dir));
    }
}
