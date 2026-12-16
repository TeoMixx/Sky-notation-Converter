using System.Text.Json;

namespace SkyJianpuConverter; // 如你的项目名是中文，请改成对应命名空间

public class ScoreColumn
{
    public string Melody { get; set; } = "";
    public List<string> Accompaniment { get; set; } = new();
    public string Lyric { get; set; } = "";
}

public class ScoreMeasure
{
    public int Index { get; set; }
    public List<ScoreColumn> Columns { get; set; } = new();
}

public class ParsedScoreSheet
{
    public string Title { get; set; } = "未命名";
    public string Author { get; set; } = "";
    public string TranscribedBy { get; set; } = "";
    public double Bpm { get; set; } = 120;
    public int BeatsPerMeasure { get; set; } = 4;
    public List<ScoreMeasure> Measures { get; set; } = new();
}

public class SkyScoreConverter
{
    // 15 键映射：返回 (音高权重用于排序高低音, 显示符号)
    private static readonly Dictionary<int, (int PitchRank, string Symbol)> KeyMap = new()
    {
        [0] = (1, "5."),
        [1] = (2, "6."),
        [2] = (3, "7."),
        [3] = (4, "1."),
        [4] = (5, "2."),
        [5] = (6, "3"),
        [6] = (7, "4"),
        [7] = (8, "5"),
        [8] = (9, "6"),
        [9] = (10, "7"),
        [10] = (11, "1̇"),
        [11] = (12, "2̇"),
        [12] = (13, "3̇"),
        [13] = (14, "4̇"),
        [14] = (15, "5̇")
    };

    public ParsedScoreSheet ParseToSheet(string rawJson, double beatScale = 1.0, int beatsPerMeasure = 4)
    {
        var sheet = new ParsedScoreSheet
        {
            BeatsPerMeasure = Math.Max(1, beatsPerMeasure)
        };

        using var doc = JsonDocument.Parse(rawJson);
        JsonElement song = doc.RootElement.ValueKind == JsonValueKind.Array
            ? doc.RootElement.EnumerateArray().FirstOrDefault()
            : doc.RootElement;

        if (song.ValueKind != JsonValueKind.Object)
            return sheet;

        sheet.Title = GetString(song, "name", "未命名");
        sheet.Author = GetString(song, "author", "");
        sheet.TranscribedBy = GetString(song, "transcribedBy", "");
        sheet.Bpm = song.TryGetProperty("bpm", out var bpmProp) && bpmProp.TryGetDouble(out var b) && b > 0
            ? b
            : 120.0;

        if (!song.TryGetProperty("songNotes", out var notesProp) || notesProp.ValueKind != JsonValueKind.Array)
            return sheet;

        var grouped = new SortedDictionary<double, List<(int Rank, string Symbol)>>();
        foreach (var note in notesProp.EnumerateArray())
        {
            double time = note.TryGetProperty("time", out var tProp) && tProp.TryGetDouble(out var tVal) ? tVal : 0.0;
            string keyStr = GetString(note, "key", "");
            int? idx = ParseKeyIndex(keyStr);
            if (idx.HasValue && KeyMap.TryGetValue(idx.Value, out var info))
            {
                if (!grouped.TryGetValue(time, out var list))
                {
                    list = new List<(int, string)>();
                    grouped[time] = list;
                }
                if (!list.Any(x => x.Symbol == info.Symbol))
                    list.Add(info);
            }
        }

        if (grouped.Count == 0)
            return sheet;

        double msPerBeat = (60000.0 / sheet.Bpm) * beatScale;
        double startTime = grouped.Keys.First();

        var allColumns = new List<(double BeatPos, ScoreColumn Col)>();
        foreach (var (time, notes) in grouped)
        {
            var ordered = notes.OrderByDescending(x => x.Rank).ToList();
            string melody = ordered[0].Symbol;
            var acc = ordered.Skip(1).OrderBy(x => x.Rank).Select(x => x.Symbol).ToList();

            double beatPos = Math.Max(0.0, (time - startTime) / msPerBeat);
            allColumns.Add((beatPos, new ScoreColumn
            {
                Melody = melody,
                Accompaniment = acc
            }));
        }

        // 按每小节拍数分组
        var measureBuckets = new SortedDictionary<int, List<ScoreColumn>>();
        foreach (var item in allColumns)
        {
            int measureIdx = (int)Math.Floor(item.BeatPos / sheet.BeatsPerMeasure);
            if (!measureBuckets.TryGetValue(measureIdx, out var cols))
            {
                cols = new List<ScoreColumn>();
                measureBuckets[measureIdx] = cols;
            }
            cols.Add(item.Col);
        }

        foreach (var (idx, cols) in measureBuckets)
        {
            sheet.Measures.Add(new ScoreMeasure
            {
                Index = idx + 1,
                Columns = cols
            });
        }

        return sheet;
    }

    private static string GetString(JsonElement obj, string propName, string fallback)
    {
        return obj.TryGetProperty(propName, out var p) && p.ValueKind == JsonValueKind.String
            ? (p.GetString() ?? fallback)
            : fallback;
    }

    private static int? ParseKeyIndex(string keyStr)
    {
        if (string.IsNullOrWhiteSpace(keyStr)) return null;
        int idx = keyStr.IndexOf("Key", StringComparison.OrdinalIgnoreCase);
        if (idx < 0) return null;
        return int.TryParse(keyStr[(idx + 3)..].Trim(), out int val) ? val : null;
    }
}