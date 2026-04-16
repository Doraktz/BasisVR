using Basis.Scripts.BasisSdk.Players;
using Basis.Scripts.Device_Management;
using Basis.Scripts.Networking;
using Basis.Scripts.Networking.NetworkedAvatar;
using Basis.Scripts.UI.NamePlate;

namespace Basis.Scripts.Translation.Display
{
    /// <summary>
    /// Manages displaying translated text on remote player nameplates.
    /// </summary>
    public static class BasisTranslationDisplay
    {
        /// <summary>
        /// Shows a translated chat message above the player's nameplate.
        /// Formatted as original text + translated text below it.
        /// Must be called on the main thread.
        /// </summary>
        public static void ShowChatTranslation(ushort playerId, string originalText, string translatedText)
        {
            BasisRemoteNamePlate nameplate = GetNameplate(playerId);
            if (nameplate == null) return;

            string display = $"{originalText}\n<size=80%><color=#AADDFF>{translatedText}</color></size>";
            nameplate.SetChatText(display);
        }

        /// <summary>
        /// Shows a voice transcription/translation above the player's nameplate.
        /// Only the translated text is shown (there is no visible "original" for voice).
        /// Must be called on the main thread.
        /// </summary>
        public static void ShowVoiceTranslation(ushort playerId, string translatedText)
        {
            BasisRemoteNamePlate nameplate = GetNameplate(playerId);
            if (nameplate == null) return;

            string display = $"<size=80%><color=#AADDFF>{translatedText}</color></size>";
            nameplate.SetChatText(display);
        }

        private static BasisRemoteNamePlate GetNameplate(ushort playerId)
        {
            if (!BasisNetworkPlayers.Players.TryGetValue(playerId, out BasisNetworkPlayer networkPlayer))
                return null;

            if (networkPlayer.Player is BasisRemotePlayer remotePlayer)
                return remotePlayer.RemoteNamePlate;

            return null;
        }
    }
}
