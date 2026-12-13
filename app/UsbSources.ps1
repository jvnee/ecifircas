function Get-EcifircasUsbSources([string]$AppRoot) {
    $files=@('Ecifircas.cs','WindowsBluetooth.cs','HeadphoneBattery.cs','PlaybackRuntime.cs','UsbAdapterPolicy.cs','branding/BrandMotion.cs','BitpoolInteraction.cs','UsbDesktop.cs','UsbPlaybackHealth.cs','UsbDeviceSettings.cs','UsbAudioRouting.cs','native/OutputSwitching.cs',
        'native/AdapterCompatibility.cs','native/DesktopTheme.cs','native/ThemeCatalog.cs','native/ThemeMaterials.cs','native/ThemeColorPopover.cs','native/AppearanceThemesPanel.cs','native/DesktopMotion.cs','native/DesktopActivation.cs','native/BatteryPresenter.cs','native/DesktopShell.cs','native/PlaybackPanel.cs','native/PlaybackModePanel.cs','native/PlaybackControl.cs','native/AudioFormatChoices.cs','native/NoiseControlMotion.cs','native/SonyControl.cs','native/AppLanguages.cs','native/EqualizerEditor.cs','native/EqualizerSliders.cs','native/NoiseControlPanel.cs','native/SettingsSurface.cs','native/TroubleshootingPanel.cs','native/EqualizerPreset.cs','native/EqualizerControlClient.cs')
    $files+=@('native/TelephonyGuard.cs','native/TelephonyGuardPanel.cs','native/DesktopMarkup.cs')
    $files|ForEach-Object{Join-Path $AppRoot $_}
}
