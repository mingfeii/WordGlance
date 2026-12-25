using WordGlance;

if (args.Length == 3 && args[0] == "--import")
{
    var sw = System.Diagnostics.Stopwatch.StartNew();
    var result = LexiconImporter.ImportCsv(args[1], args[2], new Progress<int>(n => Console.WriteLine($"Imported {n:N0} rows...")));
    Console.WriteLine($"Imported {result.Entries:N0} entries, {result.Forms:N0} forms, skipped {result.Skipped:N0}; SHA256 {result.Sha256}; {sw.Elapsed.TotalSeconds:F1}s");
    using var actual = new OfflineDictionary(Path.Combine(AppContext.BaseDirectory, "dictionary.json"));
    actual.AttachDatabase(args[2]);
    foreach (string term in new[] { "coefficient", "coefficients", "perceive", "perceived", "embedded", "synchronize", "documentation", "peripheral", "rising edge", "metastability" })
        Console.WriteLine($"{term}: {actual.Find(term)?.Display(phonetic: true) ?? "(not found)"}");
    return 0;
}

using var dictionary = new OfflineDictionary(Path.Combine(AppContext.BaseDirectory, "dictionary.json"));
var checks = new (string Name, bool Passed)[]
{
    ("latency", dictionary.Lookup("latency")?.Contains("延迟") == true),
    ("throughput", dictionary.Lookup("throughput")?.Contains("吞吐量") == true),
    ("coefficient", dictionary.Lookup("coefficient") == "系数"),
    ("case + punctuation", dictionary.Lookup("  “LATENCY,” ") == dictionary.Lookup("latency")),
    ("phrase + whitespace", dictionary.Lookup(" Rising\n  Edge. ")?.Contains("上升沿") == true),
    ("unknown", dictionary.Lookup("unlistedword") is null),
    ("empty", dictionary.Lookup(" ") is null),
    ("punctuation only", dictionary.Lookup("...") is null),
    ("same word repeated", dictionary.Lookup("latency") == dictionary.Lookup("latency")),
    ("pixel geometry 100%", PixelSelection.FromDrag(10, 20, 110, 60, 1920, 1080, 1920, 1080) == new PixelSelection(10, 20, 100, 40)),
    ("pixel geometry 125%", PixelSelection.FromDrag(8, 16, 88, 48, 1536, 864, 1920, 1080) == new PixelSelection(10, 20, 100, 40)),
    ("pixel geometry 150%", PixelSelection.FromDrag(100, 60, 20, 20, 1280, 720, 1920, 1080) == new PixelSelection(30, 30, 120, 60)),
    ("clamp region to image", PixelSelection.FromDrag(-50, -10, 110, 70, 100, 100, 100, 100) == new PixelSelection(0, 0, 100, 70)),
    ("ignore empty drag", PixelSelection.FromDrag(15, 15, 15, 15, 100, 100, 100, 100) is null),
    ("ignore zero-sized surface", PixelSelection.FromDrag(5, 5, 30, 40, 0, 0, 100, 100) is null),
    ("OCR exact phrase", OcrTextLookup.Lookup("Rising edge", dictionary).Detail.Contains("上升沿")),
    ("OCR multiline", OcrTextLookup.Lookup("Latency\nthroughput rising edge", dictionary).Detail.Contains("吞吐量") &&
        OcrTextLookup.Lookup("Latency\nthroughput rising edge", dictionary).Detail.Contains("上升沿")),
    ("OCR original line breaks", OcrTextLookup.Lookup("latency\r\nthroughput", dictionary).Original == "latency\nthroughput"),
    ("OCR unknown", !OcrTextLookup.Lookup("unlistedword", dictionary).Found),
    ("OCR blank", OcrTextLookup.Lookup(" \n", dictionary).Original == "未识别到文字"),
    ("OCR repeated words", OcrTextLookup.Lookup("latency latency", dictionary).Detail.Split('\n').Length == 1)
};
foreach (var check in checks) Console.WriteLine($"{(check.Passed ? "PASS" : "FAIL")} {check.Name}");
bool passed = checks.All(c => c.Passed);
string fixture = Path.Combine(AppContext.BaseDirectory, $"fixture-{Guid.NewGuid():N}.csv");
string database = Path.Combine(AppContext.BaseDirectory, $"fixture-{Guid.NewGuid():N}.db");
try
{
    File.WriteAllText(fixture, "word,phonetic,translation,exchange\n" +
        "latency,leɪtənsi,通用延时,s:latencies\n" +
        "perceive,pəˈsiːv,\"v. 察觉, 感知\\n认识\",p:perceived/d:perceived/i:perceiving\n" +
        "mouse,maʊs,鼠标,s:mice\n" +
        "MOUSE,maʊs,重复词条,\n" +
        "another,,其他的,\n" +
        "blank,,,\n" +
        "multi word,,\"第一行\n第二行\",\n");
    var imported = LexiconImporter.ImportCsv(fixture, database);
    dictionary.AttachDatabase(database);
    var lexChecks = new (string Name, bool Passed)[]
    {
        ("import de-duplicates normalized terms", imported.Entries == 5 && dictionary.GeneralCount == 5),
        ("import skipped empty translation", imported.Skipped == 1),
        ("technology dictionary takes precedence", dictionary.Find("latency")?.Translation.Contains("时延") == true),
        ("CSV quoted comma and escaped newline", dictionary.Find("perceive")?.Translation == "v. 察觉, 感知\n认识"),
        ("CSV quoted multiline field", dictionary.Find("multi word")?.Translation == "第一行\n第二行"),
        ("phonetic", dictionary.Find("perceive")?.Phonetic == "pəˈsiːv"),
        ("exchange irregular plural", dictionary.Find("mice") is { Word: "mouse", IsFallback: true }),
        ("exchange inflection", dictionary.Find("perceived") is { Word: "perceive", IsFallback: true }),
        ("technical morphology", dictionary.Find("coefficients") is { Word: "coefficient", IsFallback: true }),
        ("case insensitive SQLite", dictionary.Find("ANOTHER")?.Translation == "其他的"),
        ("bound SQL input is not evaluated", dictionary.Find("mouse' OR 1=1 --") is null),
        ("OCR imported word", OcrTextLookup.Lookup("perceive another", dictionary).Detail.Contains("察觉")),
        ("unknown word", dictionary.Find("unlistedword") is null)
    };
    foreach (var check in lexChecks) Console.WriteLine($"{(check.Passed ? "PASS" : "FAIL")} {check.Name}");
    passed &= lexChecks.All(c => c.Passed);
}
finally
{
    dictionary.DetachDatabase();
    File.Delete(fixture);
    File.Delete(database);
}
if (args.Length == 1)
{
    string? engine = TesseractOcr.Discover();
    if (engine is null) { Console.WriteLine("SKIP real OCR: Tesseract not found"); return 2; }
    string raw = await TesseractOcr.RecognizeAsync(engine, File.ReadAllBytes(args[0]), CancellationToken.None);
    Console.WriteLine("OCR output: " + raw);
    bool recognized = raw.Contains("latency", StringComparison.OrdinalIgnoreCase) && raw.Contains("rising edge", StringComparison.OrdinalIgnoreCase);
    Console.WriteLine((recognized ? "PASS" : "FAIL") + " real OCR sample");
    passed &= recognized;
}
passed &= await TranslationTests.Run();
string prefsFile = Path.Combine(AppContext.BaseDirectory, $"prefs-{Guid.NewGuid():N}.json");
string customFile = Path.Combine(AppContext.BaseDirectory, $"custom-{Guid.NewGuid():N}.json");
try
{
    var settings = new AppPreferences("Ctrl + Alt + Q", "Alt + W", false, true, "custom-ocr.exe", 15);
    settings.Save(prefsFile);
    var loaded = AppPreferences.Load(prefsFile);
    dictionary.SetCustom(customFile, " LATENCY ", "personal meaning");
    using var reloaded = new OfflineDictionary(Path.Combine(AppContext.BaseDirectory, "dictionary.json"));
    reloaded.LoadCustom(customFile);
    var prefsChecks = new (string Name, bool Passed)[]
    {
        ("preferences round trip", loaded == settings),
        ("preferences clamp", (settings with { PopupSeconds = 999 }).Validated().PopupSeconds == 60),
        ("custom dictionary overrides built-in", dictionary.Lookup("LATENCY") == "personal meaning"),
        ("custom dictionary persists", reloaded.Lookup("latency") == "personal meaning")
    };
    foreach (var (name, ok) in prefsChecks) Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {name}");
    passed &= prefsChecks.All(x => x.Passed);
    reloaded.SetCustom(customFile, "latency", null);
    bool deleted = reloaded.Lookup("latency") != "personal meaning" && reloaded.CustomEntries.Count == 0;
    Console.WriteLine($"{(deleted ? "PASS" : "FAIL")} custom dictionary delete restores built-in");
    passed &= deleted;
}
finally
{
    File.Delete(prefsFile);
    File.Delete(customFile);
}
return passed ? 0 : 1;
