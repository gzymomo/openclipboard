using OpenClipboard.App.Services;
using Xunit;

namespace OpenClipboard.App.Tests;

public sealed class LocalizationServiceTests
{
    [Fact]
    public void SequenceLabelsAreTranslatedInEverySupportedLanguage()
    {
        var localization = new LocalizationService("en-US");
        string[] keys =
        [
            "Sequence_StartRecording", "Sequence_StopRecording", "Sequence_Active",
            "Sequence_PasteInOrder", "Sequence_Tooltip", "Sequence_RecordingHint",
            "Sequence_ReadyHint", "Sequence_Completed", "Sequence_Cancelled",
            "Sequence_Empty", "Sequence_Unavailable", "Sequence_AdvanceFailed"
        ];

        foreach (var language in localization.Languages)
        {
            localization.SetLanguage(language.Code);
            foreach (var key in keys)
            {
                var value = localization.Get(key);
                Assert.False(string.IsNullOrWhiteSpace(value), $"{language.Code}/{key} is empty");
                Assert.NotEqual(key, value);
            }
        }
    }

    [Fact]
    public void StatusAndHotkeyMessagesAreTranslatedInEverySupportedLanguage()
    {
        var localization = new LocalizationService("en-US");
        string[] keys =
        [
            "Status_HotkeyUnavailable", "Status_OpenHistoryFailed", "Status_Saved",
            "Status_UpdateHistoryFailed", "Status_CopyFailed", "Status_Copied",
            "Status_FavoriteFailed", "Status_FavoriteAdded", "Status_FavoriteRemoved",
            "Status_DeleteFailed", "Status_Deleted", "Status_ClearFailed", "Status_Cleared",
            "Status_SearchFailed", "Status_PreferencesFailed", "Status_StartupEnabled",
            "Status_StartupDisabled", "Status_StartupFailed", "Status_StartupUnavailable",
            "Hotkey_AccessibilityNeeded", "Hotkey_Duplicate", "Hotkey_Required",
            "Hotkey_UnsupportedModifier", "Hotkey_UnsupportedKey", "Hotkey_ListenerStopped"
        ];

        foreach (var language in localization.Languages)
        {
            localization.SetLanguage(language.Code);
            foreach (var key in keys)
            {
                var value = localization.Get(key);
                Assert.False(string.IsNullOrWhiteSpace(value), $"{language.Code}/{key} is empty");
                Assert.NotEqual(key, value);
            }
        }
    }

    [Fact]
    public void LoadsEverySupportedLanguageAndFallsBackForNewCrossPlatformLabels()
    {
        var localization = new LocalizationService("zh-CN");

        Assert.Equal("设置", localization.Get("CrossPlatform_Settings"));
        Assert.NotEqual("SettingWindow_General_Language", localization.Get("SettingWindow_General_Language"));

        foreach (var language in localization.Languages)
        {
            localization.SetLanguage(language.Code);
            Assert.NotEqual("SettingWindow_General_Language", localization.Get("SettingWindow_General_Language"));
            if (language.Code != "en-US")
            {
                Assert.NotEqual("Save", localization.Get("CrossPlatform_Save"));
            }
        }
    }
}
