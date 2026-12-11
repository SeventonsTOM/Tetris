using System.Security;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Tetris.Core;

public sealed record DataResult<T>(T? Value, string? Warning = null)
{
    public bool Success => Warning is null;
}

public static class ReplayFileStore
{
    public const long MaxFileBytes = 64 * 1024 * 1024;
    private static readonly JsonSerializerOptions Options = new()
    {
        MaxDepth = 16, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };
    internal static bool Expected(Exception ex) => ex is IOException or InvalidDataException or UnauthorizedAccessException or
        SecurityException or ArgumentException or NotSupportedException or JsonException or OverflowException;
    public static DataResult<ReplayRecording> Load(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length is 0 or > MaxFileBytes) throw new InvalidDataException("文件为空或超过64MB限制。");
            var data = JsonSerializer.Deserialize<ReplayDocument>(stream, Options) ?? throw new InvalidDataException("文件为空。");
            return new(ReplayRecording.Validate(data));
        }
        catch (Exception ex) when (Expected(ex))
        {
            return new(null, "无法读取回放：文件缺失、损坏、版本不支持、被占用或无读取权限。");
        }
    }
    public static DataResult<string> Save(string path, ReplayRecording recording)
    {
        string? temporary = null;
        try
        {
            string fullPath = Path.GetFullPath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
            temporary = fullPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, recording.Document, Options);
                if (stream.Length > MaxFileBytes) throw new InvalidDataException("文件过大。");
                stream.Flush(flushToDisk: true);
            }
            File.Move(temporary, fullPath, overwrite: true); temporary = null;
            return new(fullPath);
        }
        catch (Exception ex) when (Expected(ex))
        {
            return new(null, "回放未保存：文件被占用、目录不可写或磁盘空间不足；解除限制后可重试或另存。");
        }
        finally
        {
            if (temporary is not null)
                try { File.Delete(temporary); } catch (Exception ex) when (Expected(ex)) { }
        }
    }
}
