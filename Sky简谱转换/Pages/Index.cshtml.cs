using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Configuration;

namespace Sky简谱转换.Pages;

public class IndexModel : PageModel
{
    private const long MaxBackgroundBytes = 5 * 1024 * 1024;
    private const string WideThreeFourSignature = "3/4-wide";
    private readonly ScoreLibraryStore _scoreLibrary;
    private readonly IConfiguration _configuration;

    public IndexModel(ScoreLibraryStore scoreLibrary, IConfiguration configuration)
    {
        _scoreLibrary = scoreLibrary;
        _configuration = configuration;
    }

    public bool IsOwner => ScoreLibraryAccess.IsOwner(HttpContext, _configuration);
    /// <summary>游客从乐谱页打开已保存乐谱时，只显示右侧预览。</summary>
    [BindProperty]
    public bool GuestScoreView { get; set; }
    /// <summary>游客从首页「已有乐谱」打开内置《诀别书》时，可调整排版，但不能上传到乐谱库。</summary>
    [BindProperty]
    public bool GuestBuiltInEdit { get; set; }
    public List<SavedScore> ExistingScores => _scoreLibrary.GetAll()
        .Where(s => s.Category == ScoreLibraryRoles.Owner && s.IsBuiltIn)
        .OrderByDescending(s => s.IsBuiltIn)
        .ThenByDescending(s => s.CreatedAtUtc)
        .ToList();

    private const string ScoreContentKey = "Sky.ScoreContent";
    private const string ScoreNameKey = "Sky.ScoreFileName";
    private const string BackgroundImageKey = "Sky.BackgroundImage";
    private const string AutoKeySignatureKey = "Sky.AutoKeySignatureText";

    [BindProperty]
    public string? RawJsonInput { get; set; }

    [BindProperty]
    public IFormFile? ScoreFile { get; set; }

    /// <summary>支持 2/4、3/4、宽版 3/4（12 格）、4/4、3/8、8/8，默认 4/4。</summary>
    [BindProperty]
    public string TimeSignature { get; set; } = "4/4";

    /// <summary>每小节显示多少格（默认 = 拍数 × 2：4/4 → 8、3/4 → 6、2/4 → 4、3/8 → 6、8/8 → 16；宽版 3/4 → 12）。</summary>
    [BindProperty]
    public int SlotsPerMeasure { get; set; } = 8;

    /// <summary>谱面自己的时间对齐模型。保存后固定，不会随全局默认算法变化。</summary>
    [BindProperty]
    public string TimingModel { get; set; } = ScoreTimingModels.Auto;

    /// <summary>每行显示多少个小节，默认 4。</summary>
    [BindProperty]
    public int MeasuresPerLine { get; set; } = 4;

    /// <summary>谱面宽度（px），默认 700；导出 JPEG 也使用这个宽度。</summary>
    [BindProperty]
    public int SheetWidth { get; set; } = 700;

    /// <summary>谱子名字覆盖值；留空则沿用乐谱自带的名字。</summary>
    [BindProperty]
    public string? ScoreTitleOverride { get; set; }

    /// <summary>站长从乐谱页点「自定义」进入时，记录正在修改的乐谱 Id。</summary>
    [BindProperty]
    public string? EditingScoreId { get; set; }

    /// <summary>谱子速度（BPM）覆盖值；留空则沿用乐谱自带的 BPM。</summary>
    [BindProperty]
    public double? BpmOverride { get; set; }

    [BindProperty]
    public string KeySignatureText { get; set; } = "1 = C";

    [BindProperty]
    public IFormFile? BackgroundImage { get; set; }

    [BindProperty]
    public bool NightMode { get; set; } = true;

    /// <summary>是否在预览和导出的谱面中显示 16 分格参考线。默认关闭。</summary>
    [BindProperty]
    public bool IncludeGuides { get; set; } = false;

    [BindProperty]
    public string MelodyColor { get; set; } = "#111111";

    [BindProperty]
    public string ChordColor { get; set; } = "#d97706";

    /// <summary>背景图透明度：0 完全看不见，100 完全显示。默认 30。</summary>
    [BindProperty]
    public int BackgroundOpacity { get; set; } = 30;

    /// <summary>背景图模糊半径（px），0 = 不模糊。</summary>
    [BindProperty]
    public int BackgroundBlur { get; set; } = 0;

    /// <summary>背景图适配方式：contain / repeat / width（横向填充）。</summary>
    [BindProperty]
    public string BackgroundFit { get; set; } = "contain";

    /// <summary>背景图位置：水平/垂直偏移（px），0 = 原来的位置。主要用于调整 repeat 的平铺起点。</summary>
    [BindProperty]
    public int BackgroundOffsetX { get; set; } = 0;

    [BindProperty]
    public int BackgroundOffsetY { get; set; } = 0;

    public ParsedScoreSheet? Sheet { get; set; }
    public List<List<ScoreMeasure>> MeasureRows { get; set; } = new();
    public string? ErrorMessage { get; set; }
    public string TimeSignatureLabel => TimeSignature == WideThreeFourSignature ? "3/4" : TimeSignature;

    /// <summary>谱面内联背景/文字颜色样式。</summary>
    public string SheetBackgroundStyle { get; private set; } = "";

    /// <summary>Session 中保留的上次上传乐谱文件名（改设置后再生成无需重传）。</summary>
    public string? RetainedScoreName { get; private set; }

    /// <summary>Session 中是否保留了背景图。</summary>
    public bool HasRetainedBackground { get; private set; }

    public void OnGet(string? scoreId = null)
    {
        if (!string.IsNullOrWhiteSpace(scoreId))
        {
            var saved = _scoreLibrary.Find(scoreId);
            if (saved is null)
            {
                ErrorMessage = "找不到这首乐谱，它可能没有保存在当前服务器上。";
                LoadRetainedState();
                SheetBackgroundStyle = BuildSheetStyle();
                return;
            }

            bool isOwner = IsOwner;
            // 内置谱由站长直接改排版；即使从旧链接/自带 manage 参数打开，也不会误走「添加到乐谱」。
            EditingScoreId = isOwner && (saved.IsBuiltIn || Request.Query["manage"] == "1") ? saved.Id : null;
            // 游客从首页「已有乐谱」（带 manage=1）打开《诀别书》时仍可调整排版，但不能上传。
            // 从「乐谱」页卡片直接打开时只给只读预览和导出外观选项，不允许改动排版。
            GuestBuiltInEdit = !isOwner && saved.IsBuiltIn && Request.Query["manage"] == "1";
            GuestScoreView = !isOwner && !GuestBuiltInEdit;
            RawJsonInput = saved.RawScore;
            TimeSignature = saved.TimeSignature;
            NormalizeTimeSignatureSelection();
            TimingModel = ScoreTimingModels.Normalize(saved.TimingModel);
            BpmOverride = saved.BpmOverride;
            MeasuresPerLine = Math.Clamp(saved.MeasuresPerLine, 1, 8);
            SheetWidth = Math.Clamp(saved.SheetWidth, 320, 3000);
            KeySignatureText = string.IsNullOrWhiteSpace(saved.KeySignatureText) ? "1 = C" : saved.KeySignatureText;
            NightMode = saved.NightMode;
            IncludeGuides = saved.IncludeGuides;
            MelodyColor = saved.MelodyColor;
            ChordColor = saved.ChordColor;
            BackgroundOpacity = Math.Clamp(saved.BackgroundOpacity, 0, 100);
            BackgroundBlur = Math.Clamp(saved.BackgroundBlur, 0, 20);
            BackgroundFit = saved.BackgroundFit is "contain" or "repeat" or "width" ? saved.BackgroundFit : "contain";
            BackgroundOffsetX = Math.Clamp(saved.BackgroundOffsetX, -300, 300);
            BackgroundOffsetY = Math.Clamp(saved.BackgroundOffsetY, -300, 300);
            if (!string.IsNullOrWhiteSpace(saved.BackgroundImage))
                HttpContext.Session.SetString(BackgroundImageKey, saved.BackgroundImage);
            else
                HttpContext.Session.Remove(BackgroundImageKey);
            ScoreTitleOverride = saved.Title;
            HttpContext.Session.SetString(ScoreContentKey, saved.RawScore);
            HttpContext.Session.SetString(ScoreNameKey, saved.Title);
            HttpContext.Session.Remove(AutoKeySignatureKey);
            TryBuildSheet(saved.RawScore, saved.Title);
            LoadRetainedState();
            SheetBackgroundStyle = BuildSheetStyle();
            return;
        }

        LoadRetainedState();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        // 只读预览（例如游客从「乐谱」页打开《诀别书》）只能通过导出小窗调整本次外观，
        // 不允许提交表单修改排版或音符。
        if (!IsOwner && GuestScoreView) return Forbid();

        NormalizeTimeSignatureSelection();

        if (MeasuresPerLine < 1 || MeasuresPerLine > 8) MeasuresPerLine = 4;
        if (SheetWidth < 320 || SheetWidth > 3000) SheetWidth = 700;
        if (BpmOverride.HasValue &&
            (!double.IsFinite(BpmOverride.Value) || BpmOverride.Value <= 0 || BpmOverride.Value > 10000))
            BpmOverride = null;
        TimingModel = ScoreTimingModels.Normalize(TimingModel);

        BackgroundOpacity = Math.Clamp(BackgroundOpacity, 0, 100);
        BackgroundBlur = Math.Clamp(BackgroundBlur, 0, 20);
        BackgroundFit = BackgroundFit is "contain" or "repeat" or "width" ? BackgroundFit : "contain";
        BackgroundOffsetX = Math.Clamp(BackgroundOffsetX, -300, 300);
        BackgroundOffsetY = Math.Clamp(BackgroundOffsetY, -300, 300);

        // 把规范化后的值同步给 ModelState，避免回显时仍显示用户提交的越界值。
        ModelState.SetModelValue(nameof(TimeSignature), TimeSignature, TimeSignature);
        ModelState.SetModelValue(nameof(SlotsPerMeasure), SlotsPerMeasure, SlotsPerMeasure.ToString());

        // 1) 背景图（可选）：新上传的存进 Session，下次不选文件也继续沿用。
        if (BackgroundImage is { Length: > 0 })
        {
            if (BackgroundImage.Length > MaxBackgroundBytes)
            {
                ErrorMessage = "背景图片过大（最大 5MB），已忽略。";
            }
            else if (!IsImageFile(BackgroundImage))
            {
                ErrorMessage = "背景图必须是图片文件（png / jpg 等）。";
            }
            else
            {
                using var ms = new MemoryStream();
                await BackgroundImage.CopyToAsync(ms);
                string contentType = BackgroundImage.ContentType ?? "image/png";
                if (!contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
                    contentType = "image/png";

                string dataUrl = $"data:{contentType};base64,{Convert.ToBase64String(ms.ToArray())}";
                HttpContext.Session.SetString(BackgroundImageKey, dataUrl);
            }
        }

        // 2) 乐谱内容：新上传 > 粘贴文本 > 上次保存在 Session 的内容
        string? content = null;
        string? scoreName = null;

        if (ScoreFile is { Length: > 0 })
        {
            if (IsImageFile(ScoreFile))
            {
                ErrorMessage = $"不支持图片文件「{ScoreFile.FileName}」：请上传 Sky Studio 导出的 .txt 或 .json 乐谱文件（图片不能转换成谱子）。";
            }
            else if (!IsSupportedScoreFile(ScoreFile))
            {
                ErrorMessage = $"不支持的文件类型「{ScoreFile.FileName}」：请上传 Sky Studio 导出的 .txt 或 .json 乐谱文件。";
            }
            else
            {
                content = await ReadTextAsync(ScoreFile.OpenReadStream());
                scoreName = Path.GetFileName(ScoreFile.FileName);
            }
        }
        else if (!string.IsNullOrWhiteSpace(RawJsonInput))
        {
            content = RawJsonInput;
            scoreName = "粘贴的 JSON";
        }
        else
        {
            content = HttpContext.Session.GetString(ScoreContentKey);
            scoreName = HttpContext.Session.GetString(ScoreNameKey);
        }

        if (string.IsNullOrWhiteSpace(content))
        {
            if (ErrorMessage is null)
                ErrorMessage = "请上传乐谱文件或粘贴 JSON 内容。";
            LoadRetainedState();
            SheetBackgroundStyle = BuildSheetStyle();
            return Page();
        }

        string? previousContent = HttpContext.Session.GetString(ScoreContentKey);
        string? previousAutoKeySignature = HttpContext.Session.GetString(AutoKeySignatureKey);

        // 保留本次乐谱，方便改拍号/颜色后再生成而无需重新上传。
        HttpContext.Session.SetString(ScoreContentKey, content);
        HttpContext.Session.SetString(ScoreNameKey, scoreName ?? "未命名乐谱");

        TryBuildSheet(content, scoreName);
        ApplyDetectedKeySignature(content, previousContent, previousAutoKeySignature);

        // 用户点击了「添加到乐谱」：站长直接归入我的乐谱，游客必须填写名称后归入游客乐谱。
        bool wantsAddToLibrary = Request.HasFormContentType &&
            string.Equals(Request.Form["AddToLibrary"].ToString(), "1", StringComparison.Ordinal);
        if (wantsAddToLibrary && !IsOwner && GuestBuiltInEdit)
        {
            ErrorMessage = "内置《诀别书》可以调整排版，但不能上传到乐谱。";
        }
        if (wantsAddToLibrary && Sheet is not null && string.IsNullOrEmpty(ErrorMessage))
        {
            bool isOwner = IsOwner;
            string contributorName = isOwner ? "站长" : (Request.Form["ContributorName"].ToString() ?? "").Trim();
            if (!isOwner && string.IsNullOrWhiteSpace(contributorName))
            {
                ErrorMessage = "游客添加乐谱需要先填写名称。";
            }
            else
            {
                if (contributorName.Length > 30) contributorName = contributorName[..30];
                var candidate = new SavedScore
                {
                    Title = Sheet.Title,
                    Author = Sheet.Author,
                    TranscribedBy = Sheet.TranscribedBy,
                    Category = isOwner ? ScoreLibraryRoles.Owner : ScoreLibraryRoles.Guest,
                    ContributorName = contributorName,
                    TimeSignature = TimeSignature,
                    TimeSignatureLabel = TimeSignatureLabel,
                    BpmOverride = BpmOverride,
                    Bpm = Sheet.Bpm,
                    SlotsPerMeasure = SlotsPerMeasure,
                    TimingModel = TimingModel,
                    Measures = Sheet.Measures.Count,
                    MeasuresPerLine = MeasuresPerLine,
                    SheetWidth = SheetWidth,
                    KeySignatureText = KeySignatureText,
                    NightMode = NightMode,
                    IncludeGuides = IncludeGuides,
                    MelodyColor = MelodyColor,
                    ChordColor = ChordColor,
                    BackgroundImage = HttpContext.Session.GetString(BackgroundImageKey) ?? "",
                    BackgroundOpacity = BackgroundOpacity,
                    BackgroundBlur = BackgroundBlur,
                    BackgroundFit = BackgroundFit,
                    BackgroundOffsetX = BackgroundOffsetX,
                    BackgroundOffsetY = BackgroundOffsetY,
                    RawScore = content
                };
                if (isOwner && !string.IsNullOrWhiteSpace(EditingScoreId))
                {
                    var updated = _scoreLibrary.Update(EditingScoreId, candidate);
                    if (updated is not null)
                    {
                        TempData["LibraryToast"] = "已保存乐谱修改。";
                        return RedirectToPage("/Scores");
                    }
                }
                _scoreLibrary.Add(candidate);
                TempData["LibraryToast"] = isOwner
                    ? "已添加到「我的乐谱」，所有访客都能在乐谱页看到。"
                    : "已添加到「游客乐谱」。";
                return RedirectToPage("/Scores");
            }
        }

        LoadRetainedState();
        SheetBackgroundStyle = BuildSheetStyle();
        return Page();
    }

    // “清除乐谱”按钮：同时清掉 Session 里保留的乐谱。
    public IActionResult OnPostClearScore()
    {
        HttpContext.Session.Remove(ScoreContentKey);
        HttpContext.Session.Remove(ScoreNameKey);
        HttpContext.Session.Remove(AutoKeySignatureKey);
        return RedirectToPage();
    }

    // “清除背景图”按钮：清掉 Session 里保留的背景图。
    public IActionResult OnPostClearBackground()
    {
        HttpContext.Session.Remove(BackgroundImageKey);
        return RedirectToPage();
    }

    private void LoadRetainedState()
    {
        RetainedScoreName = HttpContext.Session.GetString(ScoreNameKey);
        HasRetainedBackground = !string.IsNullOrEmpty(HttpContext.Session.GetString(BackgroundImageKey));
    }

    /// <summary>
    /// 上传带 pitchLevel 的 Sky Studio 文件时，将默认的 C 调标注自动改为实际调号。
    /// 用户手动改过的标注会保留；换用另一份自动标注的乐谱时再重新识别。
    /// </summary>
    private void ApplyDetectedKeySignature(string content, string? previousContent, string? previousAutoKeySignature)
    {
        if (Sheet is null || string.IsNullOrWhiteSpace(Sheet.SuggestedKeySignatureText)) return;

        string posted = (KeySignatureText ?? "").Trim();
        bool isAutomatic = string.IsNullOrWhiteSpace(posted)
            || string.Equals(posted, previousAutoKeySignature, StringComparison.Ordinal)
            || (previousAutoKeySignature is null
                && string.Equals(posted, "1 = C", StringComparison.Ordinal)
                && !string.Equals(content, previousContent, StringComparison.Ordinal));
        if (isAutomatic)
        {
            KeySignatureText = Sheet.SuggestedKeySignatureText;
            ModelState.SetModelValue(nameof(KeySignatureText), KeySignatureText, KeySignatureText);
        }

        HttpContext.Session.SetString(AutoKeySignatureKey, Sheet.SuggestedKeySignatureText);
    }

    private string BuildSheetStyle()
    {
        var sb = new StringBuilder();

        string? dataUrl = HttpContext.Session.GetString(BackgroundImageKey);
        if (!string.IsNullOrEmpty(dataUrl))
        {
            // 背景图放到 .sheet-paper::before 这一层，才能单独控制透明度/模糊而不影响文字。
            sb.Append("--bg-image:url('").Append(dataUrl).Append("');");
            sb.Append("--bg-opacity:").Append((BackgroundOpacity / 100.0).ToString("0.###", CultureInfo.InvariantCulture)).Append(';');
            sb.Append("--bg-blur:").Append(BackgroundBlur).Append("px;");
            switch (BackgroundFit)
            {
                case "repeat":
                    // 先按 contain 把整张图完整显示，再以同样大小反复平铺填满谱面。
                    sb.Append("--bg-size:contain;");
                    sb.Append("--bg-repeat:repeat;");
                    break;
                case "width":
                    // 横向填充：宽度撑满谱面，高度按比例，从顶部开始显示。
                    sb.Append("--bg-size:100% auto;");
                    sb.Append("--bg-repeat:no-repeat;");
                    break;
                default:
                    sb.Append("--bg-size:").Append(BackgroundFit).Append(';');
                    sb.Append("--bg-repeat:no-repeat;");
                    break;
            }

            // 背景图位置：默认居中（width 模式默认顶部居中），再加上用户设置的横/纵偏移。
            string xPos = BackgroundOffsetX == 0
                ? "50%"
                : BackgroundOffsetX > 0 ? $"calc(50% + {BackgroundOffsetX}px)" : $"calc(50% - {-BackgroundOffsetX}px)";
            string yBase = BackgroundFit == "width" ? "0%" : "50%";
            string yPos = BackgroundOffsetY == 0
                ? yBase
                : BackgroundOffsetY > 0 ? $"calc({yBase} + {BackgroundOffsetY}px)" : $"calc({yBase} - {-BackgroundOffsetY}px)";
            sb.Append("--bg-position:").Append(xPos).Append(' ').Append(yPos).Append(';');
        }

        // 主旋律 / 和弦颜色：只在用户自定义了颜色时才写内联变量，否则用夜间模式的默认配色。
        string melody = NormalizeColor(MelodyColor, "#111111");
        if (!melody.Equals("#111111", StringComparison.OrdinalIgnoreCase))
            sb.Append("--melody-color:").Append(melody).Append(';');

        string chord = NormalizeColor(ChordColor, "#d97706");
        if (!chord.Equals("#d97706", StringComparison.OrdinalIgnoreCase))
            sb.Append("--acc-color:").Append(chord).Append(';');

        return sb.ToString();
    }

    private void NormalizeTimeSignatureSelection()
    {
        bool wideThreeFour = string.Equals(TimeSignature, WideThreeFourSignature, StringComparison.OrdinalIgnoreCase);
        int timeNumerator = 4;
        int timeDenominator = 4;
        if (!wideThreeFour && !TryParseTimeSignature(TimeSignature, out timeNumerator, out timeDenominator))
        {
            timeNumerator = 4;
            timeDenominator = 4;
        }
        if (wideThreeFour)
        {
            timeNumerator = 3;
            timeDenominator = 4;
        }
        else
        {
            TimeSignature = $"{timeNumerator}/{timeDenominator}";
        }

        // 普通拍号每小节格数 = 拍数 × 2（4/4 → 8、3/4 → 6、2/4 → 4、3/8 → 6、8/8 → 16）。
        // 宽版 3/4 使用每拍 4 格（每小节 12 格）。
        SlotsPerMeasure = wideThreeFour ? 12 : Math.Max(1, timeNumerator * 2);
    }

    private void TryBuildSheet(string content, string? scoreName)
    {
        try
        {
            int timeNumerator = 4;
            int timeDenominator = 4;
            if (TimeSignature == WideThreeFourSignature)
            {
                timeNumerator = 3;
                timeDenominator = 4;
            }
            else if (!TryParseTimeSignature(TimeSignature, out timeNumerator, out timeDenominator))
            {
                timeNumerator = 4;
                timeDenominator = 4;
            }

            var converter = new SkyScoreConverter();
            // ABC1/5 文本格式的头部没有歌名，用上传的文件名当标题（粘贴文本时不套用“粘贴的 JSON”）。
            string? fallbackTitle = string.IsNullOrWhiteSpace(scoreName) || scoreName == "粘贴的 JSON"
                ? null
                : Path.GetFileNameWithoutExtension(scoreName);
            Sheet = converter.ParseToSheet(content, 1.0, timeNumerator, SlotsPerMeasure, timeDenominator, fallbackTitle, BpmOverride, TimingModel);
            if (!string.IsNullOrWhiteSpace(ScoreTitleOverride))
                Sheet.Title = ScoreTitleOverride.Trim();
            // 最后一行不足 MeasuresPerLine 时用空小节补齐，让最后一行也是四个小节位置。
            var rows = Sheet.Measures.Chunk(MeasuresPerLine).Select(c => c.ToList()).ToList();
            if (rows.Count > 0 && rows[^1].Count < MeasuresPerLine)
            {
                while (rows[^1].Count < MeasuresPerLine)
                    rows[^1].Add(new ScoreMeasure());
            }
            MeasureRows = rows;
        }
        catch (JsonException)
        {
            ErrorMessage = "解析失败：内容不是有效的 Sky Studio 乐谱（支持 JSON、加密 JSON 和 ABC1/5 文本）。请确认上传的是 Sky Studio 导出的 .txt / .json 文件。";
        }
        catch (Exception ex)
        {
            ErrorMessage = $"解析失败：{ex.Message}";
        }
    }

    private static string NormalizeColor(string? color, string fallback)
    {
        if (!string.IsNullOrWhiteSpace(color) &&
            Regex.IsMatch(color.Trim(), "^#[0-9a-fA-F]{3,8}$"))
            return color.Trim();

        return fallback;
    }

    /// <summary>解析 "分子/分母" 拍号（如 4/4、6/8、8/8）。分母需能整除 16。</summary>
    private static bool TryParseTimeSignature(string? value, out int numerator, out int denominator)
    {
        numerator = 4;
        denominator = 4;
        if (string.IsNullOrWhiteSpace(value)) return false;

        string[] parts = value.Trim().Split('/');
        if (parts.Length != 2) return false;

        if (!int.TryParse(parts[0].Trim(), out int n) || !int.TryParse(parts[1].Trim(), out int d))
            return false;

        // 只保留 2/4、3/4、4/4、3/8、8/8；3/4-wide 在 OnPostAsync 中单独识别。
        if ((n, d) is not ((2, 4) or (3, 4) or (4, 4) or (3, 8) or (8, 8))) return false;

        numerator = n;
        denominator = d;
        return true;
    }

    private static bool IsImageFile(IFormFile file)
    {
        if ((file.ContentType ?? "").StartsWith("image/", StringComparison.OrdinalIgnoreCase))
            return true;

        string ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        return ext is ".jpg" or ".jpeg" or ".png" or ".gif" or ".webp" or ".bmp"
            or ".svg" or ".ico" or ".tif" or ".tiff" or ".heic" or ".avif";
    }

    private static bool IsSupportedScoreFile(IFormFile file)
    {
        string ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (ext is ".txt" or ".json") return true;

        string contentType = file.ContentType ?? "";
        return contentType.StartsWith("text/", StringComparison.OrdinalIgnoreCase)
            || contentType.Contains("json", StringComparison.OrdinalIgnoreCase);
    }

    // 显式识别 UTF-16 LE / UTF-16 BE / UTF-8 BOM，兼容 Sky Studio 导出的 UTF-16 txt。
    private static async Task<string> ReadTextAsync(Stream stream)
    {
        using var ms = new MemoryStream();
        await stream.CopyToAsync(ms);
        byte[] bytes = ms.ToArray();

        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);

        return Encoding.UTF8.GetString(bytes);
    }
}
