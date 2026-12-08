using System.Security;
using System.Xml;
using System.Xml.Serialization;

namespace Tetris.Core;

public sealed record StorageResult(long Score, string? Warning = null)
{
    public bool Success => Warning is null;
}

public interface IHighScoreStore
{
    StorageResult Load();
    StorageResult Save(long score);
}

[XmlRoot("HighScore")]
public sealed class HighScoreData
{
    public int Version { get; set; } = 1;
    public long Score { get; set; }
}

/// <summary>小型 XML 存档。临时文件与目标文件同目录，以替换方式避免写到一半留下残档。</summary>
public sealed class XmlHighScoreStore(string path) : IHighScoreStore
{
    public string FilePath { get; } = Path.GetFullPath(path);
    private static readonly XmlSerializer Serializer = new(typeof(HighScoreData));
    private static bool Expected(Exception ex) => ex is IOException or InvalidDataException or UnauthorizedAccessException or
        InvalidOperationException or XmlException or SecurityException or ArgumentException or NotSupportedException;

    private static long Read(string file)
    {
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length > 4096) throw new InvalidDataException("存档过大。");
        using var reader = XmlReader.Create(stream, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 4096
        });
        var data = Serializer.Deserialize(reader) as HighScoreData;
        if (data is null || data.Version != 1 || data.Score < 0)
            throw new InvalidDataException("存档版本或分数无效。");
        return data.Score;
    }

    public StorageResult Load()
    {
        try { return new(Read(FilePath)); }
        catch (FileNotFoundException) { return ReadBackup(null); }
        catch (DirectoryNotFoundException) { return new(0); }
        catch (Exception ex) when (Expected(ex)) { return ReadBackup("存档无法读取（损坏、被占用或无权限）"); }
    }

    private StorageResult ReadBackup(string? reason)
    {
        try { return new(Read(FilePath + ".bak"), "已从备份恢复高分，请重试保存。"); }
        catch (FileNotFoundException) { return new(0, reason is null ? null : reason + "；本局仍可继续。"); }
        catch (Exception ex) when (Expected(ex)) { return new(0, (reason ?? "备份无法读取") + "；本局仍可继续。"); }
    }

    public StorageResult Save(long score)
    {
        if (score < 0) return new(0, "分数无效，未写入。");
        string? temporary = null;
        long best = Math.Max(score, Load().Score);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            temporary = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                Serializer.Serialize(stream, new HighScoreData { Score = best });
                stream.Flush(flushToDisk: true);
            }

            bool valid = false;
            try { _ = Read(FilePath); valid = true; }
            catch (FileNotFoundException) { }
            catch (Exception ex) when (ex is InvalidOperationException or XmlException or InvalidDataException) { }
            if (valid) File.Replace(temporary, FilePath, FilePath + ".bak", ignoreMetadataErrors: true);
            else File.Move(temporary, FilePath, overwrite: true);
            temporary = null;
            return new(best);
        }
        catch (Exception ex) when (Expected(ex))
        {
            return new(best, "高分暂未保存：文件被占用或目录不可写。解除后点击“重试保存”。");
        }
        finally
        {
            if (temporary is not null)
            {
                try { File.Delete(temporary); }
                catch (Exception ex) when (Expected(ex)) { /* 清理失败不影响游戏。 */ }
            }
        }
    }
}
