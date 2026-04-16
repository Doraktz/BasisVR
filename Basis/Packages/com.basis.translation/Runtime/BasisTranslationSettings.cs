namespace Basis.Scripts.Translation
{
    /// <summary>
    /// Persisted settings for the local translation system.
    /// All processing is fully on-machine — no web services, no API keys, no internet.
    /// Uses whisper.cpp for speech-to-text and llama.cpp for translation.
    /// </summary>
    public static class BasisTranslationSettings
    {
        /// <summary>Master toggle for the entire translation system.</summary>
        public static BasisSettingsBinding<bool> TranslationEnabled =
            new("translation_enabled", new BasisPlatformDefault<bool>(false));

        /// <summary>Enable translation of incoming chat messages.</summary>
        public static BasisSettingsBinding<bool> ChatTranslationEnabled =
            new("translation_chat_enabled", new BasisPlatformDefault<bool>(true));

        /// <summary>Enable speech-to-text transcription and translation of voice.</summary>
        public static BasisSettingsBinding<bool> VoiceTranslationEnabled =
            new("translation_voice_enabled", new BasisPlatformDefault<bool>(true));

        // ---- Whisper (local STT) ----

        /// <summary>
        /// Path to the whisper.cpp GGML model file.
        /// e.g. "C:/Models/ggml-base.bin"
        /// </summary>
        public static BasisSettingsBinding<string> WhisperModelPath =
            new("translation_whisper_model_path", new BasisPlatformDefault<string>(""));

        // ---- Llama (local translation) ----

        /// <summary>
        /// Path to the llama-cli executable (llama-cli.exe on Windows).
        /// Download from https://github.com/ggerganov/llama.cpp/releases
        /// </summary>
        public static BasisSettingsBinding<string> LlamaExecutablePath =
            new("translation_llama_exe_path", new BasisPlatformDefault<string>(""));

        /// <summary>
        /// Path to a GGUF translation model file.
        /// Recommended: quantized Llama 3.2 1B or 3B for fast translation.
        /// </summary>
        public static BasisSettingsBinding<string> LlamaModelPath =
            new("translation_llama_model_path", new BasisPlatformDefault<string>(""));

        // ---- Voice ----

        /// <summary>
        /// Silence gap in seconds that marks the end of an utterance.
        /// </summary>
        public static BasisSettingsBinding<float> UtteranceGap =
            new("translation_utterance_gap", new BasisPlatformDefault<float>(0.8f));

        /// <summary>
        /// Maximum number of remote players to simultaneously translate voice for.
        /// </summary>
        public static BasisSettingsBinding<float> MaxVoiceTranslationPlayers =
            new("translation_max_voice_players", new BasisPlatformDefault<float>(3));

        public static void LoadAll()
        {
            TranslationEnabled.LoadBindingValue();
            ChatTranslationEnabled.LoadBindingValue();
            VoiceTranslationEnabled.LoadBindingValue();
            WhisperModelPath.LoadBindingValue();
            LlamaExecutablePath.LoadBindingValue();
            LlamaModelPath.LoadBindingValue();
            UtteranceGap.LoadBindingValue();
            MaxVoiceTranslationPlayers.LoadBindingValue();
        }
    }
}
