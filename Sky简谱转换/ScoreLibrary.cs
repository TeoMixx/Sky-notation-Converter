using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

namespace Sky简谱转换;

public static class ScoreLibraryRoles
{
    public const string Owner = "owner";
    public const string Guest = "guest";
}

/// <summary>一首被「添加到乐谱」保存下来的乐谱。正文保留原始输入，打开时重新按保存的设置解析。</summary>
public sealed class SavedScore
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Author { get; set; } = "";
    public string TranscribedBy { get; set; } = "";
    public string Category { get; set; } = ScoreLibraryRoles.Guest;
    public string ContributorName { get; set; } = "";
    public string TimeSignature { get; set; } = "4/4";
    public string TimeSignatureLabel { get; set; } = "4/4";
    public double? BpmOverride { get; set; }
    public double Bpm { get; set; } = 120;
    public int SlotsPerMeasure { get; set; } = 8;
    public int Measures { get; set; }
    public int MeasuresPerLine { get; set; } = 4;
    public int SheetWidth { get; set; } = 700;
    public string KeySignatureText { get; set; } = "1 = C";
    public bool NightMode { get; set; }
    public bool IncludeGuides { get; set; }
    public string MelodyColor { get; set; } = "#111111";
    public string ChordColor { get; set; } = "#d97706";
    public string BackgroundImage { get; set; } = "";
    public int BackgroundOpacity { get; set; } = 30;
    public int BackgroundBlur { get; set; }
    public string BackgroundFit { get; set; } = "contain";
    public int BackgroundOffsetX { get; set; }
    public int BackgroundOffsetY { get; set; }
    public string RawScore { get; set; } = "";
    public DateTime CreatedAtUtc { get; set; }
    public bool IsBuiltIn { get; set; }

    /// <summary>按保存的 BPM、每小节格数和小节数估算的演奏时长（不包含播放结束后的回声余量）。</summary>
    [JsonIgnore]
    public string EstimatedDurationText
    {
        get
        {
            if (Measures <= 0 || SlotsPerMeasure <= 0 || Bpm <= 0 || !double.IsFinite(Bpm)) return "--:--";
            int totalSeconds = Math.Max(0, (int)Math.Round(Measures * SlotsPerMeasure * 60.0 / Bpm));
            return (totalSeconds / 60) + ":" + (totalSeconds % 60).ToString("00");
        }
    }
}

/// <summary>站长模式：通过口令设置一个本机 Cookie，用来区分站长添加和游客添加。</summary>
public static class ScoreLibraryAccess
{
    public const string OwnerCookieName = "sky-library-owner";
    public const string DefaultOwnerKey = "sky-owner-2026";

    public static string GetOwnerKey(IConfiguration configuration)
    {
        var configured = configuration["ScoreLibrary:OwnerKey"];
        return string.IsNullOrWhiteSpace(configured) ? DefaultOwnerKey : configured.Trim();
    }

    public static bool IsValidOwnerKey(string? value, IConfiguration configuration)
    {
        return !string.IsNullOrEmpty(value) &&
            string.Equals(value.Trim(), GetOwnerKey(configuration), StringComparison.Ordinal);
    }

    public static bool IsOwner(HttpContext context, IConfiguration configuration)
    {
        return string.Equals(context.Request.Cookies[OwnerCookieName], "1", StringComparison.Ordinal);
    }

    public static void SignIn(HttpContext context)
    {
        context.Response.Cookies.Append(OwnerCookieName, "1", new CookieOptions
        {
            HttpOnly = true,
            IsEssential = true,
            SameSite = SameSiteMode.Lax,
            Path = "/",
            MaxAge = TimeSpan.FromDays(365)
        });
    }

    public static void SignOut(HttpContext context)
    {
        context.Response.Cookies.Delete(OwnerCookieName, new CookieOptions { Path = "/" });
    }
}

/// <summary>
/// 全局乐谱库。数据保存在 ContentRoot/App_Data/score-library.json，
/// 所有访客共享；首次启动时把内置的 Beyond The Timeline 放入站长乐谱。
/// </summary>
public sealed class ScoreLibraryStore
{
    private const string BuiltInBeyondTimelineId = "builtin-beyond-timeline";
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly string _directory;
    private readonly string _filePath;
    private readonly string _builtInPath;
    private readonly object _gate = new();
    private List<SavedScore>? _scores;

    public ScoreLibraryStore(IWebHostEnvironment environment)
    {
        _directory = Path.Combine(environment.ContentRootPath, "App_Data");
        _filePath = Path.Combine(_directory, "score-library.json");
        _builtInPath = Path.Combine(environment.ContentRootPath, "wwwroot", "scores", "beyond-the-timeline.json");
    }

    public List<SavedScore> GetAll()
    {
        lock (_gate)
        {
            EnsureLoaded();
            return _scores!.ToList();
        }
    }

    public SavedScore? Find(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        lock (_gate)
        {
            EnsureLoaded();
            return _scores!.FirstOrDefault(s => string.Equals(s.Id, id, StringComparison.Ordinal));
        }
    }

    public SavedScore Add(SavedScore candidate)
    {
        lock (_gate)
        {
            EnsureLoaded();
            var existing = _scores!.FirstOrDefault(s =>
                s.Category == candidate.Category &&
                s.RawScore == candidate.RawScore &&
                s.Title == candidate.Title &&
                s.ContributorName == candidate.ContributorName);
            if (existing is not null)
            {
                // 再次添加同一首谱时更新排版、背景等设置，而不是多出一条重复记录。
                existing.Author = candidate.Author;
                existing.TranscribedBy = candidate.TranscribedBy;
                existing.TimeSignature = candidate.TimeSignature;
                existing.TimeSignatureLabel = candidate.TimeSignatureLabel;
                existing.BpmOverride = candidate.BpmOverride;
                existing.Bpm = candidate.Bpm;
                existing.SlotsPerMeasure = candidate.SlotsPerMeasure;
                existing.Measures = candidate.Measures;
                existing.MeasuresPerLine = candidate.MeasuresPerLine;
                existing.SheetWidth = candidate.SheetWidth;
                existing.KeySignatureText = candidate.KeySignatureText;
                existing.NightMode = candidate.NightMode;
                existing.IncludeGuides = candidate.IncludeGuides;
                existing.MelodyColor = candidate.MelodyColor;
                existing.ChordColor = candidate.ChordColor;
                existing.BackgroundImage = candidate.BackgroundImage;
                existing.BackgroundOpacity = candidate.BackgroundOpacity;
                existing.BackgroundBlur = candidate.BackgroundBlur;
                existing.BackgroundFit = candidate.BackgroundFit;
                existing.BackgroundOffsetX = candidate.BackgroundOffsetX;
                existing.BackgroundOffsetY = candidate.BackgroundOffsetY;
                existing.CreatedAtUtc = DateTime.UtcNow;
                SaveLocked();
                return existing;
            }

            candidate.Id = Guid.NewGuid().ToString("N");
            candidate.CreatedAtUtc = DateTime.UtcNow;
            candidate.IsBuiltIn = false;
            _scores!.Add(candidate);
            SaveLocked();
            return candidate;
        }
    }

    /// <summary>站长为已保存乐谱保存自定义修改；保留原来的分类、添加者和内置标记。</summary>
    public SavedScore? Update(string? id, SavedScore candidate)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        lock (_gate)
        {
            EnsureLoaded();
            var existing = _scores!.FirstOrDefault(s => string.Equals(s.Id, id, StringComparison.Ordinal));
            if (existing is null) return null;

            existing.Title = candidate.Title;
            existing.Author = candidate.Author;
            existing.TranscribedBy = candidate.TranscribedBy;
            existing.TimeSignature = candidate.TimeSignature;
            existing.TimeSignatureLabel = candidate.TimeSignatureLabel;
            existing.BpmOverride = candidate.BpmOverride;
            existing.Bpm = candidate.Bpm;
            existing.SlotsPerMeasure = candidate.SlotsPerMeasure;
            existing.Measures = candidate.Measures;
            existing.MeasuresPerLine = candidate.MeasuresPerLine;
            existing.SheetWidth = candidate.SheetWidth;
            existing.KeySignatureText = candidate.KeySignatureText;
            existing.NightMode = candidate.NightMode;
            existing.IncludeGuides = candidate.IncludeGuides;
            existing.MelodyColor = candidate.MelodyColor;
            existing.ChordColor = candidate.ChordColor;
            existing.BackgroundImage = candidate.BackgroundImage;
            existing.BackgroundOpacity = candidate.BackgroundOpacity;
            existing.BackgroundBlur = candidate.BackgroundBlur;
            existing.BackgroundFit = candidate.BackgroundFit;
            existing.BackgroundOffsetX = candidate.BackgroundOffsetX;
            existing.BackgroundOffsetY = candidate.BackgroundOffsetY;
            existing.RawScore = candidate.RawScore;
            existing.CreatedAtUtc = DateTime.UtcNow;
            SaveLocked();
            return existing;
        }
    }

    /// <summary>删除站长或游客上传的乐谱；内置示例不可删除。</summary>
    public bool Remove(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return false;
        lock (_gate)
        {
            EnsureLoaded();
            var existing = _scores!.FirstOrDefault(s => string.Equals(s.Id, id, StringComparison.Ordinal));
            if (existing is null || existing.IsBuiltIn) return false;
            _scores!.Remove(existing);
            SaveLocked();
            return true;
        }
    }

    private void EnsureLoaded()
    {
        if (_scores is not null) return;

        try
        {
            _scores = File.Exists(_filePath)
                ? JsonSerializer.Deserialize<List<SavedScore>>(File.ReadAllText(_filePath, Encoding.UTF8), JsonOptions) ?? new()
                : new List<SavedScore>();
        }
        catch
        {
            _scores = new List<SavedScore>();
        }

        if (_scores.Any(s => s.IsBuiltIn)) return;
        if (!File.Exists(_builtInPath)) return;

        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(_builtInPath, Encoding.UTF8));
            var song = doc.RootElement.ValueKind == JsonValueKind.Array && doc.RootElement.GetArrayLength() > 0
                ? doc.RootElement[0]
                : doc.RootElement;
            _scores.Add(new SavedScore
            {
                Id = BuiltInBeyondTimelineId,
                Title = song.TryGetProperty("name", out var nameProp) ? (nameProp.GetString() ?? "Beyond The Timeline") : "Beyond The Timeline",
                Author = song.TryGetProperty("author", out var authorProp) ? (authorProp.GetString() ?? "") : "",
                TranscribedBy = song.TryGetProperty("transcribedBy", out var transProp) ? (transProp.GetString() ?? "") : "",
                Category = ScoreLibraryRoles.Owner,
                ContributorName = "站长",
                TimeSignature = "3/4-wide",
                TimeSignatureLabel = "3/4",
                BpmOverride = 560.75,
                Bpm = 560.75,
                SlotsPerMeasure = 12,
                Measures = 147,
                MeasuresPerLine = 4,
                SheetWidth = 700,
                KeySignatureText = "1 = C",
                RawScore = File.ReadAllText(_builtInPath, Encoding.UTF8),
                CreatedAtUtc = DateTime.UtcNow,
                IsBuiltIn = true
            });
            SaveLocked();
        }
        catch
        {
            // 内置文件读取失败不影响乐谱库的其余功能。
        }
    }

    private void SaveLocked()
    {
        Directory.CreateDirectory(_directory);
        var tempPath = _filePath + ".tmp";
        File.WriteAllText(tempPath, JsonSerializer.Serialize(_scores, JsonOptions), new UTF8Encoding(false));
        File.Move(tempPath, _filePath, true);
    }
}
