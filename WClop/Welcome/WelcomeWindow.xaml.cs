using System.IO;
using System.Windows;
using WClop.Core.DropZone;
using WClop.Core.Hotkeys;
using WClop.Core.Logging;
using WClop.Core.Settings;
using WClop.Hotkeys;
using WClop.Settings;

namespace WClop.Welcome
{
    /// <summary>
    /// Shown the first time WClop runs (it has no window of its own, so without this nothing seems to happen), and from
    /// the tray menu: three things to try, and the switches for what it does on its own. Choices apply on closing.
    /// </summary>
    public partial class WelcomeWindow : Window
    {
        private readonly Action _showSettings;

        internal WelcomeWindow(AppSettings settings, Action apply, Action showSettings)
        {
            _showSettings = showSettings;
            InitializeComponent();
            DataContext = settings;

            var edge = settings.Ui.DropZoneEdge switch
            {
                ScreenEdge.Left => "left edge",
                ScreenEdge.Top => "top",
                ScreenEdge.Bottom => "bottom",
                _ => "right edge",
            };
            DropZoneDetail.Text = settings.Ui.DropZoneEnabled
                ? $"Take any file towards the {edge} of the screen and drop it on the tab that slides out. Scroll while you hold it there to choose how small."
                : "Right-click any file in Explorer and choose \"Optimise with WClop\".";

            var restore = HotkeyCatalog.Commands.First(c => c.Action == HotkeyAction.Restore);
            RestoreDetail.Text = settings.Hotkeys.Enabled && HotkeyCatalog.IsEnabled(HotkeyAction.Restore, settings.Hotkeys)
                ? $"The curved arrow on a card, or {string.Join("+", HotkeyManager.ModifierNames(settings.Hotkeys.Modifiers))}+" +
                  $"{HotkeyCatalog.DisplayKey(HotkeyCatalog.KeyFor(restore, settings.Hotkeys))}, puts the original back."
                : "The curved arrow on a card puts the original back.";

            LaunchAtLoginBox.IsChecked = LaunchAtLogin.IsEnabled;
            LaunchAtLoginBox.Click += (_, _) => SetLaunchAtLogin(LaunchAtLoginBox.IsChecked == true);

            var before = SettingsStore.Snapshot(settings);
            Closed += (_, _) =>
            {
                if (SettingsStore.Snapshot(settings) != before)
                    apply();
            };
        }

        private void SetLaunchAtLogin(bool enabled)
        {
            try
            {
                LaunchAtLogin.SetEnabled(enabled);
            }
            catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or IOException)
            {
                Log.Error("Couldn't change start-at-login", e);
                LaunchAtLoginBox.IsChecked = LaunchAtLogin.IsEnabled;
            }
        }

        private void Settings_Click(object sender, RoutedEventArgs e)
        {
            Close();
            _showSettings();
        }

        private void Done_Click(object sender, RoutedEventArgs e) => Close();
    }
}
