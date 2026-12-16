using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Schnack.Commands;
using Schnack.Localization;
using Schnack.Models;
using Schnack.Services;
using Schnack.Services.Internal;

namespace Schnack.ViewModels;

public sealed class MicrophoneOption
{
    public int? DeviceIndex { get; init; }
    public string Name { get; init; } = "";

    public override string ToString() => Name;
}

public sealed class LanguageOption
{
    public AppLanguage Value { get; init; }
    public string Display { get; init; } = "";
    public override string ToString() => Display;
}

public class SettingsViewModel : INotifyPropertyChanged
{
    private readonly ISettingsService _settingsService;
    private readonly ISecretService _secretService;
    private readonly ICliRunner _cliRunner;
    private readonly IWhisperModelDownloadService _downloadService;

    // Baseline für Dirty-Tracking
    private readonly AiService _baseAiService;
    private readonly AppLanguage _baseUiLanguage;
    private readonly string _baseOpenAiChatModel;
    private readonly string _baseOpenAiChatMaxTokens;
    private readonly string _baseClaudeModel;
    private readonly string _baseClaudeMaxTokens;
    private readonly bool _baseClaudeUseCli;
    private readonly bool _baseOpenAiUseCli;
    private readonly string _baseCodexCliModel;
    private readonly string _baseClaudeCliModel;
    private readonly string _baseGrokCliModel;
    private readonly string _baseWhisperModel;
    private readonly bool _baseTextSmoothing;
    private readonly bool _baseWhisperPreload;
    private readonly bool _baseWhisperUseGpu;
    private readonly bool _baseLiveDictation;
    private readonly SpeechEngine _baseSpeechEngine;
    private readonly IParakeetModelDownloadService _parakeetDownloadService;
    private SpeechEngine _speechEngine;
    private readonly string _baseHotkey;
    private readonly bool _baseRestoreClipboard;
    private readonly bool _basePreferClipboardFreeInsertion;
    private readonly bool _baseDebugLogging;
    private readonly string _baseVocabularyText;
    private readonly int? _baseMicrophoneDeviceId;

    private AiService _aiService;
    private LanguageOption _uiLanguage;
    private string _openAiChatModel;
    private string _claudeModel;
    // Beide Token-Grenzen bewusst als string: eine ungültige Eingabe ließe das ViewModel
    // sonst stumm auf dem alten Wert stehen, ohne dass der Nutzer etwas davon merkt.
    private string _claudeMaxTokens;
    private bool _claudeUseCli;
    private bool _openAiUseCli;
    private string _codexCliModel;
    private string _claudeCliModel;
    private string _grokCliModel;
    private string _openAiChatMaxTokens;
    private string _whisperModel;
    private bool _textSmoothing;
    private bool _whisperPreload;
    private bool _whisperUseGpu;
    private bool _liveDictation;
    private string _hotkey;
    private bool _restoreClipboard;
    private bool _preferClipboardFreeInsertion;
    private bool _debugLogging;
    private string _vocabularyText;
    private MicrophoneOption? _selectedMicrophone;

    private string _whisperDownloadStatus = "";
    private double _whisperDownloadProgress;
    private bool _isDownloading;

    public event PropertyChangedEventHandler? PropertyChanged;

    public SettingsViewModel(
        ISettingsService settingsService,
        ISecretService secretService,
        ICliRunner cliRunner,
        IWhisperModelDownloadService downloadService,
        IParakeetModelDownloadService parakeetDownloadService)
    {
        _settingsService = settingsService;
        _secretService = secretService;
        _cliRunner = cliRunner;
        // Beim Öffnen neu suchen: eine eben installierte CLI soll sofort als gefunden gelten.
        _cliRunner.Refresh();
        _downloadService = downloadService;
        _parakeetDownloadService = parakeetDownloadService;

        LanguageOptions =
        [
            new LanguageOption { Value = AppLanguage.De, Display = Strings.Language_German },
            new LanguageOption { Value = AppLanguage.En, Display = Strings.Language_English }
        ];

        var s = settingsService.Settings;
        _aiService = s.AiService;
        _textSmoothing = s.TextSmoothing;
        _uiLanguage = LanguageOptions.First(l => l.Value == s.UiLanguage);
        _openAiChatModel = s.OpenAiChatModel;
        _openAiChatMaxTokens = s.OpenAiChatMaxTokens.ToString(CultureInfo.InvariantCulture);
        _claudeModel = s.ClaudeModel;
        _claudeMaxTokens = s.ClaudeMaxTokens.ToString(CultureInfo.InvariantCulture);
        _claudeUseCli = s.ClaudeUseCli;
        _openAiUseCli = s.OpenAiUseCli;
        _codexCliModel = s.CodexCliModel;
        _claudeCliModel = s.ClaudeCliModel;
        _grokCliModel = s.GrokCliModel;
        _whisperModel = s.WhisperModel;
        _whisperPreload = s.WhisperPreload;
        _whisperUseGpu = s.WhisperUseGpu;
        _liveDictation = s.LiveDictation;
        _speechEngine = s.SpeechEngine;
        _hotkey = s.Hotkey;
        _restoreClipboard = s.RestoreClipboard;
        _preferClipboardFreeInsertion = s.PreferClipboardFreeInsertion;
        _debugLogging = s.DebugLogging;
        _vocabularyText = string.Join(Environment.NewLine, s.Vocabulary);

        // Baseline festhalten
        _baseAiService = _aiService;
        _baseUiLanguage = s.UiLanguage;
        _baseOpenAiChatModel = _openAiChatModel;
        _baseOpenAiChatMaxTokens = _openAiChatMaxTokens;
        _baseClaudeModel = _claudeModel;
        _baseClaudeMaxTokens = _claudeMaxTokens;
        _baseClaudeUseCli = _claudeUseCli;
        _baseOpenAiUseCli = _openAiUseCli;
        _baseCodexCliModel = _codexCliModel;
        _baseClaudeCliModel = _claudeCliModel;
        _baseGrokCliModel = _grokCliModel;
        _baseWhisperModel = _whisperModel;
        _baseTextSmoothing = _textSmoothing;
        _baseWhisperPreload = _whisperPreload;
        _baseWhisperUseGpu = _whisperUseGpu;
        _baseLiveDictation = _liveDictation;
        _baseSpeechEngine = _speechEngine;
        _baseHotkey = _hotkey;
        _baseRestoreClipboard = _restoreClipboard;
        _basePreferClipboardFreeInsertion = _preferClipboardFreeInsertion;
        _baseDebugLogging = _debugLogging;
        _baseVocabularyText = _vocabularyText;
        _baseMicrophoneDeviceId = s.MicrophoneDeviceId;

        MicrophoneOptions = new ObservableCollection<MicrophoneOption>
        {
            new() { DeviceIndex = null, Name = Strings.Settings_MicDefault }
        };
        foreach (var (index, name) in MicrophoneEnumerator.ListCaptureDevices())
            MicrophoneOptions.Add(new MicrophoneOption { DeviceIndex = index, Name = name });

        _selectedMicrophone = MicrophoneOptions.FirstOrDefault(m => m.DeviceIndex == s.MicrophoneDeviceId)
            ?? MicrophoneOptions[0];

        UpdateWhisperDownloadStatus();

        SaveCommand = new RelayCommand(_ => SaveSettings());
        SaveApiKeyCommand = new RelayCommand(apiKey => SaveApiKey(apiKey as string ?? string.Empty));
        DownloadWhisperModelCommand = new RelayCommand(_ => StartWhisperDownload(), _ => !_isDownloading);
    }

    public bool IsDirty =>
        _aiService != _baseAiService ||
        _uiLanguage.Value != _baseUiLanguage ||
        _openAiChatModel != _baseOpenAiChatModel ||
        _openAiChatMaxTokens != _baseOpenAiChatMaxTokens ||
        _claudeModel != _baseClaudeModel ||
        _claudeMaxTokens != _baseClaudeMaxTokens ||
        _claudeUseCli != _baseClaudeUseCli ||
        _openAiUseCli != _baseOpenAiUseCli ||
        _codexCliModel != _baseCodexCliModel ||
        _claudeCliModel != _baseClaudeCliModel ||
        _grokCliModel != _baseGrokCliModel ||
        _whisperModel != _baseWhisperModel ||
        _textSmoothing != _baseTextSmoothing ||
        _whisperPreload != _baseWhisperPreload ||
        _whisperUseGpu != _baseWhisperUseGpu ||
        _liveDictation != _baseLiveDictation ||
        _speechEngine != _baseSpeechEngine ||
        _hotkey != _baseHotkey ||
        _restoreClipboard != _baseRestoreClipboard ||
        _preferClipboardFreeInsertion != _basePreferClipboardFreeInsertion ||
        _debugLogging != _baseDebugLogging ||
        _vocabularyText != _baseVocabularyText ||
        _selectedMicrophone?.DeviceIndex != _baseMicrophoneDeviceId;

    // ── Nachbearbeitung ──────────────────────────────────────────────────

    public AiService AiService
    {
        get => _aiService;
        set
        {
            _aiService = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsOpenAiService));
            OnPropertyChanged(nameof(IsClaudeService));
            OnPropertyChanged(nameof(IsGrokService));
            NotifyKeyDependentState();
            OnPropertyChanged(nameof(IsDirty));
        }
    }

    public bool IsOpenAiService
    {
        get => _aiService == AiService.OpenAi;
        set { if (value) AiService = AiService.OpenAi; }
    }

    public bool IsClaudeService
    {
        get => _aiService == AiService.Claude;
        set { if (value) AiService = AiService.Claude; }
    }

    public bool IsGrokService
    {
        get => _aiService == AiService.Grok;
        set { if (value) AiService = AiService.Grok; }
    }

    // ── Zugang: API-Schlüssel oder lokal angemeldete CLI ─────────────────

    /// <summary>Einstellungen mit dem ungespeicherten Dialogstand — die Policy soll das sehen,
    /// was der Nutzer gerade gewählt hat.</summary>
    private AppSettings DialogSettings() =>
        _settingsService.Settings with
        {
            AiService = _aiService, ClaudeUseCli = _claudeUseCli, OpenAiUseCli = _openAiUseCli
        };

    public bool UsesCli => SmoothingPolicy.UsesCli(DialogSettings());

    /// <summary>Grok gibt es nur per CLI — dort ist nichts zu wählen.</summary>
    public bool IsAccessChoiceEnabled => _aiService != AiService.Grok;

    public bool IsKeyAccess
    {
        get => !UsesCli;
        set { if (value) SetUseCli(false); }
    }

    public bool IsCliAccess
    {
        get => UsesCli;
        set { if (value) SetUseCli(true); }
    }

    private void SetUseCli(bool value)
    {
        if (_aiService == AiService.Claude && _claudeUseCli != value)
            _claudeUseCli = value;
        else if (_aiService == AiService.OpenAi && _openAiUseCli != value)
            _openAiUseCli = value;
        else
            return;
        NotifyKeyDependentState();
        OnPropertyChanged(nameof(IsDirty));
    }

    public string CliModel
    {
        get => _aiService switch
        {
            AiService.Grok => _grokCliModel,
            AiService.OpenAi => _codexCliModel,
            _ => _claudeCliModel
        };
        set
        {
            if (_aiService == AiService.Grok) _grokCliModel = value;
            else if (_aiService == AiService.OpenAi) _codexCliModel = value;
            else _claudeCliModel = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsDirty));
        }
    }

    public bool ShowsOpenAiApiFields => IsOpenAiService && !UsesCli;
    public bool ShowsClaudeApiFields => IsClaudeService && !UsesCli;
    public bool ShowsApiKeyFields => !UsesCli;

    public string CliStatus
    {
        get
        {
            if (!UsesCli)
                return "";
            var command = CliCommands.For(_aiService);
            return _cliRunner.Find(command.Program) is not null
                ? Strings.Format(nameof(Strings.Settings_CliFound), command.Program)
                : Strings.Format(nameof(Strings.Settings_CliMissing), command.Program, command.InstallHint);
        }
    }

    public bool TextSmoothing
    {
        get => _textSmoothing;
        set
        {
            _textSmoothing = value;
            OnPropertyChanged();
            NotifyKeyDependentState();
            OnPropertyChanged(nameof(IsDirty));
        }
    }

    /// <summary>Hat der gewählte Dienst einen hinterlegten Schlüssel?</summary>
    public bool SmoothingAvailable =>
        SmoothingPolicy.AccessAvailable(DialogSettings(), _secretService, _cliRunner);

    /// <summary>Ohne Schlüssel gibt es nichts zu glätten — der Schalter wird dann gesperrt.</summary>
    public bool IsTextSmoothingEnabled => SmoothingAvailable;

    /// <summary>Hinweis einblenden, solange die Glättung mangels Schlüssel nicht greifen kann.</summary>
    public bool ShowsMissingKeyNote => !UsesCli && !SmoothingAvailable;

    public string ApiKeyStatus =>
        SmoothingAvailable ? Strings.Settings_KeyStored : Strings.Settings_KeyNotStored;

    public bool IsApiKeyStored => SmoothingAvailable;

    /// <summary>
    /// Alles, was von Dienstwahl oder Schlüssel-Verfügbarkeit abhängt, in einem Aufwasch.
    /// Wird auch nach dem Speichern eines Schlüssels gebraucht — sonst bliebe die
    /// Glättungs-Checkbox gesperrt, obwohl der Schlüssel jetzt da ist.
    /// </summary>
    private void NotifyKeyDependentState()
    {
        OnPropertyChanged(nameof(SmoothingAvailable));
        OnPropertyChanged(nameof(IsTextSmoothingEnabled));
        OnPropertyChanged(nameof(ShowsMissingKeyNote));
        OnPropertyChanged(nameof(ApiKeyStatus));
        OnPropertyChanged(nameof(IsApiKeyStored));
        OnPropertyChanged(nameof(UsesCli));
        OnPropertyChanged(nameof(IsAccessChoiceEnabled));
        OnPropertyChanged(nameof(IsKeyAccess));
        OnPropertyChanged(nameof(IsCliAccess));
        OnPropertyChanged(nameof(CliModel));
        OnPropertyChanged(nameof(CliStatus));
        OnPropertyChanged(nameof(ShowsOpenAiApiFields));
        OnPropertyChanged(nameof(ShowsClaudeApiFields));
        OnPropertyChanged(nameof(ShowsApiKeyFields));
    }

    // ── Diktat-Optionen ──────────────────────────────────────────────────

    public LanguageOption[] LanguageOptions { get; }

    public ObservableCollection<MicrophoneOption> MicrophoneOptions { get; }

    public LanguageOption UiLanguage
    {
        get => _uiLanguage;
        set { _uiLanguage = value; OnPropertyChanged(); OnPropertyChanged(nameof(IsDirty)); }
    }

    public MicrophoneOption? SelectedMicrophone
    {
        get => _selectedMicrophone;
        set { _selectedMicrophone = value; OnPropertyChanged(); OnPropertyChanged(nameof(IsDirty)); }
    }

    public string OpenAiChatModel
    {
        get => _openAiChatModel;
        set { _openAiChatModel = value; OnPropertyChanged(); OnPropertyChanged(nameof(IsDirty)); }
    }

    public string OpenAiChatMaxTokens
    {
        get => _openAiChatMaxTokens;
        set { _openAiChatMaxTokens = value; OnPropertyChanged(); OnPropertyChanged(nameof(IsDirty)); }
    }

    public string ClaudeModel
    {
        get => _claudeModel;
        set { _claudeModel = value; OnPropertyChanged(); OnPropertyChanged(nameof(IsDirty)); }
    }

    public string ClaudeMaxTokens
    {
        get => _claudeMaxTokens;
        set { _claudeMaxTokens = value; OnPropertyChanged(); OnPropertyChanged(nameof(IsDirty)); }
    }

    // ── Spracherkennung ──────────────────────────────────────────────────

    public bool IsWhisperEngine
    {
        get => _speechEngine == SpeechEngine.Whisper;
        set { if (value) SpeechEngine = SpeechEngine.Whisper; }
    }

    public bool IsParakeetEngine
    {
        get => _speechEngine == SpeechEngine.Parakeet;
        set { if (value) SpeechEngine = SpeechEngine.Parakeet; }
    }

    private SpeechEngine SpeechEngine
    {
        set
        {
            _speechEngine = value;
            OnPropertyChanged(nameof(IsWhisperEngine));
            OnPropertyChanged(nameof(IsParakeetEngine));
            OnPropertyChanged(nameof(IsLiveDictationEnabled));
            OnPropertyChanged(nameof(IsDirty));
            UpdateWhisperDownloadStatus();
        }
    }

    public string WhisperModel
    {
        get => _whisperModel;
        set
        {
            _whisperModel = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsDirty));
            UpdateWhisperDownloadStatus();
        }
    }

    public bool WhisperPreload
    {
        get => _whisperPreload;
        set { _whisperPreload = value; OnPropertyChanged(); OnPropertyChanged(nameof(IsDirty)); }
    }

    public bool WhisperUseGpu
    {
        get => _whisperUseGpu;
        set
        {
            _whisperUseGpu = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsLiveDictationEnabled));
            OnPropertyChanged(nameof(IsDirty));
        }
    }

    public bool LiveDictation
    {
        get => _liveDictation;
        set { _liveDictation = value; OnPropertyChanged(); OnPropertyChanged(nameof(IsDirty)); }
    }

    /// <summary>Ohne GPU ist Whisper zu langsam für wiederholte Läufe — Schalter dann gesperrt.</summary>
    public bool IsLiveDictationEnabled => _whisperUseGpu || IsParakeetEngine;

    public string WhisperDownloadStatus
    {
        get => _whisperDownloadStatus;
        private set { _whisperDownloadStatus = value; OnPropertyChanged(); }
    }

    public double WhisperDownloadProgress
    {
        get => _whisperDownloadProgress;
        private set { _whisperDownloadProgress = value; OnPropertyChanged(); }
    }

    public bool IsDownloading
    {
        get => _isDownloading;
        private set
        {
            _isDownloading = value;
            OnPropertyChanged();
            ((RelayCommand)DownloadWhisperModelCommand).RaiseCanExecuteChanged();
        }
    }

    public string[] WhisperModelOptions { get; } = ["large-v3-turbo", "medium", "small", "base", "tiny"];

    // ── Bedienung ────────────────────────────────────────────────────────

    public string Hotkey
    {
        get => _hotkey;
        set { _hotkey = value; OnPropertyChanged(); OnPropertyChanged(nameof(IsDirty)); }
    }

    public bool RestoreClipboard
    {
        get => _restoreClipboard;
        set { _restoreClipboard = value; OnPropertyChanged(); OnPropertyChanged(nameof(IsDirty)); }
    }

    public bool PreferClipboardFreeInsertion
    {
        get => _preferClipboardFreeInsertion;
        set { _preferClipboardFreeInsertion = value; OnPropertyChanged(); OnPropertyChanged(nameof(IsDirty)); }
    }

    public bool DebugLogging
    {
        get => _debugLogging;
        set { _debugLogging = value; OnPropertyChanged(); OnPropertyChanged(nameof(IsDirty)); }
    }

    public string VocabularyText
    {
        get => _vocabularyText;
        set { _vocabularyText = value; OnPropertyChanged(); OnPropertyChanged(nameof(IsDirty)); }
    }

    // ── Befehle ──────────────────────────────────────────────────────────

    public ICommand SaveCommand { get; }
    public ICommand SaveApiKeyCommand { get; }
    public ICommand DownloadWhisperModelCommand { get; }

    private void SaveSettings()
    {
        var current = _settingsService.Settings;
        var updated = current with
        {
            AiService = _aiService,
            TextSmoothing = _textSmoothing,
            UiLanguage = _uiLanguage.Value,
            // DictationLanguage und DefaultMode bewusst NICHT: der Diktat-Modus wird
            // ausschließlich über das Tray-Menü gesetzt. Würde er hier mitgeschrieben,
            // überschriebe ein Speichern die Wahl mit dem Stand vom Öffnen des Dialogs.
            OpenAiChatModel = _openAiChatModel,
            OpenAiChatMaxTokens = ParseTokens(_openAiChatMaxTokens, current.OpenAiChatMaxTokens),
            ClaudeModel = _claudeModel,
            ClaudeMaxTokens = ParseTokens(_claudeMaxTokens, current.ClaudeMaxTokens),
            ClaudeUseCli = _claudeUseCli,
            OpenAiUseCli = _openAiUseCli,
            CodexCliModel = _codexCliModel.Trim(),
            ClaudeCliModel = _claudeCliModel.Trim(),
            GrokCliModel = _grokCliModel.Trim(),
            WhisperModel = _whisperModel,
            WhisperPreload = _whisperPreload,
            WhisperUseGpu = _whisperUseGpu,
            LiveDictation = _liveDictation,
            SpeechEngine = _speechEngine,
            Hotkey = _hotkey,
            RestoreClipboard = _restoreClipboard,
            PreferClipboardFreeInsertion = _preferClipboardFreeInsertion,
            DebugLogging = _debugLogging,
            Vocabulary = VocabularyPrompt.Normalize(
                _vocabularyText.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)),
            MicrophoneDeviceId = SelectedMicrophone?.DeviceIndex
        };

        _settingsService.UpdateSettings(updated);
        _ = _settingsService.SaveAsync();
    }

    /// <summary>Unsinnige Eingaben fallen auf den bisherigen Wert zurück, statt still zu null zu werden.</summary>
    private static int ParseTokens(string text, int fallback) =>
        int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) && value > 0
            ? value
            : fallback;

    private void StartWhisperDownload()
    {
        IsDownloading = true;
        WhisperDownloadProgress = 0;
        WhisperDownloadStatus = Strings.Settings_Downloading;

        var model = _whisperModel;
        var parakeet = IsParakeetEngine;
        _ = Task.Run(async () =>
        {
            try
            {
                var progress = new Progress<double>(p =>
                {
                    WhisperDownloadProgress = p * 100;
                    WhisperDownloadStatus = Strings.Format(
                        nameof(Strings.Settings_DownloadingPercent), (p * 100).ToString("0"));
                });
                if (parakeet)
                    await _parakeetDownloadService.DownloadModelAsync(progress);
                else
                    await _downloadService.DownloadModelAsync(model, progress);
                WhisperDownloadStatus = Strings.Settings_ModelDownloaded;
            }
            catch (Exception)
            {
                WhisperDownloadStatus = Strings.Settings_DownloadFailed;
            }
            finally
            {
                IsDownloading = false;
                UpdateWhisperDownloadStatus();
            }
        });
    }

    private void UpdateWhisperDownloadStatus()
    {
        if (_isDownloading) return;
        var downloaded = IsParakeetEngine
            ? _parakeetDownloadService.IsModelDownloaded()
            : _downloadService.IsModelDownloaded(_whisperModel);
        WhisperDownloadStatus = downloaded
            ? Strings.Settings_ModelPresent
            : Strings.Settings_ModelMissing;
    }

    /// <summary>
    /// Speichert den Schlüssel für den aktuell gewählten Dienst. Wirkt sofort und ist nicht
    /// Teil des Dirty-Trackings — Abbrechen nimmt ihn also nicht zurück.
    /// </summary>
    private void SaveApiKey(string apiKey)
    {
        if (string.IsNullOrWhiteSpace(apiKey) || UsesCli)
            return;

        if (_aiService == AiService.Claude)
            _secretService.SaveApiKey(apiKey);
        else if (_aiService == AiService.OpenAi)
            _secretService.SaveOpenAiApiKey(apiKey);

        NotifyKeyDependentState();
        OnPropertyChanged(nameof(IsDirty));
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
