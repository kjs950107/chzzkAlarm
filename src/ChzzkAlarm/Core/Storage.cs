using System;
using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace ChzzkAlarm.Core;

public sealed class Storage
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // 한글 그대로 저장
    };

    public string Folder { get; }
    public string FilePath => Path.Combine(Folder, "data.json");

    public Storage(string? folder = null)
    {
        Folder = folder ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ChzzkAlarm");
        Directory.CreateDirectory(Folder);
    }

    public AppData Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return new AppData();
            var data = JsonSerializer.Deserialize<AppData>(File.ReadAllText(FilePath), Options) ?? new AppData();
            data.Settings ??= new AppSettings();
            data.Streamers ??= new();
            data.History ??= new();
            data.Settings.Keywords ??= new();
            return data;
        }
        catch
        {
            // 깨진 파일은 백업해 두고 새로 시작
            try { File.Copy(FilePath, FilePath + $".broken-{DateTime.Now:yyyyMMddHHmmss}", true); } catch { }
            return new AppData();
        }
    }

    public void Save(AppData data)
    {
        var tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(data, Options));
        if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null);
        else File.Move(tmp, FilePath);
    }

    public void Log(string message)
    {
        try
        {
            File.AppendAllText(Path.Combine(Folder, "error.log"), $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}{Environment.NewLine}");
        }
        catch { }
    }
}
