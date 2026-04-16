using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Basis.BasisUI;
using Basis.Scripts.Device_Management;
using Basis.Scripts.Translation.Display;
using Basis.Scripts.Translation.Interfaces;
using UnityEngine;

namespace Basis.Scripts.Translation.Voice
{
    /// <summary>
    /// Accumulates decoded PCM audio for a single remote player, detects utterance boundaries
    /// via energy-based voice activity detection, and triggers transcription + translation.
    /// Thread-safe: OnPcmDecoded fires from a worker thread.
    /// </summary>
    public class BasisVoiceAccumulator
    {
        private const int SampleRate = 48000; // matches RemoteOpusSettings.NetworkSampleRate
        private const int Channels = 1;
        private const float MinUtteranceSeconds = 0.5f;
        private const float MaxUtteranceSeconds = 30f;
        private const float SilenceRmsThreshold = 0.01f;

        private readonly ushort _playerId;
        private readonly List<float> _buffer = new();
        private readonly object _lock = new();
        private float _lastAudioTime;
        private float _utteranceGap;
        private bool _hasAudio;

        private ISpeechToTextProvider _sttProvider;
        private ITranslationProvider _translationProvider;
        private readonly SemaphoreSlim _apiSemaphore = new(1, 1);
        private CancellationToken _ct;

        public BasisVoiceAccumulator(ushort playerId, ISpeechToTextProvider sttProvider, ITranslationProvider translationProvider, CancellationToken ct)
        {
            _playerId = playerId;
            _sttProvider = sttProvider;
            _translationProvider = translationProvider;
            _ct = ct;
            _utteranceGap = BasisTranslationSettings.UtteranceGap.RawValue;
            _lastAudioTime = Time.realtimeSinceStartup;
        }

        /// <summary>
        /// Called from the worker thread when decoded PCM arrives for this player.
        /// </summary>
        public void OnPcmReceived(float[] pcmBuffer, int sampleCount)
        {
            float rms = ComputeRms(pcmBuffer, sampleCount);

            lock (_lock)
            {
                if (rms > SilenceRmsThreshold)
                {
                    // Active speech: accumulate
                    int maxSamples = (int)(MaxUtteranceSeconds * SampleRate);
                    int canAdd = Math.Min(sampleCount, maxSamples - _buffer.Count);
                    if (canAdd > 0)
                    {
                        for (int i = 0; i < canAdd; i++)
                        {
                            _buffer.Add(pcmBuffer[i]);
                        }
                    }
                    _lastAudioTime = Time.realtimeSinceStartup;
                    _hasAudio = true;

                    // Force-finalize if we hit the max
                    if (_buffer.Count >= maxSamples)
                    {
                        FinalizeUtterance();
                    }
                }
                else if (_hasAudio)
                {
                    // Silence after speech: check if gap exceeded
                    float elapsed = Time.realtimeSinceStartup - _lastAudioTime;
                    if (elapsed >= _utteranceGap)
                    {
                        FinalizeUtterance();
                    }
                }
            }
        }

        /// <summary>
        /// Should be called periodically (e.g. from Update) to catch utterance endings
        /// when no more audio packets arrive.
        /// </summary>
        public void CheckTimeout()
        {
            lock (_lock)
            {
                if (!_hasAudio || _buffer.Count == 0) return;
                float elapsed = Time.realtimeSinceStartup - _lastAudioTime;
                if (elapsed >= _utteranceGap)
                {
                    FinalizeUtterance();
                }
            }
        }

        private void FinalizeUtterance()
        {
            int minSamples = (int)(MinUtteranceSeconds * SampleRate);
            if (_buffer.Count < minSamples)
            {
                // Too short, discard
                _buffer.Clear();
                _hasAudio = false;
                return;
            }

            float[] audioData = _buffer.ToArray();
            int sampleCount = audioData.Length;
            _buffer.Clear();
            _hasAudio = false;

            // Fire transcription + translation asynchronously
            _ = TranscribeAndTranslateAsync(audioData, sampleCount);
        }

        private async Task TranscribeAndTranslateAsync(float[] audioData, int sampleCount)
        {
            if (!await _apiSemaphore.WaitAsync(0))
            {
                // Another transcription is in progress for this player, skip
                return;
            }

            try
            {
                if (_ct.IsCancellationRequested) return;

                // Encode to WAV
                byte[] wavData = BasisWavEncoder.Encode(audioData, sampleCount, SampleRate, Channels);

                // Transcribe
                string transcribedText = await _sttProvider.TranscribeAsync(wavData, null, _ct);
                if (string.IsNullOrWhiteSpace(transcribedText)) return;

                // Translate
                string targetLang = BasisLocalization.CurrentLanguage;
                if (string.IsNullOrEmpty(targetLang)) targetLang = "en";

                var result = await _translationProvider.TranslateAsync(transcribedText, "auto", targetLang, _ct);
                if (!result.Success || string.IsNullOrWhiteSpace(result.TranslatedText)) return;

                // Display on main thread
                string translated = result.TranslatedText;
                ushort pid = _playerId;
                BasisDeviceManagement.EnqueueOnMainThread(() =>
                {
                    BasisTranslationDisplay.ShowVoiceTranslation(pid, translated);
                });
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                BasisDebug.LogError($"[VoiceAccumulator] Player {_playerId} transcription error: {ex.Message}", BasisDebug.LogTag.Networking);
            }
            finally
            {
                _apiSemaphore.Release();
            }
        }

        private static float ComputeRms(float[] samples, int count)
        {
            float sum = 0f;
            for (int i = 0; i < count; i++)
            {
                sum += samples[i] * samples[i];
            }
            return (float)Math.Sqrt(sum / count);
        }

        public void Dispose()
        {
            lock (_lock)
            {
                _buffer.Clear();
                _hasAudio = false;
            }
            _apiSemaphore.Dispose();
        }
    }
}
