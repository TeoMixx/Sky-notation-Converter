using System.Globalization;
using System.Security.Cryptography;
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
    /// <summary>保存时固定的排版模型；旧记录迁移为 Auto，后续算法变化不会影响它。</summary>
    public string? TimingModel { get; set; }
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
    /// <summary>站长在乐谱卡片上自行添加的标签。</summary>
    public List<string> CustomBadges { get; set; } = new();
    /// <summary>站长在卡片上隐藏的自动标签。</summary>
    public List<string> HiddenBadges { get; set; } = new();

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

/// <summary>站长模式：验证站长口令后签发带 HMAC 签名的 Cookie，防止游客伪造站长身份。</summary>
public static class ScoreLibraryAccess
{
    public const string OwnerCookieName = "sky-library-owner";
    private static readonly TimeSpan OwnerSessionLifetime = TimeSpan.FromDays(180);

    public static string? GetOwnerKey(IConfiguration configuration)
    {
        var configured = configuration["ScoreLibrary:OwnerKey"];
        return string.IsNullOrWhiteSpace(configured) ? null : configured.Trim();
    }

    public static bool IsValidOwnerKey(string? value, IConfiguration configuration)
    {
        var expected = GetOwnerKey(configuration);
        if (string.IsNullOrEmpty(expected) || string.IsNullOrEmpty(value)) return false;
        var expectedBytes = Encoding.UTF8.GetBytes(expected);
        var actualBytes = Encoding.UTF8.GetBytes(value.Trim());
        return expectedBytes.Length == actualBytes.Length &&
            CryptographicOperations.FixedTimeEquals(expectedBytes, actualBytes);
    }

    private static string CreateOwnerCookieValue(string key, long expiresUnix)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(key));
        var payload = Encoding.UTF8.GetBytes("sky-owner|" + expiresUnix.ToString(CultureInfo.InvariantCulture));
        return expiresUnix.ToString(CultureInfo.InvariantCulture) + "." + Convert.ToHexString(hmac.ComputeHash(payload));
    }

    public static bool IsOwner(HttpContext context, IConfiguration configuration)
    {
        var cookie = context.Request.Cookies[OwnerCookieName];
        if (string.IsNullOrEmpty(cookie)) return false;
        var dot = cookie.IndexOf('.');
        if (dot <= 0 || dot == cookie.Length - 1) return false;
        if (!long.TryParse(cookie.AsSpan(0, dot), NumberStyles.None, CultureInfo.InvariantCulture, out var expiresUnix)) return false;
        if (expiresUnix <= DateTimeOffset.UtcNow.ToUnixTimeSeconds()) return false;
        var key = GetOwnerKey(configuration);
        if (string.IsNullOrEmpty(key)) return false;
        var expectedSignature = CreateOwnerCookieValue(key, expiresUnix).Substring(dot + 1);
        var actualBytes = Encoding.ASCII.GetBytes(cookie.Substring(dot + 1));
        var expectedBytes = Encoding.ASCII.GetBytes(expectedSignature);
        return actualBytes.Length == expectedBytes.Length &&
            CryptographicOperations.FixedTimeEquals(actualBytes, expectedBytes);
    }

    public static void SignIn(HttpContext context, IConfiguration configuration)
    {
        var key = GetOwnerKey(configuration);
        if (string.IsNullOrEmpty(key)) return;
        var expiresUnix = DateTimeOffset.UtcNow.Add(OwnerSessionLifetime).ToUnixTimeSeconds();
        context.Response.Cookies.Append(OwnerCookieName, CreateOwnerCookieValue(key, expiresUnix), new CookieOptions
        {
            HttpOnly = true,
            IsEssential = true,
            SameSite = SameSiteMode.Lax,
            Path = "/",
            Expires = DateTimeOffset.FromUnixTimeSeconds(expiresUnix)
        });
    }

    public static void SignOut(HttpContext context)
    {
        context.Response.Cookies.Delete(OwnerCookieName, new CookieOptions { Path = "/" });
    }
}

/// <summary>
/// 全局乐谱库。数据保存在 ContentRoot/App_Data/score-library.json，
/// 所有访客共享；首次启动时把内置的《诀别书》放入站长乐谱。
/// </summary>
public sealed class ScoreLibraryStore
{
    private const string BuiltInJuebieshuId = "builtin-juebieshu";
    private const string LegacyBuiltInBeyondTimelineId = "builtin-beyond-timeline";
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly string _directory;
    private readonly string _filePath;
    private readonly string _builtInSeedPath;
    private readonly object _gate = new();
    private List<SavedScore>? _scores;

    public ScoreLibraryStore(IWebHostEnvironment environment)
    {
        _directory = Path.Combine(environment.ContentRootPath, "App_Data");
        _filePath = Path.Combine(_directory, "score-library.json");
        _builtInSeedPath = Path.Combine(environment.ContentRootPath, "wwwroot", "scores", "juebie-shu.seed.json");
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
                existing.TimingModel = ScoreTimingModels.Normalize(candidate.TimingModel);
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
            existing.TimingModel = ScoreTimingModels.Normalize(candidate.TimingModel);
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

    /// <summary>站长在乐谱卡片上添加一个自定义标签（同名标签会重新显示）。</summary>
    public bool AddCardBadge(string? id, string? text)
    {
        if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(text)) return false;
        var badge = text.Trim();
        lock (_gate)
        {
            EnsureLoaded();
            var existing = _scores!.FirstOrDefault(s => string.Equals(s.Id, id, StringComparison.Ordinal));
            if (existing is null) return false;
            existing.CustomBadges ??= new List<string>();
            existing.HiddenBadges ??= new List<string>();
            existing.CustomBadges.RemoveAll(b => string.Equals(b, badge, StringComparison.OrdinalIgnoreCase));
            existing.HiddenBadges.RemoveAll(b => string.Equals(b, badge, StringComparison.OrdinalIgnoreCase));
            existing.CustomBadges.Add(badge);
            SaveLocked();
            return true;
        }
    }

    /// <summary>站长删除乐谱卡片上的一个标签。</summary>
    public bool RemoveCardBadge(string? id, string? text)
    {
        if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(text)) return false;
        var badge = text.Trim();
        lock (_gate)
        {
            EnsureLoaded();
            var existing = _scores!.FirstOrDefault(s => string.Equals(s.Id, id, StringComparison.Ordinal));
            if (existing is null) return false;
            existing.CustomBadges ??= new List<string>();
            existing.HiddenBadges ??= new List<string>();
            existing.CustomBadges.RemoveAll(b => string.Equals(b, badge, StringComparison.OrdinalIgnoreCase));
            if (!existing.HiddenBadges.Any(b => string.Equals(b, badge, StringComparison.OrdinalIgnoreCase)))
                existing.HiddenBadges.Add(badge);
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

        try
        {
            bool changed = EnsureTimingModelsLocked();
            if (MigrateBuiltInLocked()) changed = true;
            if (EnsureTimingModelsLocked()) changed = true;
            if (changed) SaveLocked();
        }
        catch
        {
            // 内置切换或种子读取失败不影响乐谱库的其余功能。
        }
    }

    /// <summary>
    /// 给缺少模型的旧记录固定当时的默认算法（整数网格 Auto）。只写模型字段，
    /// 不重新计算 RawScore，也不修改任何排版、颜色或背景。
    /// </summary>
    private bool EnsureTimingModelsLocked()
    {
        bool changed = false;
        foreach (var score in _scores!)
        {
            if (string.IsNullOrWhiteSpace(score.TimingModel))
            {
                score.TimingModel = ScoreTimingModels.Auto;
                changed = true;
            }
        }
        return changed;
    }

    /// <summary>
    /// 旧版本的内置谱是 Beyond The Timeline。升级时把它保留为普通站长乐谱，
    /// 优先把已有的《诀别书》设为内置；没有《诀别书》时读取随项目内置的种子。
    /// </summary>
    private bool MigrateBuiltInLocked()
    {
        bool changed = false;
        var scores = _scores!;
        var legacy = scores.FirstOrDefault(s =>
            s.IsBuiltIn && string.Equals(s.Id, LegacyBuiltInBeyondTimelineId, StringComparison.Ordinal));
        if (legacy is not null)
        {
            legacy.IsBuiltIn = false;
            changed = true;
        }

        if (scores.Any(s => s.IsBuiltIn)) return changed;

        var existing = scores
            .Where(s => s.Category == ScoreLibraryRoles.Owner && !s.IsBuiltIn && string.Equals(s.Title, "诀别书", StringComparison.Ordinal))
            .OrderByDescending(s => s.CreatedAtUtc)
            .FirstOrDefault();
        if (existing is not null)
        {
            existing.IsBuiltIn = true;
            return true;
        }

        var seed = LoadBuiltInSeed();
        if (seed is null) return changed;
        scores.Add(seed);
        return true;
    }

    private SavedScore? LoadBuiltInSeed()
    {
        if (!File.Exists(_builtInSeedPath)) return null;
        var seed = JsonSerializer.Deserialize<SavedScore>(File.ReadAllText(_builtInSeedPath, Encoding.UTF8), JsonOptions);
        if (seed is null) return null;
        seed.Id = BuiltInJuebieshuId;
        seed.Category = ScoreLibraryRoles.Owner;
        seed.ContributorName = string.IsNullOrWhiteSpace(seed.ContributorName) ? "站长" : seed.ContributorName;
        seed.CreatedAtUtc = DateTime.UtcNow;
        seed.IsBuiltIn = true;
        return seed;
    }

    private void SaveLocked()
    {
        Directory.CreateDirectory(_directory);
        var tempPath = _filePath + ".tmp";
        File.WriteAllText(tempPath, JsonSerializer.Serialize(_scores, JsonOptions), new UTF8Encoding(false));
        File.Move(tempPath, _filePath, true);
    }
}
