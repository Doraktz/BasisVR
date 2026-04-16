using System.Threading;
using System.Threading.Tasks;

namespace Basis.Scripts.Translation.Interfaces
{
    public struct TranslationResult
    {
        public string TranslatedText;
        public string DetectedSourceLanguage;
        public bool Success;
    }

    /// <summary>
    /// Translates text between languages.
    /// </summary>
    public interface ITranslationProvider
    {
        string ProviderName { get; }
        bool IsConfigured { get; }

        /// <summary>
        /// Translates text from one language to another.
        /// </summary>
        /// <param name="text">The text to translate.</param>
        /// <param name="sourceLanguage">ISO 639-1 code, or "auto" for auto-detection.</param>
        /// <param name="targetLanguage">ISO 639-1 target language code.</param>
        /// <param name="ct">Cancellation token.</param>
        Task<TranslationResult> TranslateAsync(string text, string sourceLanguage, string targetLanguage, CancellationToken ct);
    }
}
