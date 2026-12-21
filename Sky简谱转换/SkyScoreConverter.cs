using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Sky简谱转换;

/// <summary>谱面时间对齐模型。已保存乐谱会记录自己的模型，后续新增算法不影响旧谱。</summary>
public static class ScoreTimingModels
{
    /// <summary>旧版行为：优先从整数时间戳的 GCD 推断时间格，否则按 BPM 向下取整。</summary>
    public const string Auto = "grid";
    /// <summary>按 BPM 换算后四舍五入到最近拍位。</summary>
    public const string Round = "round";
    /// <summary>按 BPM 换算后向下取整到拍位。</summary>
    public const string Floor = "floor";

    public static string Normalize(string? value)
    {
        return (value ?? "").Trim().ToLowerInvariant() switch
        {
            Round => Round,
            Floor => Floor,
            _ => Auto
        };
    }
}

/// <summary>
/// 简谱中的单个音：数字（1–7）+ 八度层级。
/// 光遇 15 键的八度显示约定：低音 1~7 不带点，中音 1~7 上方 1 个点，高音 1 上方 2 个点。
/// </summary>
public class JianpuNote
{
    public string Pitch { get; }
    /// <summary>-1 = 低音, 0 = 中音, +1 = 高音。</summary>
    public int Octave { get; }
    /// <summary>整体音高排序权重，越大音越高。</summary>
    public int Rank { get; }

    /// <summary>C 大调下的 MIDI 音高，供浏览器合成播放使用。</summary>
    public int Midi { get; }

    /// <summary>数字上方小点的个数：低音 0 个，中音 1 个，高音 2 个。</summary>
    public int Dots => Math.Max(0, Octave + 1);

    public string DotClass => Dots == 1 ? "dot1" : Dots >= 2 ? "dot2" : "";

    public JianpuNote(string pitch, int octave)
    {
        Pitch = pitch;
        Octave = octave;
        Rank = int.TryParse(pitch, out var p) ? (octave + 1) * 7 + p : 0;
        int degree = int.TryParse(pitch, out var d) && d >= 1 && d <= 7 ? d : 1;
        int semitone = degree switch
        {
            1 => 0,
            2 => 2,
            3 => 4,
            4 => 5,
            5 => 7,
            6 => 9,
            _ => 11
        };
        Midi = 60 + (octave + 1) * 12 + semitone;
    }
}

public class ScoreColumn
{
    /// <summary>主旋律音；和弦列可以没有主旋律，所以允许为 null。</summary>
    public JianpuNote? Melody { get; set; }
    public List<JianpuNote> Accompaniment { get; set; } = new();
    public string Lyric { get; set; } = "";
    /// <summary>该列在小节内的格子序号（0 = 第一格）。</summary>
    public int Slot { get; set; }

    /// <summary>相对第一个音符的原始时间（毫秒），供播放时精确计算 32 分音符等细分节奏。</summary>
    public double TimeMs { get; set; }

    /// <summary>小节内的原始 bit 偏移；同一格里先后发生的多个音按它排序。</summary>
    public int Order { get; set; }

    /// <summary>这个音是否属于一串 32 分音符（视图里会缩小字号显示）。</summary>
    public bool IsThirtySecond { get; set; }

    /// <summary>所属那串连续 32 分音符共有几个音（普通音符为 0）。</summary>
    public int ThirtySecondGroupSize { get; set; }

    /// <summary>在这个 32 分音符串里的序号（从 0 开始）。</summary>
    public int ThirtySecondPosition { get; set; }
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
    public int BitsPerPage { get; set; }
    public int BeatsPerMeasure { get; set; } = 4;
    public int BeatUnit { get; set; } = 4;
    public int SlotsPerMeasure { get; set; } = 16;
    /// <summary>实际每个时间格的毫秒数，优先由时间戳的整数网格推断。</summary>
    public double MillisecondsPerBit { get; set; }
    /// <summary>Sky Studio 的调号半音数（0 = C，8 = A♭）。</summary>
    public int? PitchLevel { get; set; }
    /// <summary>由 pitchLevel 推导的调号标注；没有该字段时为空。</summary>
    public string SuggestedKeySignatureText { get; set; } = "";
    public List<ScoreMeasure> Measures { get; set; } = new();
}

public class SkyScoreConverter
{
    // 光遇 15 键 → 简谱（通用约定：低音 1~7｜中音 1~7｜高音 1）。
    private static readonly Dictionary<int, JianpuNote> KeyMap = new()
    {
        [0] = new JianpuNote("1", -1),
        [1] = new JianpuNote("2", -1),
        [2] = new JianpuNote("3", -1),
        [3] = new JianpuNote("4", -1),
        [4] = new JianpuNote("5", -1),
        [5] = new JianpuNote("6", -1),
        [6] = new JianpuNote("7", -1),
        [7] = new JianpuNote("1", 0),
        [8] = new JianpuNote("2", 0),
        [9] = new JianpuNote("3", 0),
        [10] = new JianpuNote("4", 0),
        [11] = new JianpuNote("5", 0),
        [12] = new JianpuNote("6", 0),
        [13] = new JianpuNote("7", 0),
        [14] = new JianpuNote("1", 1)
    };

    /// <param name="beatScale">整体时间缩放倍率（默认 1.0）。</param>
    /// <param name="beatsPerMeasure">拍号分子，如 4/4 → 4、6/8 → 6。</param>
    /// <param name="slotsPerMeasure">每小节显示多少格（用户可自定义，默认 16）。</param>
    /// <param name="beatUnit">拍号分母，如 4/4 → 4、6/8 → 8。一小节的 bit 数 = 分子 × 16 ÷ 分母。</param>
    public ParsedScoreSheet ParseToSheet(string rawJson, double beatScale = 1.0, int beatsPerMeasure = 4, int slotsPerMeasure = 16, int beatUnit = 4, string? fallbackTitle = null, double? bpmOverride = null, string? timingModel = null)
    {
        beatsPerMeasure = Math.Clamp(beatsPerMeasure, 1, 32);
        beatUnit = Math.Clamp(beatUnit, 1, 32);
        slotsPerMeasure = Math.Clamp(slotsPerMeasure, 1, 64);

        var sheet = new ParsedScoreSheet
        {
            BeatsPerMeasure = beatsPerMeasure,
            BeatUnit = beatUnit,
            SlotsPerMeasure = slotsPerMeasure
        };

        // Sky Studio 的 ABC1/5 文本格式（第一行 <DontCopyThisLine>，第二行是 A1..C5 和 . 的格子）
        // 先转换成等价的 Sky Studio JSON 再走同一条解析流程。
        string text = rawJson.TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
        if (text.StartsWith("<DontCopyThisLine>", StringComparison.Ordinal))
            text = ConvertAbcToJson(text, fallbackTitle);

        using var doc = JsonDocument.Parse(text);
        JsonElement song = doc.RootElement.ValueKind == JsonValueKind.Array
            ? doc.RootElement.EnumerateArray().FirstOrDefault()
            : doc.RootElement;

        if (song.ValueKind != JsonValueKind.Object)
            return sheet;

        sheet.Title = GetString(song, "name", "未命名").Trim().TrimEnd('。').Trim();
        if (string.IsNullOrWhiteSpace(sheet.Title)) sheet.Title = "未命名";
        sheet.Author = GetString(song, "author", "");
        sheet.TranscribedBy = GetString(song, "transcribedBy", "");
        double sourceBpm = song.TryGetProperty("bpm", out var bpmProp) && bpmProp.TryGetDouble(out var b) && b > 0
            ? b
            : 120.0;
        sheet.Bpm = sourceBpm;
        if (bpmOverride.HasValue && double.IsFinite(bpmOverride.Value) && bpmOverride.Value > 0)
            sheet.Bpm = bpmOverride.Value;
        if (song.TryGetProperty("pitchLevel", out var pitchLevelProp) && pitchLevelProp.TryGetInt32(out int pitchLevel))
        {
            sheet.PitchLevel = pitchLevel;
            sheet.SuggestedKeySignatureText = SuggestKeySignature(pitchLevel);
        }
        sheet.BitsPerPage = song.TryGetProperty("bitsPerPage", out var bitsProp) && bitsProp.TryGetInt32(out var bits) && bits > 0
            ? bits
            : 0;

        JsonElement notesProp;
        bool hasNotes = song.TryGetProperty("songNotes", out var rawNotesProp) && rawNotesProp.ValueKind == JsonValueKind.Array;
        if (hasNotes && rawNotesProp.GetArrayLength() > 0 && rawNotesProp[0].ValueKind == JsonValueKind.Number)
        {
            // Sky Studio 加密谱：songNotes 是一串数字，解密后才是 [{time,key},...] 的 JSON。
            string decryptedJson;
            try
            {
                decryptedJson = DecryptSongNotes(rawNotesProp);
            }
            catch (Exception ex)
            {
                throw new FormatException("加密乐谱解密失败：" + ex.Message);
            }

            using var decryptedDoc = JsonDocument.Parse(decryptedJson);
            notesProp = decryptedDoc.RootElement.Clone();
            hasNotes = notesProp.ValueKind == JsonValueKind.Array;
        }
        else
        {
            notesProp = rawNotesProp;
        }

        if (!hasNotes)
            return sheet;

        // 按同一时间点聚成一列（和弦）。
        var grouped = new SortedDictionary<double, List<(JianpuNote Note, bool? IsMelody)>>();
        foreach (var note in notesProp.EnumerateArray())
        {
            double time = note.TryGetProperty("time", out var tProp) && tProp.TryGetDouble(out var tVal) ? tVal : 0.0;
            string keyStr = GetString(note, "key", "");
            int? idx = ParseKeyIndex(keyStr);
            if (idx.HasValue && KeyMap.TryGetValue(idx.Value, out var info))
            {
                if (!grouped.TryGetValue(time, out var list))
                {
                    list = new List<(JianpuNote Note, bool? IsMelody)>();
                    grouped[time] = list;
                }
                bool? isMelody = null;
                if (note.TryGetProperty("isMelody", out var melodyProp))
                {
                    if (melodyProp.ValueKind == JsonValueKind.True) isMelody = true;
                    else if (melodyProp.ValueKind == JsonValueKind.False) isMelody = false;
                }
                if (!list.Any(x => x.Note.Pitch == info.Pitch && x.Note.Octave == info.Octave))
                    list.Add((info, isMelody));
            }
        }

        if (grouped.Count == 0)
            return sheet;

        // 模型由每张谱面保存，切换模型不会改变其它已保存乐谱。
        // Auto/Floor 使用旧的向下定位（Auto 还会先尝试整数时间网格）；
        // Round 则把普通音符四舍五入到 BPM 网格的最近拍位。
        string timing = ScoreTimingModels.Normalize(timingModel);
        double metadataMsPerBit = 60000.0 / Math.Max(0.001, sourceBpm);
        double baseMsPerBit = timing == ScoreTimingModels.Auto
            ? InferTimingUnitMs(grouped.Keys, metadataMsPerBit) ?? metadataMsPerBit
            : metadataMsPerBit;
        double msPerBit = baseMsPerBit * (sourceBpm / Math.Max(0.001, sheet.Bpm)) * Math.Max(0.001, beatScale);
        sheet.MillisecondsPerBit = msPerBit;
        // 用户规则：4/4 每小节 8 个数字（含休止），3/4 → 6，2/4 → 4，8/8 → 16，8/4 → 16。
        // 每个“数字格”对应 1 个原始 bit（十六分音符位），所以一小节的 bit 数 = slotsPerMeasure。
        // 空着的 bit 位显示为休止（空白格）。
        int measureBits = Math.Max(1, slotsPerMeasure);
        sheet.BitsPerPage = measureBits;
        double startTime = grouped.Keys.First();

        // 先找出连续的 32 分音符（相邻时间差约 0.5 bit），只给它们打标记。
        var groupedItems = grouped.ToList();
        var isThirtySecond = new bool[groupedItems.Count];
        var thirtySecondGroupSize = new int[groupedItems.Count];
        var thirtySecondPosition = new int[groupedItems.Count];
        for (int i = 0; i < groupedItems.Count; )
        {
            int runEnd = i;
            while (runEnd + 1 < groupedItems.Count)
            {
                double gap = (groupedItems[runEnd + 1].Key - groupedItems[runEnd].Key) / msPerBit;
                if (Math.Abs(gap - 0.5) > 0.15) break;
                runEnd++;
            }
            if (runEnd > i)
            {
                int runSize = runEnd - i + 1;
                for (int k = i; k <= runEnd; k++)
                {
                    isThirtySecond[k] = true;
                    thirtySecondGroupSize[k] = runSize;
                    thirtySecondPosition[k] = k - i;
                }
            }
            i = runEnd + 1;
        }

        // Auto/Floor 保持原先的 floor + 小量浮点修正；Round 对普通音符按最近拍位四舍五入，
        // 32 分音符组仍按 floor 保留半格细分。
        var measureBuckets = new SortedDictionary<int, List<ScoreColumn>>();
        int order = 0;

        for (int i = 0; i < groupedItems.Count; i++)
        {
            double bitPos = Math.Max(0.0, (groupedItems[i].Key - startTime) / msPerBit);
            int bitIndex = timing == ScoreTimingModels.Round && !isThirtySecond[i]
                ? Math.Max(0, (int)Math.Round(bitPos, MidpointRounding.AwayFromZero))
                : Math.Max(0, (int)Math.Floor(bitPos + 0.01));
            int measureIdx = bitIndex / measureBits;
            int bitOffset = bitIndex % measureBits;
            int slot = (int)((long)bitOffset * slotsPerMeasure / measureBits);
            slot = Math.Clamp(slot, 0, slotsPerMeasure - 1);

            double relativeTimeMs = Math.Max(0, groupedItems[i].Key - startTime);
            AddColumn(measureBuckets, measureIdx, slot, groupedItems[i].Value, order++, relativeTimeMs,
                isThirtySecond[i], thirtySecondGroupSize[i], thirtySecondPosition[i]);
        }

        // 补齐中间没有任何音的“空小节”，否则整小节休止会让后面的小节错位。
        int lastMeasureIdx = measureBuckets.Count == 0 ? -1 : measureBuckets.Keys.Last();
        for (int idx = 0; idx <= lastMeasureIdx; idx++)
        {
            var measure = new ScoreMeasure { Index = idx + 1 };
            if (measureBuckets.TryGetValue(idx, out var cols))
            {
                // 同一格里的多个音按原始 bit 偏移（先后顺序）排列。
                measure.Columns = cols
                    .OrderBy(c => c.Slot)
                    .ThenBy(c => c.Order)
                    .ToList();
            }
            sheet.Measures.Add(measure);
        }

        // 32 分音符不合并、不丢，也不顺延：每两个 32 分音符占 1 个 16 分格（并排缩小显示），
        // 3 个 32 分音符会自然分成前一格 2 个 + 后一格 1 个，和上下小节的拍列对齐。
        // 没有音的格就是休止符。
        return sheet;
    }

    private static string GetString(JsonElement obj, string propName, string fallback)
    {
        return obj.TryGetProperty(propName, out var p) && p.ValueKind == JsonValueKind.String
            ? (p.GetString() ?? fallback)
            : fallback;
    }

    /// <summary>
    /// 从已排序的原始时间戳推断最小整数时间格。只接受“GCD 与 BPM 推算值相近（或为其整数倍）”
    /// 的干净网格；手工谱或取整后 GCD 退化成 1ms 的谱面会返回 null，继续使用 BPM。
    /// </summary>
    private static double? InferTimingUnitMs(IEnumerable<double> times, double metadataMsPerBit)
    {
        if (metadataMsPerBit <= 0) return null;

        long previous = 0;
        long gcd = 0;
        bool hasPrevious = false;
        foreach (double rawTime in times)
        {
            double rounded = Math.Round(rawTime);
            if (Math.Abs(rawTime - rounded) > 0.01) return null;
            long time = (long)rounded;
            if (hasPrevious) gcd = Gcd(gcd, Math.Abs(time - previous));
            previous = time;
            hasPrevious = true;
        }
        if (gcd <= 0) return null;

        double multiple = Math.Round(gcd / metadataMsPerBit);
        if (multiple < 1 || multiple > 1024) return null;
        double candidate = gcd / multiple;
        if (candidate <= 0) return null;
        if (Math.Abs(candidate - metadataMsPerBit) / metadataMsPerBit > 0.02) return null;
        return candidate;
    }

    private static long Gcd(long a, long b)
    {
        a = Math.Abs(a);
        b = Math.Abs(b);
        while (b != 0)
        {
            long remainder = a % b;
            a = b;
            b = remainder;
        }
        return a;
    }

    /// <summary>Sky Studio pitchLevel 0–11 对应 C、D♭、D、E♭、E、F、G♭、G、A♭、A、B♭、B。</summary>
    public static string SuggestKeySignature(int pitchLevel)
    {
        string[] names = { "C", "D♭", "D", "E♭", "E", "F", "G♭", "G", "A♭", "A", "B♭", "B" };
        int normalized = ((pitchLevel % 12) + 12) % 12;
        return "1 = " + names[normalized];
    }

    private static void AddColumn(
        SortedDictionary<int, List<ScoreColumn>> buckets,
        int measureIdx, int slot, List<(JianpuNote Note, bool? IsMelody)> notes, int order, double timeMs,
        bool isThirtySecond = false, int thirtySecondGroupSize = 0, int thirtySecondPosition = 0)
    {
        if (!buckets.TryGetValue(measureIdx, out var cols))
        {
            cols = new List<ScoreColumn>();
            buckets[measureIdx] = cols;
        }

        // 没有 isMelody 字段的旧文件沿用“最高音是主旋律”的规则。
        // 带有该字段（本站编辑保存）的谱面则保留用户指定的主旋律 / 和弦角色，
        // 允许一整列只有和弦、没有主旋律。
        var ordered = notes.OrderByDescending(x => x.Note.Rank).ToList();
        int melodyIndex = ordered.FindIndex(x => x.IsMelody == true);
        if (melodyIndex < 0)
            melodyIndex = ordered.FindIndex(x => !x.IsMelody.HasValue);
        var accompaniment = new List<JianpuNote>();
        for (int i = 0; i < ordered.Count; i++)
        {
            if (i != melodyIndex) accompaniment.Add(ordered[i].Note);
        }
        cols.Add(new ScoreColumn
        {
            Melody = melodyIndex >= 0 ? ordered[melodyIndex].Note : null,
            // 伴奏从上到下按音高从高到低排列（与参考谱面一致）。
            Accompaniment = accompaniment,
            Slot = slot,
            TimeMs = timeMs,
            Order = order,
            IsThirtySecond = isThirtySecond,
            ThirtySecondGroupSize = thirtySecondGroupSize,
            ThirtySecondPosition = thirtySecondPosition
        });
    }

    // 兼容 "Key0"、"1Key0"、"2Key14" 等形式：取 "Key" 之后的数字。
    private static int? ParseKeyIndex(string keyStr)
    {
        if (string.IsNullOrWhiteSpace(keyStr)) return null;
        int idx = keyStr.IndexOf("Key", StringComparison.OrdinalIgnoreCase);
        if (idx < 0) return null;
        return int.TryParse(keyStr[(idx + 3)..].Trim(), out int val) ? val : null;
    }

    // ---- Sky Studio ABC1/5 文本格式 ----

    private static readonly string[] AbcNoteNames =
    {
        "A1", "A2", "A3", "A4", "A5",
        "B1", "B2", "B3", "B4", "B5",
        "C1", "C2", "C3", "C4", "C5"
    };

    /// <summary>
    /// 把 Sky Studio 的 ABC1/5 文本格式转成等价的 Sky Studio JSON 字符串。
    /// 第一行：&lt;DontCopyThisLine&gt; bpm pitchLevel bitsPerPage 原作者 制谱者 [rhythm...]
    /// 第二行：每个格子用空格分隔；"." 是空拍，A1..C5 是 15 个键，连续写表示和弦。
    /// </summary>
    private static string ConvertAbcToJson(string text, string? title)
    {
        string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        int headerIndex = 0;
        while (headerIndex < lines.Length && string.IsNullOrWhiteSpace(lines[headerIndex])) headerIndex++;
        if (headerIndex + 1 >= lines.Length)
            throw new FormatException("ABC 乐谱缺少音符行。");

        string[] header = lines[headerIndex].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (header.Length < 6 || header[0] != "<DontCopyThisLine>")
            throw new FormatException("ABC 乐谱头部格式不正确。");

        if (!double.TryParse(header[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double bpm) || bpm <= 0)
            throw new FormatException("ABC 乐谱的 bpm 无效。");
        if (!int.TryParse(header[2], out int pitchLevel)) pitchLevel = 0;
        if (!int.TryParse(header[3], out int bitsPerPage) || bitsPerPage <= 0) bitsPerPage = 16;

        string originalAuthor = header[4];
        string transcriber = header[5];

        string[] cells = lines[headerIndex + 1]
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (cells.Length == 0)
            throw new FormatException("ABC 乐谱的音符行是空的。");

        using var ms = new MemoryStream();
        using (var writer = new Utf8JsonWriter(ms))
        {
            writer.WriteStartArray();
            writer.WriteStartObject();
            writer.WriteString("name", string.IsNullOrWhiteSpace(title) ? "未命名" : title);
            writer.WriteString("author", originalAuthor);
            writer.WriteString("transcribedBy", transcriber);
            writer.WriteBoolean("isComposed", true);
            writer.WriteNumber("bpm", bpm);
            writer.WriteNumber("bitsPerPage", bitsPerPage);
            writer.WriteNumber("pitchLevel", pitchLevel);
            writer.WriteBoolean("isEncrypted", false);
            writer.WritePropertyName("songNotes");
            writer.WriteStartArray();

            // 1 tick = 1 bit = 60000 / bpm 毫秒（和 JSON 的 time 同一套时间单位）
            double tickMs = 60000.0 / bpm;
            for (int tick = 0; tick < cells.Length; tick++)
            {
                string cell = cells[tick];
                if (cell == ".") continue;
                if (cell.Length % 2 != 0)
                    throw new FormatException($"ABC 乐谱第 {tick + 1} 个格子的音符格式不正确：{cell}");

                for (int pos = 0; pos < cell.Length; pos += 2)
                {
                    string noteName = cell.Substring(pos, 2).ToUpperInvariant();
                    int keyIndex = Array.IndexOf(AbcNoteNames, noteName);
                    if (keyIndex < 0)
                        throw new FormatException($"ABC 乐谱包含未知音符：{noteName}");

                    writer.WriteStartObject();
                    writer.WriteNumber("time", tick * tickMs);
                    writer.WriteString("key", "1Key" + keyIndex);
                    writer.WriteEndObject();
                }
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
            writer.WriteEndArray();
        }

        return Encoding.UTF8.GetString(ms.ToArray());
    }

    // ---- Sky Studio 加密 JSON 的解密 ----

    private const string SheetDecryptKey = "TB,R&Q}-ULFXF7={nU7v?fy#Khr9Mhuu";
    private const string SheetDecryptSignature = "ztB_kaFeQe/wa8Kq{r_jz!r=P])hQL(f";

    private static string DecryptSongNotes(JsonElement encryptedNotes)
    {
        var sb = new StringBuilder();
        int index = 0;

        foreach (var item in encryptedNotes.EnumerateArray())
        {
            if (!item.TryGetInt32(out int value))
                throw new FormatException("songNotes 不是整数数组。");

            int code = value - SheetDecryptKey[index % SheetDecryptKey.Length] + 100;
            if (code < 0 || code > 0xFFFF)
                throw new FormatException("加密音符数据超出了有效字符范围。");

            sb.Append((char)code);
            index++;
        }

        string decrypted = sb.ToString();
        int sigIndex = decrypted.IndexOf(SheetDecryptSignature, StringComparison.Ordinal);
        if (sigIndex >= 0)
            decrypted = decrypted.Remove(sigIndex, SheetDecryptSignature.Length);

        return decrypted;
    }
}
