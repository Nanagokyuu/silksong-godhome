using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace Godhome;

/// <summary>[Godhome] 雕好的像素和摆放参数。后台线程只处理这些数据，Unity 贴图留在主线程创建。</summary>
internal sealed class StatuePixels
{
    internal readonly int Width, Height;
    internal readonly float PivotX, PivotY, Ppu;
    internal readonly byte[] Rgba;

    internal StatuePixels(int width, int height, float pivotX, float pivotY, float ppu, byte[] rgba)
    {
        Width = width;
        Height = height;
        PivotX = pivotX;
        PivotY = pivotY;
        Ppu = ppu;
        Rgba = rgba;
    }
}

/// <summary>
/// [Godhome] 石像的磁盘缓存（0.10.8，PR #2）：BepInEx\cache\Godhome\statues\v1\&lt;构建&gt;\dark|light\&lt;键&gt;.rgba。
/// 只读写这个目录下自己的文件，不碰游戏文件和存档。这里的方法都可以在后台线程调（只处理字节，不碰 Unity 对象）。
///
/// 文件：32 字节 SHA-256（后面全部内容的校验和）+ 宽、高（int）+ 轴心 x、y、每单位像素数（float）+ RGBA 像素。
/// 写：先写到同目录的临时文件，写完算好校验和，再改名替换，中途断电、被杀不会留下半张图。
/// 读：长度、尺寸、校验和有一样对不上就当没有，那一张重雕。读写出错只记一次警告（Warn），不影响进手办屋。
/// </summary>
internal static class StatueDiskCache
{
    /// <summary>
    /// 一份缓存的目录。build 是“什么情况下雕出来的像素才一样”（StatueCarver.BeginSession：插件 DLL、游戏构建、色彩空间），
    /// 取它的摘要当目录名；dark 是哪种石头。文件格式变了改 v1。
    /// </summary>
    internal static string DirectoryFor(string root, string build, bool dark) =>
        Path.Combine(root, "Godhome", "statues", "v1", DigestName(build), dark ? "dark" : "light");

    private const int DigestSize = 32;
    private const int HeaderSize = DigestSize + 5 * 4;

    /// <summary>边长上限（读的时候核对：文件头说的尺寸离谱就不读）。</summary>
    private const int MaxSide = 4096;

    /// <summary>
    /// 别的构建的缓存多久没动过就清掉（天）。PR #2 原来是 30 天；缓存改成按 DLL 分以后开发时每次编译一份（约 14 MB），
    /// 30 天会攒很多。玩家换版本以后旧版本的那份也用不上了，留几天只为来回切版本时不用重雕。
    /// </summary>
    private const int StaleDays = 3;

    private static readonly object publishLock = new();
    private static string? lastCleanedBuild;
    private static int warned;

    private static string DigestName(string value)
    {
        using var sha = SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(value)), 0, 16).Replace("-", "");
    }

    private static string FileFor(string dir, string key) => Path.Combine(dir, DigestName(key) + ".rgba");

    /// <summary>读回这些键的石像（键 → 像素）。逐张校验：缺的、坏的不在结果里，调用方只重雕那一张。</summary>
    internal static Dictionary<string, StatuePixels> Read(string dir, IEnumerable<string> keys)
    {
        var result = new Dictionary<string, StatuePixels>(StringComparer.Ordinal);
        if (!Directory.Exists(dir))
        {
            return result;
        }
        CheckOldBuilds(dir);
        foreach (string key in keys)
        {
            try
            {
                string path = FileFor(dir, key);
                if (!File.Exists(path))
                {
                    continue;
                }
                using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                if (file.Length < HeaderSize)
                {
                    continue;
                }
                using var reader = new BinaryReader(file);
                byte[] expected = reader.ReadBytes(DigestSize);
                int w = reader.ReadInt32(), h = reader.ReadInt32();
                float x = reader.ReadSingle(), y = reader.ReadSingle(), ppu = reader.ReadSingle();
                if (w <= 0 || h <= 0 || w > MaxSide || h > MaxSide || file.Length != HeaderSize + (long)w * h * 4
                    || !Finite(x) || !Finite(y) || !Finite(ppu) || ppu <= 0)
                {
                    continue;
                }
                using var hash = SHA256.Create();
                file.Position = DigestSize;
                if (!expected.SequenceEqual(hash.ComputeHash(file)))
                {
                    continue;
                }
                file.Position = HeaderSize;
                byte[] rgba = reader.ReadBytes(w * h * 4);
                if (rgba.Length == w * h * 4)
                {
                    result.Add(key, new StatuePixels(w, h, x, y, ppu, rgba));
                }
            }
            catch (Exception e)
            {
                Warn(e);
            }
        }
        return result;
    }

    /// <summary>写一张石像：临时文件写完、算好校验和以后改名替换（已经有同名文件就换掉）。失败只记警告，临时文件删掉。</summary>
    internal static void Write(string dir, string key, StatuePixels image)
    {
        string? temp = null;
        try
        {
            Directory.CreateDirectory(dir);
            CheckOldBuilds(dir);
            string path = FileFor(dir, key);
            temp = Path.Combine(dir, Guid.NewGuid().ToString("N") + ".tmp");
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            using (var writer = new BinaryWriter(file))
            {
                file.Position = DigestSize;
                writer.Write(image.Width);
                writer.Write(image.Height);
                writer.Write(image.PivotX);
                writer.Write(image.PivotY);
                writer.Write(image.Ppu);
                writer.Write(image.Rgba);
                writer.Flush();
                file.Position = DigestSize;
                using var hash = SHA256.Create();
                byte[] checksum = hash.ComputeHash(file);
                file.Position = 0;
                writer.Write(checksum);
            }
            lock (publishLock)
            {
                try
                {
                    File.Move(temp, path);
                }
                catch (IOException) when (File.Exists(path))
                {
                    File.Replace(temp, path, null);
                }
            }
            temp = null;
        }
        catch (Exception e)
        {
            Warn(e);
        }
        finally
        {
            if (temp != null)
            {
                try
                {
                    File.Delete(temp);
                }
                catch (Exception e)
                {
                    Warn(e);
                }
            }
        }
    }

    /// <summary>
    /// 清别的构建留下的石像（每次运行每个构建目录只查一次）：同一缓存格式（v1）下、超过 StaleDays 天没动过的构建目录，
    /// 只删我们自己起名的文件（32 位十六进制名的 .rgba），删空了再删目录。不认识的文件、目录链接都不动。
    /// </summary>
    private static void CheckOldBuilds(string dirPath)
    {
        string current = Directory.GetParent(dirPath)!.FullName;
        if (Interlocked.Exchange(ref lastCleanedBuild, current) == current)
        {
            return;
        }
        try
        {
            DateTime cutoff = DateTime.UtcNow.AddDays(-StaleDays);
            foreach (var build in new DirectoryInfo(current).Parent!.EnumerateDirectories())
            {
                if (build.FullName == current || build.LastWriteTimeUtc >= cutoff || !IsDigest(build.Name)
                    || (build.Attributes & FileAttributes.ReparsePoint) != 0)
                {
                    continue;
                }
                foreach (string style in new[] { "dark", "light" })
                {
                    var dir = new DirectoryInfo(Path.Combine(build.FullName, style));
                    if (!dir.Exists || dir.LastWriteTimeUtc >= cutoff || (dir.Attributes & FileAttributes.ReparsePoint) != 0)
                    {
                        continue;
                    }
                    foreach (var entry in dir.EnumerateFiles("*.rgba"))
                    {
                        if (IsDigest(Path.GetFileNameWithoutExtension(entry.Name)) && entry.LastWriteTimeUtc < cutoff)
                        {
                            entry.Delete();
                        }
                    }
                    if (!dir.EnumerateFileSystemInfos().Any())
                    {
                        dir.Delete();
                    }
                }
                if (!build.EnumerateFileSystemInfos().Any())
                {
                    build.Delete();
                }
            }
        }
        catch (Exception e)
        {
            Warn(e);
        }
    }

    private static bool IsDigest(string name) => name.Length == 32 && name.All(Uri.IsHexDigit);

    private static bool Finite(float x) => !float.IsNaN(x) && !float.IsInfinity(x);

    /// <summary>磁盘缓存读写出错：整个运行期间只记一次警告（坏盘、没权限时不刷屏），石像照样现雕。</summary>
    internal static void Warn(Exception e)
    {
        if (Interlocked.Exchange(ref warned, 1) == 0)
        {
            GodhomePlugin.Log?.LogWarning($"[Godhome] 石像磁盘缓存读写失败 / statue cache I/O: {e.Message}");
        }
    }
}
