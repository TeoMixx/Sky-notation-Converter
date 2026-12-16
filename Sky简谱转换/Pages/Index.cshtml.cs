using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace SkyJianpuConverter.Pages; // 如你的项目名是中文，请改成对应命名空间

public class IndexModel : PageModel
{
    [BindProperty]
    public string? RawJsonInput { get; set; }

    [BindProperty]
    public IFormFile? ScoreFile { get; set; }

    [BindProperty]
    public double BeatScale { get; set; } = 1.0;

    [BindProperty]
    public int BeatsPerMeasure { get; set; } = 4;

    [BindProperty]
    public string KeySignatureText { get; set; } = "1 = C";

    public ParsedScoreSheet? Sheet { get; set; }
    public string? ErrorMessage { get; set; }

    public void OnGet() { }

    public async Task<IActionResult> OnPostAsync()
    {
        string? content = RawJsonInput;
        if (ScoreFile is { Length: > 0 })
        {
            using var reader = new StreamReader(ScoreFile.OpenReadStream(), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            content = await reader.ReadToEndAsync();
        }

        if (string.IsNullOrWhiteSpace(content))
        {
            ErrorMessage = "请上传乐谱文件或粘贴 JSON 内容。";
            return Page();
        }

        try
        {
            var converter = new SkyScoreConverter();
            Sheet = converter.ParseToSheet(content, BeatScale, BeatsPerMeasure);
        }
        catch (Exception ex)
        {
            ErrorMessage = $"解析失败：{ex.Message}";
        }

        return Page();
    }
}