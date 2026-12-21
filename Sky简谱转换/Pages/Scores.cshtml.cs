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
