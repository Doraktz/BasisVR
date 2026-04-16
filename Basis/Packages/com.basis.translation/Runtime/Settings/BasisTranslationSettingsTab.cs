using Basis.BasisUI;
using UnityEngine;

namespace Basis.Scripts.Translation.Settings
{
    /// <summary>
    /// Settings tab for the fully local translation system.
    /// No cloud, no API keys, no web services — everything on-machine.
    /// </summary>
    public static class BasisTranslationSettingsTab
    {
        private const string TabKey = "settings.tab.translation";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Register()
        {
            SettingsProvider.ExternalTabs.Add((TabKey, BuildTab));
        }

        private static PanelTabPage BuildTab(PanelTabGroup tabGroup)
        {
            PanelTabPage tab = PanelTabPage.CreateVertical(tabGroup.Descriptor.ContentParent);
            tab.Descriptor.SetTitle(BasisLocalization.Get("settings.translation.title"));

            RectTransform container = tab.Descriptor.ContentParent;

            // ---- Master Toggle ----
            PanelElementDescriptor masterGroup = PanelElementDescriptor.CreateNew(
                PanelElementDescriptor.ElementStyles.Group, container);
            masterGroup.SetTitle(BasisLocalization.Get("settings.translation.master.title"));
            masterGroup.SetDescription(BasisLocalization.Get("settings.translation.master.description"));

            PanelToggle masterToggle = PanelToggle.CreateNewEntry(masterGroup);
            masterToggle.AssignBinding(BasisTranslationSettings.TranslationEnabled);
            masterToggle.Descriptor.SetTitle(BasisLocalization.Get("settings.translation.enabled"));

            // ---- Whisper (Speech-to-Text) ----
            PanelElementDescriptor whisperGroup = PanelElementDescriptor.CreateNew(
                PanelElementDescriptor.ElementStyles.Group, container);
            whisperGroup.SetTitle(BasisLocalization.Get("settings.translation.whisper.title"));
            whisperGroup.SetDescription(BasisLocalization.Get("settings.translation.whisper.description"));

            PanelPasswordField whisperPathField = PanelPasswordField.CreateNewEntry(whisperGroup);
            whisperPathField.Descriptor.SetTitle(BasisLocalization.Get("settings.translation.whisper.modelPath"));
            SetFieldValue(whisperPathField, BasisTranslationSettings.WhisperModelPath.RawValue);
            whisperPathField.OnSubmit += val => BasisTranslationSettings.WhisperModelPath.SetValue(val ?? "");

            // ---- Llama (Translation) ----
            PanelElementDescriptor llamaGroup = PanelElementDescriptor.CreateNew(
                PanelElementDescriptor.ElementStyles.Group, container);
            llamaGroup.SetTitle(BasisLocalization.Get("settings.translation.llama.title"));
            llamaGroup.SetDescription(BasisLocalization.Get("settings.translation.llama.description"));

            PanelPasswordField llamaExeField = PanelPasswordField.CreateNewEntry(llamaGroup);
            llamaExeField.Descriptor.SetTitle(BasisLocalization.Get("settings.translation.llama.exePath"));
            SetFieldValue(llamaExeField, BasisTranslationSettings.LlamaExecutablePath.RawValue);
            llamaExeField.OnSubmit += val => BasisTranslationSettings.LlamaExecutablePath.SetValue(val ?? "");

            PanelPasswordField llamaModelField = PanelPasswordField.CreateNewEntry(llamaGroup);
            llamaModelField.Descriptor.SetTitle(BasisLocalization.Get("settings.translation.llama.modelPath"));
            SetFieldValue(llamaModelField, BasisTranslationSettings.LlamaModelPath.RawValue);
            llamaModelField.OnSubmit += val => BasisTranslationSettings.LlamaModelPath.SetValue(val ?? "");

            // ---- Feature Toggles ----
            PanelElementDescriptor featuresGroup = PanelElementDescriptor.CreateNew(
                PanelElementDescriptor.ElementStyles.Group, container);
            featuresGroup.SetTitle(BasisLocalization.Get("settings.translation.features.title"));

            PanelToggle chatToggle = PanelToggle.CreateNewEntry(featuresGroup);
            chatToggle.AssignBinding(BasisTranslationSettings.ChatTranslationEnabled);
            chatToggle.Descriptor.SetTitle(BasisLocalization.Get("settings.translation.chat.enabled"));

            PanelToggle voiceToggle = PanelToggle.CreateNewEntry(featuresGroup);
            voiceToggle.AssignBinding(BasisTranslationSettings.VoiceTranslationEnabled);
            voiceToggle.Descriptor.SetTitle(BasisLocalization.Get("settings.translation.voice.enabled"));

            // ---- Voice Settings ----
            PanelElementDescriptor voiceGroup = PanelElementDescriptor.CreateNew(
                PanelElementDescriptor.ElementStyles.Group, container);
            voiceGroup.SetTitle(BasisLocalization.Get("settings.translation.voice.title"));
            voiceGroup.SetDescription(BasisLocalization.Get("settings.translation.voice.description"));

            PanelSlider.CreateEntryAndBind(
                voiceGroup,
                new PanelSlider.SliderSettings
                {
                    Title = BasisLocalization.Get("settings.translation.voice.gap"),
                    SliderMin = 0.3f,
                    SliderMax = 2.0f,
                    UseWholeNumbers = false,
                    DecimalPlaces = 1
                },
                BasisTranslationSettings.UtteranceGap);

            PanelSlider.CreateEntryAndBind(
                voiceGroup,
                new PanelSlider.SliderSettings
                {
                    Title = BasisLocalization.Get("settings.translation.voice.maxPlayers"),
                    SliderMin = 1,
                    SliderMax = 10,
                    UseWholeNumbers = true,
                    DecimalPlaces = 0
                },
                BasisTranslationSettings.MaxVoiceTranslationPlayers);

            return tab;
        }

        private static void SetFieldValue(PanelPasswordField field, string value)
        {
            if (!string.IsNullOrEmpty(value))
                field.SetPassword(value);
        }
    }
}
