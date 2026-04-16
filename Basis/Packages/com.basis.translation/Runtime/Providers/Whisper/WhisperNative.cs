using System;
using System.Runtime.InteropServices;

namespace Basis.Scripts.Translation.Providers.Whisper
{
    /// <summary>
    /// P/Invoke bindings for whisper.cpp native library.
    /// The native library (whisper.dll / libwhisper.so / libwhisper.dylib) must be placed
    /// in the Unity Plugins folder for the target platform.
    ///
    /// Download pre-built binaries from: https://github.com/ggerganov/whisper.cpp/releases
    /// Download GGML model files from: https://huggingface.co/ggerganov/whisper.cpp
    ///   - ggml-tiny.bin   (~75 MB)  — fastest, lowest quality
    ///   - ggml-base.bin   (~148 MB) — good balance for real-time
    ///   - ggml-small.bin  (~466 MB) — better accuracy
    ///   - ggml-medium.bin (~1.5 GB) — high accuracy
    ///   - ggml-large-v3.bin (~3 GB) — best accuracy
    /// </summary>
    public static class WhisperNative
    {
        private const string LibraryName = "whisper";

        // ===================== Context lifecycle =====================

        /// <summary>
        /// Initialize a whisper context from a model file path.
        /// Returns IntPtr.Zero on failure.
        /// </summary>
        [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
        public static extern IntPtr whisper_init_from_file(string path_model);

        /// <summary>
        /// Free a whisper context and all associated resources.
        /// </summary>
        [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
        public static extern void whisper_free(IntPtr ctx);

        // ===================== Full inference =====================

        /// <summary>
        /// Run full whisper inference on the provided audio samples.
        /// Audio must be 16 kHz mono float PCM.
        /// Returns 0 on success.
        /// </summary>
        [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
        public static extern int whisper_full(IntPtr ctx, WhisperFullParams wparams, float[] samples, int n_samples);

        /// <summary>
        /// Get default parameters for the specified sampling strategy.
        /// </summary>
        [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
        public static extern WhisperFullParams whisper_full_default_params(WhisperSamplingStrategy strategy);

        // ===================== Results =====================

        /// <summary>
        /// Number of text segments in the last inference result.
        /// </summary>
        [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
        public static extern int whisper_full_n_segments(IntPtr ctx);

        /// <summary>
        /// Get the text of the specified segment. Returns a pointer to a null-terminated UTF-8 string.
        /// The string is owned by the context and is valid until the next call to whisper_full.
        /// </summary>
        [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr whisper_full_get_segment_text(IntPtr ctx, int i_segment);

        /// <summary>
        /// Get the detected language id from the last inference.
        /// </summary>
        [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
        public static extern int whisper_full_lang_id(IntPtr ctx);

        /// <summary>
        /// Get the short string of the specified language id (e.g., "en", "ja").
        /// </summary>
        [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr whisper_lang_str(int id);

        // ===================== Enums / Structs =====================

        public enum WhisperSamplingStrategy
        {
            WHISPER_SAMPLING_GREEDY = 0,
            WHISPER_SAMPLING_BEAM_SEARCH = 1,
        }

        /// <summary>
        /// Parameters for whisper_full. This struct must match the whisper.cpp C layout.
        /// Only the fields we need to set are exposed; the rest use defaults from whisper_full_default_params.
        /// Note: This is a simplified version. The full struct has many more fields.
        /// We marshal it as sequential to match the C memory layout.
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct WhisperFullParams
        {
            public WhisperSamplingStrategy strategy;

            public int n_threads;
            public int n_max_text_ctx;
            public int offset_ms;
            public int duration_ms;

            [MarshalAs(UnmanagedType.U1)]
            public bool translate;
            [MarshalAs(UnmanagedType.U1)]
            public bool no_context;
            [MarshalAs(UnmanagedType.U1)]
            public bool no_timestamps;
            [MarshalAs(UnmanagedType.U1)]
            public bool single_segment;
            [MarshalAs(UnmanagedType.U1)]
            public bool print_special;
            [MarshalAs(UnmanagedType.U1)]
            public bool print_progress;
            [MarshalAs(UnmanagedType.U1)]
            public bool print_realtime;
            [MarshalAs(UnmanagedType.U1)]
            public bool print_timestamps;

            [MarshalAs(UnmanagedType.U1)]
            public bool token_timestamps;
            public float thold_pt;
            public float thold_ptsum;
            public int max_len;
            [MarshalAs(UnmanagedType.U1)]
            public bool split_on_word;
            public int max_tokens;

            [MarshalAs(UnmanagedType.U1)]
            public bool speed_up; // deprecated but present in struct
            [MarshalAs(UnmanagedType.U1)]
            public bool debug_mode;
            public int audio_ctx;

            [MarshalAs(UnmanagedType.U1)]
            public bool tdrz_enable;

            [MarshalAs(UnmanagedType.U1)]
            public bool suppress_regex;

            public IntPtr initial_prompt;
            public IntPtr prompt_tokens;
            public int prompt_n_tokens;

            public IntPtr language;
            [MarshalAs(UnmanagedType.U1)]
            public bool detect_language;

            [MarshalAs(UnmanagedType.U1)]
            public bool suppress_blank;
            [MarshalAs(UnmanagedType.U1)]
            public bool suppress_non_speech_tokens;

            public float temperature;
            public float max_initial_ts;
            public float length_penalty;

            public int temperature_inc_count;
            public float temperature_inc;

            public float entropy_thold;
            public float logprob_thold;
            public float no_speech_thold;

            // greedy params
            public int greedy_best_of;

            // beam search params
            public int beam_search_beam_size;
            public float beam_search_patience;
        }
    }
}
