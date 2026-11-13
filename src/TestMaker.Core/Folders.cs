namespace TestMaker.Core;

/// <summary>
/// 폴더 지우기. OneDrive는 동기화한 폴더에 읽기 전용 표시를 붙이는데(실측: 문항함·시험지·revise),
/// Directory.Delete는 그런 폴더를 지우지 못하고 "Access to the path … is denied"를 낸다. 표시를 먼저 푼다.
/// </summary>
public static class Folders
{
    /// <summary>폴더와 그 안을 모두 지운다. 없으면 아무것도 하지 않는다.</summary>
    public static void Delete(string dir)
    {
        if (!Directory.Exists(dir)) return;
        Clear(dir);
        var info = new DirectoryInfo(dir);
        if (info.Attributes.HasFlag(FileAttributes.ReadOnly)) info.Attributes &= ~FileAttributes.ReadOnly;
        info.Delete();
    }

    /// <summary>폴더는 두고 안만 비운다(없으면 만든다). 지웠다 다시 만드는 것보다 OneDrive와 덜 부딪힌다.</summary>
    public static void Clear(string dir)
    {
        Directory.CreateDirectory(dir);
        foreach (var f in Directory.EnumerateFiles(dir))
        {
            File.SetAttributes(f, FileAttributes.Normal);
            File.Delete(f);
        }
        foreach (var d in Directory.EnumerateDirectories(dir)) Delete(d);
    }
}
