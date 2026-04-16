using System;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Basis.Scripts.Translation.Interfaces;

namespace Basis.Scripts.Translation.Providers
{
    /// <summary>
    /// Runs translation using llama-cli (from llama.cpp) as a persistent subprocess.
    /// The model stays loaded in memory — prompts go in via stdin, translations come back via stdout.
    /// No web service, no HTTP, no sockets. Pure process pipes.
    ///
    /// Requires:
    ///   - llama-cli executable (Windows: llama-cli.exe) from https://github.com/ggerganov/llama.cpp/releases
    ///   - A GGUF model file (e.g., a quantized Llama 3.2 1B or 3B)
    /// </summary>
    public class LocalLlamaProvider : ITranslationProvider, IDisposable
    {
        private Process _process;
        private string _executablePath;
        private string _modelPath;
        private readonly object _lock = new();
        private bool _ready;
        private bool _disposed;

        // Marker written after each response so we know when output is complete
        private const string EndMarker = "###END_OF_TRANSLATION###";

        public string ProviderName => "Local Llama";
        public bool IsConfigured => _ready && _process != null && !_process.HasExited;

        public void Configure(string executablePath, string modelPath)
        {
            _executablePath = executablePath;
            _modelPath = modelPath;
        }

        /// <summary>
        /// Starts the llama-cli process with the model loaded.
        /// Call from a background thread — model loading can take several seconds.
        /// </summary>
        public bool Start()
        {
            Stop();

            if (string.IsNullOrEmpty(_executablePath) || !System.IO.File.Exists(_executablePath))
            {
                BasisDebug.LogError($"[LocalLlama] Executable not found: {_executablePath}", BasisDebug.LogTag.Networking);
                return false;
            }

            if (string.IsNullOrEmpty(_modelPath) || !System.IO.File.Exists(_modelPath))
            {
                BasisDebug.LogError($"[LocalLlama] Model file not found: {_modelPath}", BasisDebug.LogTag.Networking);
                return false;
            }

            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = _executablePath,
                    Arguments = BuildArguments(),
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8
                };

                _process = Process.Start(psi);
                if (_process == null || _process.HasExited)
                {
                    BasisDebug.LogError("[LocalLlama] Failed to start llama-cli process.", BasisDebug.LogTag.Networking);
                    return false;
                }

                // Discard stderr to prevent buffer deadlocks
                _process.BeginErrorReadLine();

                // Wait for the model to load by reading until we see the interactive prompt
                // llama-cli prints "> " when ready for input in interactive mode
                WaitForReady();

                _ready = true;
                BasisDebug.Log($"[LocalLlama] Process started, model loaded: {_modelPath}", BasisDebug.LogTag.Networking);
                return true;
            }
            catch (Exception ex)
            {
                BasisDebug.LogError($"[LocalLlama] Failed to start: {ex.Message}", BasisDebug.LogTag.Networking);
                return false;
            }
        }

        private string BuildArguments()
        {
            // -m: model path
            // -i: interactive mode (stays alive, reads from stdin)
            // --interactive-first: wait for user input before generating
            // -n: max tokens per response
            // --temp: low temperature for deterministic translation
            // --no-display-prompt: don't echo the prompt back
            // -c: context size
            // -t: threads
            int threads = Math.Max(1, Environment.ProcessorCount / 2);
            return $"-m \"{_modelPath}\" -i --interactive-first -n 256 --temp 0.2 --no-display-prompt -c 2048 -t {threads}";
        }

        private void WaitForReady()
        {
            // Read stdout char by char until we see "> " (the interactive prompt)
            // This blocks until the model is fully loaded
            var sb = new StringBuilder();
            var reader = _process.StandardOutput;
            int timeoutMs = 120_000; // 2 minutes for large models
            var sw = Stopwatch.StartNew();

            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                if (_process.HasExited) break;

                int ch = reader.Read();
                if (ch == -1) break;

                sb.Append((char)ch);
                string current = sb.ToString();

                // llama-cli prints "> " when ready for interactive input
                if (current.EndsWith("> ") || current.EndsWith("\n> "))
                {
                    return;
                }
            }
        }

        public void Stop()
        {
            _ready = false;
            if (_process != null && !_process.HasExited)
            {
                try
                {
                    _process.Kill();
                    _process.WaitForExit(5000);
                }
                catch { }
            }
            _process?.Dispose();
            _process = null;
        }

        public async Task<TranslationResult> TranslateAsync(string text, string sourceLanguage, string targetLanguage, CancellationToken ct)
        {
            if (!IsConfigured)
            {
                return new TranslationResult { Success = false };
            }

            if (string.IsNullOrWhiteSpace(text))
            {
                return new TranslationResult { TranslatedText = string.Empty, Success = true };
            }

            return await Task.Run(() => RunTranslation(text, sourceLanguage, targetLanguage, ct), ct);
        }

        private TranslationResult RunTranslation(string text, string sourceLanguage, string targetLanguage, CancellationToken ct)
        {
            lock (_lock)
            {
                if (!IsConfigured)
                {
                    return new TranslationResult { Success = false };
                }

                try
                {
                    string prompt = BuildPrompt(text, sourceLanguage, targetLanguage);

                    // Send prompt to stdin (llama-cli is waiting for input)
                    _process.StandardInput.WriteLine(prompt);
                    _process.StandardInput.Flush();

                    // Read the response until we see the next interactive prompt "> "
                    string response = ReadUntilPrompt(ct);

                    if (string.IsNullOrWhiteSpace(response))
                    {
                        return new TranslationResult { Success = false };
                    }

                    // Clean up the response
                    response = response.Trim();

                    // Remove any trailing prompt artifacts
                    if (response.EndsWith(">"))
                    {
                        response = response.Substring(0, response.Length - 1).Trim();
                    }

                    return new TranslationResult
                    {
                        TranslatedText = response,
                        DetectedSourceLanguage = sourceLanguage,
                        Success = true
                    };
                }
                catch (OperationCanceledException)
                {
                    return new TranslationResult { Success = false };
                }
                catch (Exception ex)
                {
                    BasisDebug.LogError($"[LocalLlama] Translation error: {ex.Message}", BasisDebug.LogTag.Networking);

                    // Process may have died — try to restart
                    if (_process == null || _process.HasExited)
                    {
                        _ready = false;
                        _ = Task.Run(() => Start());
                    }

                    return new TranslationResult { Success = false };
                }
            }
        }

        private static string BuildPrompt(string text, string sourceLanguage, string targetLanguage)
        {
            string sourcePart = sourceLanguage == "auto" ? "" : $" from {sourceLanguage}";
            return $"Translate{sourcePart} to {targetLanguage}. Only output the translation, nothing else:\n{text}";
        }

        private string ReadUntilPrompt(CancellationToken ct)
        {
            var sb = new StringBuilder();
            var reader = _process.StandardOutput;
            int timeoutMs = 30_000;
            var sw = Stopwatch.StartNew();

            while (sw.ElapsedMilliseconds < timeoutMs && !ct.IsCancellationRequested)
            {
                if (_process.HasExited) break;

                // Peek to see if data is available (non-blocking check)
                // Then read character by character
                int ch = reader.Read();
                if (ch == -1) break;

                sb.Append((char)ch);
                string current = sb.ToString();

                // llama-cli prints "\n> " when it's done and waiting for next input
                if (current.EndsWith("\n> ") || current.EndsWith("\r\n> "))
                {
                    // Remove the trailing prompt marker
                    string result = current;
                    if (result.EndsWith("\r\n> "))
                        result = result.Substring(0, result.Length - 4);
                    else if (result.EndsWith("\n> "))
                        result = result.Substring(0, result.Length - 3);
                    return result;
                }
            }

            return sb.ToString();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Stop();
        }
    }
}
