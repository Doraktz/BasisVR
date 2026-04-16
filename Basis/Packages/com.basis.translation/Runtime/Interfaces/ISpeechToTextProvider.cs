using System.Threading;
using System.Threading.Tasks;

namespace Basis.Scripts.Translation.Interfaces
{
    /// <summary>
    /// Transcribes audio data (WAV) to text.
    /// </summary>
    public interface ISpeechToTextProvider
    {
        string ProviderName { get; }
        bool IsConfigured { get; }

        /// <summary>
        /// Transcribes WAV audio data to text.
        /// </summary>
        /// <param name="wavData">Complete WAV file bytes (header + PCM samples).</param>
        /// <param name="languageHint">Optional ISO 639-1 language code hint. Null for auto-detect.</param>
        /// <param name="ct">Cancellation token.</param>
        /// <returns>Transcribed text, or empty string on failure.</returns>
        Task<string> TranscribeAsync(byte[] wavData, string languageHint, CancellationToken ct);
    }
}
