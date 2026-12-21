using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Configuration;

namespace Sky简谱转换.Pages;

public class ScoresModel : PageModel
{
    private readonly ScoreLibraryStore _scoreLibrary;
    private readonly IConfiguration _configuration;

    public ScoresModel(ScoreLibraryStore scoreLibrary, IConfiguration configuration)
    {
        _scoreLibrary = scoreLibrary;
        _configuration = configuration;
    }

    public bool IsOwner => ScoreLibraryAccess.IsOwner(HttpContext, _configuration);
    public List<SavedScore> OwnerScores { get; private set; } = new();
    public List<SavedScore> GuestScores { get; private set; } = new();
    public string? Notice { get; private set; }
    public string? LoginError { get; private set; }

    public IActionResult OnGet(string? ownerKey = null)
    {
        if (!string.IsNullOrWhiteSpace(ownerKey))
        {
            if (ScoreLibraryAccess.IsValidOwnerKey(ownerKey, _configuration))
            {
                ScoreLibraryAccess.SignIn(HttpContext, _configuration);
                return RedirectToPage();
            }
            LoginError = "站长口令不正确。";
        }

        if (Request.Query["login"] == "failed")
            LoginError = "站长口令不正确。";

        if (TempData["LibraryToast"] is string toast)
            Notice = toast;
        if (Request.Query["logout"] == "1")
            Notice = "已退出站长模式。";

        LoadScores();
        return Page();
    }

    public IActionResult OnPostOwnerLogin(string? ownerKey)
    {
        if (ScoreLibraryAccess.IsValidOwnerKey(ownerKey, _configuration))
        {
            ScoreLibraryAccess.SignIn(HttpContext, _configuration);
            return RedirectToPage();
        }
        return RedirectToPage(new { login = "failed" });
    }

    public IActionResult OnPostOwnerLogout()
    {
        ScoreLibraryAccess.SignOut(HttpContext);
        return RedirectToPage(new { logout = "1" });
    }

    public IActionResult OnPostDelete(string? id)
    {
        if (!IsOwner) return Forbid();

        var existing = _scoreLibrary.Find(id);
        if (_scoreLibrary.Remove(id))
        {
            TempData["LibraryToast"] = string.IsNullOrWhiteSpace(existing?.Title)
                ? "已删除乐谱。"
                : $"已删除乐谱「{existing.Title}」。";
        }
        else
        {
            TempData["LibraryToast"] = "无法删除：找不到该乐谱，或它是内置示例。";
        }
        return RedirectToPage();
    }

    public IActionResult OnPostAddCardBadge(string? id, string? badgeText)
    {
        if (!IsOwner) return Forbid();
        var badge = (badgeText ?? "").Trim();
        var existing = _scoreLibrary.Find(id);
        if (existing is null)
        {
            TempData["LibraryToast"] = "找不到该乐谱。";
            return RedirectToPage();
        }
        if (badge.Length == 0 || badge.Length > 20)
        {
            TempData["LibraryToast"] = "标签需要填写 1–20 个字。";
            return RedirectToPage();
        }
        if (GetCardBadges(existing).Any(b => string.Equals(b, badge, StringComparison.OrdinalIgnoreCase)))
        {
            TempData["LibraryToast"] = "这个标签已经存在。";
            return RedirectToPage();
        }
        _scoreLibrary.AddCardBadge(id, badge);
        TempData["LibraryToast"] = $"已添加标签「{badge}」。";
        return RedirectToPage();
    }

    public IActionResult OnPostRemoveCardBadge(string? id, string? badgeText)
    {
        if (!IsOwner) return Forbid();
        var badge = (badgeText ?? "").Trim();
        if (badge.Length == 0 || _scoreLibrary.Find(id) is null)
        {
            TempData["LibraryToast"] = "找不到要删除的标签。";
            return RedirectToPage();
        }
        _scoreLibrary.RemoveCardBadge(id, badge);
        TempData["LibraryToast"] = $"已删除标签「{badge}」。";
        return RedirectToPage();
    }

    /// <summary>返回当前访问者在卡片上应该看到的标签（含站长自定义标签和隐藏设置）。</summary>
    public List<string> GetCardBadges(SavedScore score)
    {
        var defaults = new List<string>();
        if (score.Category == ScoreLibraryRoles.Owner)
            defaults.Add(score.IsBuiltIn ? "站长内置" : "站长添加");
        else
            defaults.Add("游客");
        if (!string.IsNullOrWhiteSpace(score.BackgroundImage) && score.BackgroundOpacity > 0)
            defaults.Add("含背景图");
        if (score.IsBuiltIn || IsOwner)
            defaults.Add("可自定义");

        var hidden = score.HiddenBadges ?? new List<string>();
        var result = new List<string>();
        foreach (var badge in defaults)
        {
            if (!hidden.Any(h => string.Equals(h, badge, StringComparison.OrdinalIgnoreCase)))
                result.Add(badge);
        }
        foreach (var rawBadge in score.CustomBadges ?? new List<string>())
        {
            var badge = rawBadge.Trim();
            if (badge.Length == 0 || hidden.Any(h => string.Equals(h, badge, StringComparison.OrdinalIgnoreCase))) continue;
            if (result.Any(b => string.Equals(b, badge, StringComparison.OrdinalIgnoreCase))) continue;
            result.Add(badge);
        }
        return result;
    }

    /// <summary>按标签文字返回仅影响字体颜色的 CSS 类。</summary>
    public string GetBadgeColorClass(string badge)
    {
        var text = (badge ?? "").Trim();
        if (text.StartsWith("站长", StringComparison.Ordinal)) return "score-badge-owner";
        if (text.Contains("中等", StringComparison.Ordinal)) return "score-badge-medium";
        if (text.Contains("简单", StringComparison.Ordinal)) return "score-badge-easy";
        if (text.Contains("极难", StringComparison.Ordinal)) return "score-badge-extreme";
        if (text.Contains("困难", StringComparison.Ordinal)) return "score-badge-hard";
        return "";
    }

    private void LoadScores()
    {
        var all = _scoreLibrary.GetAll();
        OwnerScores = all
            .Where(s => s.Category == ScoreLibraryRoles.Owner)
            .OrderByDescending(s => s.IsBuiltIn)
            .ThenByDescending(s => s.CreatedAtUtc)
            .ToList();
        GuestScores = all
            .Where(s => s.Category == ScoreLibraryRoles.Guest)
            .OrderByDescending(s => s.CreatedAtUtc)
            .ToList();
    }
}
