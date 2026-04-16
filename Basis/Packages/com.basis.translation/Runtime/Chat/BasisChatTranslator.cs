using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using Basis.BasisUI;
using Basis.Scripts.Device_Management;
using Basis.Scripts.Translation.Display;
using Basis.Scripts.Translation.Interfaces;

namespace Basis.Scripts.Translation.Chat
{
    /// <summary>
    /// Hooks into the chat system to translate incoming messages via a local LLM.
    /// </summary>
    public static class BasisChatTranslator
    {
        private static ITranslationProvider _provider;
        private static CancellationTokenSource _cts;

        private static readonly ConcurrentDictionary<string, string> _cache = new();
        private const int MaxCacheSize = 200;

        public static void Initialize(ITranslationProvider provider)
        {
            _provider = provider;
            _cts = new CancellationTokenSource();
            BasisNetworkHandleChat.OnChatMessageReceived += OnChatReceived;
        }

        public static void Shutdown()
        {
            BasisNetworkHandleChat.OnChatMessageReceived -= OnChatReceived;
            _cts?.Cancel();
            _cts?.Dispose();
            _cts = null;
            _cache.Clear();
        }

        private static void OnChatReceived(ushort senderId, string message)
        {
            if (!BasisTranslationSettings.TranslationEnabled.RawValue) return;
            if (!BasisTranslationSettings.ChatTranslationEnabled.RawValue) return;
            if (string.IsNullOrWhiteSpace(message)) return;
            if (_provider == null || !_provider.IsConfigured) return;

            string targetLang = BasisLocalization.CurrentLanguage;
            if (string.IsNullOrEmpty(targetLang)) targetLang = "en";

            string cacheKey = $"{message}|{targetLang}";
            if (_cache.TryGetValue(cacheKey, out string cached))
            {
                BasisDeviceManagement.EnqueueOnMainThread(() =>
                {
                    BasisTranslationDisplay.ShowChatTranslation(senderId, message, cached);
                });
                return;
            }

            _ = TranslateAndDisplayAsync(senderId, message, targetLang, cacheKey);
        }

        private static async Task TranslateAndDisplayAsync(ushort senderId, string originalMessage, string targetLang, string cacheKey)
        {
            try
            {
                var result = await _provider.TranslateAsync(originalMessage, "auto", targetLang, _cts.Token);
                if (!result.Success || string.IsNullOrWhiteSpace(result.TranslatedText)) return;

                if (string.Equals(result.TranslatedText.Trim(), originalMessage.Trim(), StringComparison.OrdinalIgnoreCase))
                    return;

                if (_cache.Count >= MaxCacheSize) _cache.Clear();
                _cache[cacheKey] = result.TranslatedText;

                BasisDeviceManagement.EnqueueOnMainThread(() =>
                {
                    BasisTranslationDisplay.ShowChatTranslation(senderId, originalMessage, result.TranslatedText);
                });
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                BasisDebug.LogError($"[BasisChatTranslator] Translation error: {ex.Message}", BasisDebug.LogTag.Networking);
            }
        }
    }
}
