using System;

namespace Basis.Scripts.Translation.Voice
{
    /// <summary>
    /// Converts PCM float samples to a WAV byte array suitable for Whisper API upload.
    /// </summary>
    public static class BasisWavEncoder
    {
        /// <summary>
        /// Encodes float PCM samples to a complete WAV file (header + 16-bit PCM data).
        /// </summary>
        /// <param name="pcmSamples">Float samples in [-1, 1] range.</param>
        /// <param name="sampleCount">Number of samples to encode from the array.</param>
        /// <param name="sampleRate">Sample rate (e.g. 48000).</param>
        /// <param name="channels">Number of channels (1 = mono).</param>
        /// <returns>Complete WAV file as byte array.</returns>
        public static byte[] Encode(float[] pcmSamples, int sampleCount, int sampleRate, int channels)
        {
            const int bitsPerSample = 16;
            int bytesPerSample = bitsPerSample / 8;
            int dataSize = sampleCount * channels * bytesPerSample;
            int fileSize = 44 + dataSize; // 44-byte header + PCM data

            byte[] wav = new byte[fileSize];
            int offset = 0;

            // RIFF header
            WriteString(wav, ref offset, "RIFF");
            WriteInt32(wav, ref offset, fileSize - 8); // file size minus RIFF header
            WriteString(wav, ref offset, "WAVE");

            // fmt sub-chunk
            WriteString(wav, ref offset, "fmt ");
            WriteInt32(wav, ref offset, 16); // sub-chunk size (16 for PCM)
            WriteInt16(wav, ref offset, 1); // audio format (1 = PCM)
            WriteInt16(wav, ref offset, (short)channels);
            WriteInt32(wav, ref offset, sampleRate);
            WriteInt32(wav, ref offset, sampleRate * channels * bytesPerSample); // byte rate
            WriteInt16(wav, ref offset, (short)(channels * bytesPerSample)); // block align
            WriteInt16(wav, ref offset, (short)bitsPerSample);

            // data sub-chunk
            WriteString(wav, ref offset, "data");
            WriteInt32(wav, ref offset, dataSize);

            // Convert float samples to 16-bit PCM
            for (int i = 0; i < sampleCount; i++)
            {
                float sample = pcmSamples[i];
                // Clamp to [-1, 1]
                if (sample > 1f) sample = 1f;
                else if (sample < -1f) sample = -1f;

                short intSample = (short)(sample * 32767f);
                wav[offset++] = (byte)(intSample & 0xFF);
                wav[offset++] = (byte)((intSample >> 8) & 0xFF);
            }

            return wav;
        }

        private static void WriteString(byte[] buffer, ref int offset, string value)
        {
            for (int i = 0; i < value.Length; i++)
            {
                buffer[offset++] = (byte)value[i];
            }
        }

        private static void WriteInt32(byte[] buffer, ref int offset, int value)
        {
            buffer[offset++] = (byte)(value & 0xFF);
            buffer[offset++] = (byte)((value >> 8) & 0xFF);
            buffer[offset++] = (byte)((value >> 16) & 0xFF);
            buffer[offset++] = (byte)((value >> 24) & 0xFF);
        }

        private static void WriteInt16(byte[] buffer, ref int offset, short value)
        {
            buffer[offset++] = (byte)(value & 0xFF);
            buffer[offset++] = (byte)((value >> 8) & 0xFF);
        }
    }
}
