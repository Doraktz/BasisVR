using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Basis.Scripts.Translation.Interfaces;
using UnityEngine;

namespace Basis.Scripts.Translation.Providers.Whisper
{
    /// <summary>
    /// Local speech-to-text provider using whisper.cpp via P/Invoke.
    /// Runs entirely on the local machine — no network calls, no API keys.
    ///
    /// Requirements:
    /// - whisper native library in Unity Plugins folder (whisper.dll / libwhisper.so / libwhisper.dylib)
    /// - A GGML model file (e.g., ggml-base.bin) at the configured model path
    ///
    /// Audio input is resampled from 48 kHz to 16 kHz (Whisper's expected sample rate).
    /// </summary>
    public class LocalWhisperProvider : ISpeechToTextProvider, IDisposable
    {
        private const int WhisperSampleRate = 16000;

        private IntPtr _ctx = IntPtr.Zero;
        private string _modelPath;
        private readonly object _inferenceLock = new();
        private bool _disposed;

        public string ProviderName => "Local Whisper";
        public bool IsConfigured => _ctx != IntPtr.Zero;
        public bool IsLoaded => _ctx != IntPtr.Zero;

        /// <summary>
        /// Load a whisper model from the specified file path.
        /// This can take a few seconds depending on model size.
        /// Call from a background thread to avoid blocking.
        /// </summary>
        public bool LoadModel(string modelPath)
        {
            UnloadModel();

            if (string.IsNullOrEmpty(modelPath) || !System.IO.File.Exists(modelPath))
            {
                BasisDebug.LogError($"[LocalWhisper] Model file not found: {modelPath}", BasisDebug.LogTag.Networking);
                return false;
            }

            try
            {
                _ctx = WhisperNative.whisper_init_from_file(modelPath);
                if (_ctx == IntPtr.Zero)
                {
                    BasisDebug.LogError($"[LocalWhisper] Failed to load model: {modelPath}", BasisDebug.LogTag.Networking);
                    return false;
                }

                _modelPath = modelPath;
                BasisDebug.Log($"[LocalWhisper] Model loaded: {modelPath}", BasisDebug.LogTag.Networking);
                return true;
            }
            catch (DllNotFoundException)
            {
                BasisDebug.LogError("[LocalWhisper] whisper native library not found. Place whisper.dll (Windows), libwhisper.so (Linux), or libwhisper.dylib (macOS) in your Unity Plugins folder.", BasisDebug.LogTag.Networking);
                return false;
            }
            catch (Exception ex)
            {
                BasisDebug.LogError($"[LocalWhisper] Error loading model: {ex.Message}", BasisDebug.LogTag.Networking);
                return false;
            }
        }

        public void UnloadModel()
        {
            if (_ctx != IntPtr.Zero)
            {
                WhisperNative.whisper_free(_ctx);
                _ctx = IntPtr.Zero;
                _modelPath = null;
            }
        }

        public Task<string> TranscribeAsync(byte[] wavData, string languageHint, CancellationToken ct)
        {
            // Run inference on a thread pool thread to avoid blocking
            return Task.Run(() => Transcribe(wavData, languageHint, ct), ct);
        }

        private string Transcribe(byte[] wavData, string languageHint, CancellationToken ct)
        {
            if (_ctx == IntPtr.Zero)
            {
                return string.Empty;
            }

            if (wavData == null || wavData.Length < 44)
            {
                return string.Empty;
            }

            try
            {
                // Decode WAV to float PCM (skip 44-byte header)
                float[] pcm48k = DecodePcmFromWav(wavData);
                if (pcm48k == null || pcm48k.Length == 0)
                {
                    return string.Empty;
                }

                // Resample from 48 kHz to 16 kHz (Whisper expects 16 kHz)
                float[] pcm16k = Resample(pcm48k, 48000, WhisperSampleRate);

                if (ct.IsCancellationRequested) return string.Empty;

                // Run inference (whisper.cpp is not thread-safe per context, so we lock)
                lock (_inferenceLock)
                {
                    if (_ctx == IntPtr.Zero) return string.Empty;

                    var wparams = WhisperNative.whisper_full_default_params(
                        WhisperNative.WhisperSamplingStrategy.WHISPER_SAMPLING_GREEDY);

                    // Configure for real-time use
                    wparams.n_threads = Math.Max(1, SystemInfo.processorCount / 2);
                    wparams.translate = false; // transcribe only, we translate separately
                    wparams.no_context = true;
                    wparams.single_segment = false;
                    wparams.print_special = false;
                    wparams.print_progress = false;
                    wparams.print_realtime = false;
                    wparams.print_timestamps = false;
                    wparams.no_timestamps = true;
                    wparams.suppress_blank = true;
                    wparams.suppress_non_speech_tokens = true;

                    // Set language hint if provided
                    if (!string.IsNullOrEmpty(languageHint))
                    {
                        IntPtr langPtr = Marshal.StringToHGlobalAnsi(languageHint);
                        wparams.language = langPtr;
                        wparams.detect_language = false;

                        int result = WhisperNative.whisper_full(_ctx, wparams, pcm16k, pcm16k.Length);
                        Marshal.FreeHGlobal(langPtr);

                        if (result != 0) return string.Empty;
                    }
                    else
                    {
                        wparams.detect_language = true;
                        wparams.language = IntPtr.Zero;

                        int result = WhisperNative.whisper_full(_ctx, wparams, pcm16k, pcm16k.Length);
                        if (result != 0) return string.Empty;
                    }

                    // Collect all segments
                    int nSegments = WhisperNative.whisper_full_n_segments(_ctx);
                    if (nSegments == 0) return string.Empty;

                    var sb = new StringBuilder();
                    for (int i = 0; i < nSegments; i++)
                    {
                        IntPtr textPtr = WhisperNative.whisper_full_get_segment_text(_ctx, i);
                        if (textPtr != IntPtr.Zero)
                        {
                            string segment = Marshal.PtrToStringAnsi(textPtr);
                            if (!string.IsNullOrWhiteSpace(segment))
                            {
                                sb.Append(segment);
                            }
                        }
                    }

                    return sb.ToString().Trim();
                }
            }
            catch (Exception ex)
            {
                BasisDebug.LogError($"[LocalWhisper] Transcription error: {ex.Message}", BasisDebug.LogTag.Networking);
                return string.Empty;
            }
        }

        /// <summary>
        /// Decode 16-bit PCM samples from a WAV byte array (skips 44-byte header).
        /// Returns float samples in [-1, 1] range.
        /// </summary>
        private static float[] DecodePcmFromWav(byte[] wav)
        {
            if (wav.Length < 44) return null;

            int dataSize = wav.Length - 44;
            int sampleCount = dataSize / 2; // 16-bit = 2 bytes per sample
            float[] pcm = new float[sampleCount];

            for (int i = 0; i < sampleCount; i++)
            {
                int offset = 44 + i * 2;
                short sample = (short)(wav[offset] | (wav[offset + 1] << 8));
                pcm[i] = sample / 32768f;
            }

            return pcm;
        }

        /// <summary>
        /// Simple linear interpolation resampler.
        /// </summary>
        private static float[] Resample(float[] input, int fromRate, int toRate)
        {
            if (fromRate == toRate) return input;

            double ratio = (double)fromRate / toRate;
            int outputLength = (int)(input.Length / ratio);
            float[] output = new float[outputLength];

            for (int i = 0; i < outputLength; i++)
            {
                double srcIndex = i * ratio;
                int idx = (int)srcIndex;
                double frac = srcIndex - idx;

                float s0 = input[idx];
                float s1 = (idx + 1 < input.Length) ? input[idx + 1] : s0;
                output[i] = (float)(s0 + frac * (s1 - s0));
            }

            return output;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            UnloadModel();
        }
    }
}
