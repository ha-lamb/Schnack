using System.Diagnostics;
using System.Text;
using System.Text.Json;
using NAudio.Wave;
using Schnack.Models;
using Schnack.Services.Internal;
using SherpaOnnx;
using SpeechSegment = Schnack.Services.Internal.SpeechSegment;
using Whisper.net;
using Whisper.net.LibraryLoader;

// Aufruf: dotnet run --project tools/ParakeetTest -- [--en] [--cpu] [--score 1.5] [--ohne-aufnahme] [--selftest]
if (args.Contains("--selftest"))
{
    Check(Wer("Hallo, Welt!", "hallo welt") == 0, "Satzzeichen zaehlen nicht");
    Check(Wer("eins zwei drei vier", "eins drei vier") == 0.25, "eine Auslassung");
    Check(Wer("eins zwei", "eins zwo drei") == 1.0, "Ersetzung plus Einfuegung");
    Console.WriteLine("Selbsttest ok.");
    return;
}

Console.OutputEncoding = Encoding.UTF8;
var language = args.Contains("--en") ? AppLanguage.En : AppLanguage.De;
var gpu = !args.Contains("--cpu");
var scoreAt = Array.IndexOf(args, "--score");
var score = scoreAt >= 0 ? float.Parse(args[scoreAt + 1], System.Globalization.CultureInfo.InvariantCulture) : 1.5f;

var root = new DirectoryInfo(AppContext.BaseDirectory);
while (root != null && !File.Exists(Path.Combine(root.FullName, "ParakeetTest.csproj"))) root = root.Parent;
if (root == null) throw new InvalidOperationException("Projektordner nicht gefunden.");
var data = Directory.CreateDirectory(Path.Combine(root.FullName, "daten")).FullName;
var models = Path.Combine(root.FullName, "models");

// Vokabular und Whisper-Modell wie in Schnack eingestellt (nur lesen)
var appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Schnack");
var whisperModel = "large-v3-turbo";
string[] terms = [];
var settingsFile = Path.Combine(appData, "settings.json");
if (File.Exists(settingsFile))
{
    using var json = JsonDocument.Parse(File.ReadAllText(settingsFile));
    if (json.RootElement.TryGetProperty("whisperModel", out var m)) whisperModel = m.GetString()!;
    if (json.RootElement.TryGetProperty("vocabulary", out var v))
        terms = VocabularyPrompt.Normalize(v.EnumerateArray().Select(e => e.GetString()!));
}

if (!args.Contains("--ohne-aufnahme")) Record(data);

var wavs = Directory.GetFiles(data, "*.wav").Order().ToArray();
if (wavs.Length == 0) { Console.WriteLine($"Keine WAV-Dateien in {data}."); return; }

var engines = new List<(string Name, Func<float[], Task<string>> Run)>();

// --- Whisper wie in der App ---
var whisperPath = Path.Combine(appData, "models", $"ggml-{whisperModel}.bin");
WhisperFactory? factory = null;
WhisperProcessor? whisper = null;
if (File.Exists(whisperPath))
{
    RuntimeOptions.RuntimeLibraryOrder = gpu
        ? [RuntimeLibrary.Vulkan, RuntimeLibrary.Cpu]
        : [RuntimeLibrary.Cpu, RuntimeLibrary.CpuNoAvx];
    factory = WhisperFactory.FromPath(whisperPath, new WhisperFactoryOptions { UseGpu = gpu });
    var builder = factory.CreateBuilder()
        .WithLanguage(language == AppLanguage.En ? "en" : "de")
        .WithThreads(Math.Min(8, Environment.ProcessorCount))
        .WithProbabilities();
    builder = ((GreedySamplingStrategyBuilder)builder.WithGreedySamplingStrategy()).WithBestOf(1).ParentBuilder;
    if (terms.Length > 0)
        builder = builder.WithPrompt(VocabularyPrompt.ForSpeech(terms, language, out _)).WithCarryInitialPrompt(true);
    whisper = builder.Build();
    async Task<string> RunWhisper(float[] audio)
    {
        var segments = new List<SpeechSegment>();
        await foreach (var s in whisper!.ProcessAsync(audio))
            segments.Add(new SpeechSegment(s.Text, s.Probability));
        return SegmentFilter.Apply(segments).Text.Trim();
    }
    engines.Add(($"Whisper {whisperModel} {RuntimeOptions.LoadedLibrary}", RunWhisper));
}
else Console.WriteLine($"Whisper-Modell fehlt: {whisperPath}");

// --- Parakeet Ultra ---
var encoder = Find("encoder*.onnx");
var decoder = Find("decoder*.onnx");
var joiner = Find("joiner*.onnx");
var tokens = Find("tokens*.txt");
var recognizers = new List<OfflineRecognizer>();
if (encoder == null || decoder == null || joiner == null || tokens == null)
    Console.WriteLine("Parakeet-Modell fehlt. Erst tools\\ParakeetTest\\laden.ps1 ausfuehren.");
else
{
    AddParakeet("Parakeet greedy", "greedy_search", hotwords: false);
    if (terms.Length > 0)
    {
        // Beam ohne Vokabular trennt die Wirkung der Suchmethode von der des Vokabulars.
        AddParakeet("Parakeet beam", "modified_beam_search", hotwords: false);
        AddParakeet($"Parakeet beam+Vokabular {score}", "modified_beam_search", hotwords: true);
    }
    else Console.WriteLine("Kein Vokabular in Schnack hinterlegt, Vokabular-Lauf entfaellt.");
}

// Aufwaermen, damit die erste Datei nicht Graph-Aufbau und Shader mitmisst
foreach (var e in engines) await e.Run(new float[16000]);

var report = new StringBuilder($"# Messung {DateTime.Now:dd.MM.yyyy HH:mm}\n\nSprache: {language}, Vokabular: {terms.Length} Begriffe\n");
foreach (var wav in wavs)
{
    var samples = Read(wav);
    // Whisper stuerzt auf leerem Audio nativ ab (0xC0000005)
    if (samples.Length < 16000 / 2) { Console.WriteLine($"{Path.GetFileName(wav)}: zu kurz, uebersprungen"); continue; }
    var seconds = samples.Length / 16000.0;
    var referenceFile = Path.ChangeExtension(wav, ".txt");
    var reference = File.Exists(referenceFile) ? File.ReadAllText(referenceFile) : null;
    report.Append($"\n## {Path.GetFileName(wav)} ({seconds:F1} s)\n\n| Nr. | Erkennung | ms | x Echtzeit | Woerter | WER | Text |\n|---|---|---|---|---|---|---|\n");
    var nr = 0;
    foreach (var e in engines)
    {
        var watch = Stopwatch.StartNew();
        var text = await e.Run(samples);
        watch.Stop();
        var wer = reference == null ? "-" : $"{Wer(reference, text):P1}";
        var row = $"| {++nr} | {e.Name} | {watch.ElapsedMilliseconds} | {seconds / watch.Elapsed.TotalSeconds:F0} | {Words(text).Length} | {wer} | {text.Replace("|", "/").ReplaceLineEndings(" ")} |";
        report.AppendLine(row);
        Console.WriteLine($"{Path.GetFileName(wav)} {row}");
    }
}

var reportFile = Path.Combine(data, $"ergebnis-{DateTime.Now:yyyyMMdd-HHmmss}.md");
File.WriteAllText(reportFile, report.ToString());
Console.WriteLine($"\nBericht: {reportFile}");

whisper?.Dispose();
factory?.Dispose();
foreach (var r in recognizers) r.Dispose();

string? Find(string pattern) => Directory.Exists(models)
    ? Directory.GetFiles(models, pattern, SearchOption.AllDirectories).FirstOrDefault()
    : null;

void AddParakeet(string name, string method, bool hotwords)
{
    var config = new OfflineRecognizerConfig();
    config.ModelConfig.Transducer.Encoder = encoder;
    config.ModelConfig.Transducer.Decoder = decoder;
    config.ModelConfig.Transducer.Joiner = joiner;
    config.ModelConfig.Tokens = tokens;
    config.ModelConfig.ModelType = "nemo_transducer";
    config.ModelConfig.NumThreads = Math.Min(8, Environment.ProcessorCount);
    config.DecodingMethod = method;
    if (hotwords)
    {
        var file = Path.Combine(data, "hotwords.lst");
        File.WriteAllLines(file, terms);
        config.HotwordsFile = file;
        config.HotwordsScore = score;
        config.ModelConfig.ModelingUnit = "bpe";
        config.ModelConfig.BpeVocab = Find("bpe.vocab") ?? BpeVocabFromTokens();
    }
    var recognizer = new OfflineRecognizer(config);
    recognizers.Add(recognizer);
    engines.Add((name, samples =>
    {
        using var stream = recognizer.CreateStream();
        stream.AcceptWaveform(16000, samples);
        recognizer.Decode(stream);
        return Task.FromResult(stream.Result.Text.Trim());
    }));
}

// shortcut: Scores aus der Token-Reihenfolge geschaetzt; falls das Vokabular nicht wirkt,
// bpe.vocab aus der SentencePiece-Datei des NVIDIA-Modells exportieren.
string BpeVocabFromTokens()
{
    var file = Path.Combine(data, "bpe.vocab");
    File.WriteAllLines(file, File.ReadLines(tokens!)
        .Select(l => l.Split(' '))
        .Where(p => p.Length == 2 && p[0] != "<blk>")
        .Select(p => $"{p[0]}\t-{p[1]}"), new UTF8Encoding(false));
    return file;
}

static float[] Read(string wav)
{
    using var reader = new AudioFileReader(wav);
    if (reader.WaveFormat is not { SampleRate: 16000, Channels: 1 })
        throw new InvalidOperationException($"{Path.GetFileName(wav)}: 16 kHz mono erwartet.");
    var samples = new List<float>();
    var buffer = new float[16000];
    int read;
    while ((read = reader.Read(buffer, 0, buffer.Length)) > 0)
        samples.AddRange(buffer.AsSpan(0, read));
    return samples.ToArray();
}

static void Record(string folder)
{
    while (true)
    {
        Console.Write("\nEnter = neue Aufnahme, m = messen: ");
        if (Console.ReadLine()?.Trim().ToLowerInvariant() != "") return;
        var path = Path.Combine(folder, $"aufnahme-{DateTime.Now:yyyyMMdd-HHmmss}.wav");
        using var mic = new WaveInEvent { WaveFormat = new WaveFormat(16000, 16, 1) };
        using var writer = new WaveFileWriter(path, mic.WaveFormat);
        using var stopped = new ManualResetEventSlim();
        mic.DataAvailable += (_, e) => writer.Write(e.Buffer, 0, e.BytesRecorded);
        mic.RecordingStopped += (_, _) => stopped.Set();
        mic.StartRecording();
        Console.Write("Aufnahme laeuft, Enter stoppt ... ");
        Console.ReadLine();
        mic.StopRecording();
        stopped.Wait(TimeSpan.FromSeconds(5));
        Console.WriteLine(Path.GetFileName(path));
    }
}

static string[] Words(string text) =>
    new string(text.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : ' ').ToArray())
        .Split(' ', StringSplitOptions.RemoveEmptyEntries);

static double Wer(string reference, string hypothesis)
{
    var r = Words(reference);
    var h = Words(hypothesis);
    var row = Enumerable.Range(0, h.Length + 1).ToArray();
    for (var i = 1; i <= r.Length; i++)
    {
        var diagonal = row[0];
        row[0] = i;
        for (var j = 1; j <= h.Length; j++)
        {
            var above = row[j];
            row[j] = Math.Min(Math.Min(row[j] + 1, row[j - 1] + 1), diagonal + (r[i - 1] == h[j - 1] ? 0 : 1));
            diagonal = above;
        }
    }
    return r.Length == 0 ? 0 : (double)row[h.Length] / r.Length;
}

static void Check(bool ok, string what)
{
    if (!ok) throw new InvalidOperationException($"Selbsttest fehlgeschlagen: {what}");
}
