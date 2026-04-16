using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using Basis.Scripts.BasisSdk.Players;
using Basis.Scripts.Device_Management;
using Basis.Scripts.Networking.NetworkedAvatar;
using Basis.Scripts.Networking.Receivers;
using Basis.Scripts.Translation.Chat;
using Basis.Scripts.Translation.Providers;
using Basis.Scripts.Translation.Providers.Whisper;
using Basis.Scripts.Translation.Voice;
using UnityEngine;

namespace Basis.Scripts.Translation
{
    /// <summary>
    /// Central orchestrator for the fully local translation system.
    /// whisper.cpp (native P/Invoke) for STT, llama-cli (subprocess) for translation.
    /// No web services, no HTTP, no internet. Everything runs on the local machine.
    /// </summary>
    public static class BasisTranslationManager
    {
        private static LocalWhisperProvider _whisper;
        private static LocalLlamaProvider _llama;
        private static CancellationTokenSource _cts;
        private static bool _initialized;

        private static readonly ConcurrentDictionary<ushort, BasisVoiceAccumulator> _accumulators = new();

        private static volatile float _lastTimeoutCheck;
        private const float TimeoutCheckInterval = 0.5f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Initialize()
        {
            if (_initialized) return;
            _initialized = true;

            BasisTranslationSettings.LoadAll();

            _whisper = new LocalWhisperProvider();
            _llama = new LocalLlamaProvider();
            _cts = new CancellationTokenSource();

            ConfigureAndStart();

            BasisChatTranslator.Initialize(_llama);

            BasisAudioReceiver.OnPcmDecoded += OnPcmDecoded;
            BasisNetworkPlayer.OnRemotePlayerLeft += OnRemotePlayerLeft;

            // Reconfigure when paths change
            BasisTranslationSettings.WhisperModelPath.OnChanged += _ => LoadWhisperModel();
            BasisTranslationSettings.LlamaExecutablePath.OnChanged += _ => StartLlama();
            BasisTranslationSettings.LlamaModelPath.OnChanged += _ => StartLlama();

            BasisDebug.Log("[BasisTranslation] Local translation system initialized.", BasisDebug.LogTag.Networking);
        }

        private static void ConfigureAndStart()
        {
            LoadWhisperModel();
            StartLlama();
        }

        private static void LoadWhisperModel()
        {
            string modelPath = BasisTranslationSettings.WhisperModelPath.RawValue;
            if (string.IsNullOrEmpty(modelPath)) return;

            _ = Task.Run(() =>
            {
                try { _whisper.LoadModel(modelPath); }
                catch (Exception ex)
                {
                    BasisDebug.LogError($"[BasisTranslation] Whisper load failed: {ex.Message}", BasisDebug.LogTag.Networking);
                }
            });
        }

        private static void StartLlama()
        {
            string exePath = BasisTranslationSettings.LlamaExecutablePath.RawValue;
            string modelPath = BasisTranslationSettings.LlamaModelPath.RawValue;
            if (string.IsNullOrEmpty(exePath) || string.IsNullOrEmpty(modelPath)) return;

            _llama.Configure(exePath, modelPath);

            _ = Task.Run(() =>
            {
                try { _llama.Start(); }
                catch (Exception ex)
                {
                    BasisDebug.LogError($"[BasisTranslation] Llama start failed: {ex.Message}", BasisDebug.LogTag.Networking);
                }
            });
        }

        private static void OnPcmDecoded(ushort playerId, float[] pcmBuffer, int sampleCount)
        {
            if (!BasisTranslationSettings.TranslationEnabled.RawValue) return;
            if (!BasisTranslationSettings.VoiceTranslationEnabled.RawValue) return;
            if (_whisper == null || !_whisper.IsConfigured) return;
            if (_llama == null || !_llama.IsConfigured) return;

            int maxPlayers = (int)BasisTranslationSettings.MaxVoiceTranslationPlayers.RawValue;
            if (maxPlayers > 0 && _accumulators.Count >= maxPlayers && !_accumulators.ContainsKey(playerId))
                return;

            var accumulator = _accumulators.GetOrAdd(playerId, pid =>
                new BasisVoiceAccumulator(pid, _whisper, _llama, _cts.Token));

            float[] copy = new float[sampleCount];
            Array.Copy(pcmBuffer, copy, sampleCount);
            accumulator.OnPcmReceived(copy, sampleCount);

            float now = Time.realtimeSinceStartup;
            if (now - _lastTimeoutCheck >= TimeoutCheckInterval)
            {
                _lastTimeoutCheck = now;
                foreach (var kvp in _accumulators)
                    kvp.Value.CheckTimeout();
            }
        }

        private static void OnRemotePlayerLeft(BasisNetworkPlayer networkPlayer, BasisRemotePlayer remotePlayer)
        {
            if (_accumulators.TryRemove(networkPlayer.playerId, out var accumulator))
                accumulator.Dispose();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Cleanup()
        {
            if (!_initialized) return;

            BasisAudioReceiver.OnPcmDecoded -= OnPcmDecoded;
            BasisNetworkPlayer.OnRemotePlayerLeft -= OnRemotePlayerLeft;

            BasisChatTranslator.Shutdown();

            _cts?.Cancel();
            _cts?.Dispose();
            _cts = null;

            foreach (var kvp in _accumulators)
                kvp.Value.Dispose();
            _accumulators.Clear();

            _whisper?.Dispose();
            _whisper = null;
            _llama?.Dispose();
            _llama = null;

            _initialized = false;
        }
    }
}
