using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using IPhoneMirror.App.Localization;
using IPhoneMirror.App.ViewModels;
using IPhoneMirror.App.Windows;

namespace IPhoneMirror.App.Runtime.Tests;

internal static partial class Program
{
    private static int RunAboutUsabilityTests(string output)
    {
        Directory.CreateDirectory(output);
        var app = new App { IsUiPreviewMode = true, ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.InitializeComponent();
        var fixture = Path.Combine(Path.GetFullPath(output), "native-log.txt");
        File.WriteAllText(fixture, string.Empty);
        var previousLogFile = Environment.GetEnvironmentVariable("IPHONE_MIRROR_LOG_FILE");
        MainWindow owner;
        try
        {
            Environment.SetEnvironmentVariable("IPHONE_MIRROR_LOG_FILE", fixture);
            owner = CreateWorkspaceTestWindow(app, includeNativePreview: false);
        }
        finally { Environment.SetEnvironmentVariable("IPHONE_MIRROR_LOG_FILE", previousLogFile); }
        var vm = (MainViewModel)owner.DataContext;
        var about = new AboutWindow(app, vm) { Owner = owner };
        void Publish(string text) => typeof(MainViewModel).GetProperty(nameof(MainViewModel.LogText))!
            .SetValue(vm, text);
        void Click(string name) => ((Button)about.FindName(name)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        try
        {
            about.Show();
            AdvanceDispatcher(TimeSpan.FromMilliseconds(150));
            var log = (TextBox)about.FindName("LiveLogTextBox");
            var timer = (DispatcherTimer)KeyboardField(about, "_logTimer");
            var entries = string.Join('\n', Enumerable.Range(0, 50).Select(index =>
                $"{index:000} [thread={new string('x', 75)}] Capture message that must remain readable."));
            Publish(entries);
            DrainDispatcher();
            log.Select(30, 16);
            var selected = log.SelectedText;
            InteractionAssert(about.IsLogPaused && !timer.IsEnabled,
                "Selecting log text must pause updates before they can replace the selection.");
            Publish("New entry received while the user is reading.");
            DrainDispatcher();
            InteractionAssert(log.Text == entries && log.SelectedText == selected,
                "An incoming log update replaced the paused text or selection.");
            about.Hide(); about.Show();
            DrainDispatcher();
            InteractionAssert(about.IsLogPaused && !timer.IsEnabled && log.Text == entries,
                "Hiding and showing the About window lost the user's paused log.");
            Click("LogPauseButton");
            DrainDispatcher();
            InteractionAssert(!about.IsLogPaused && timer.IsEnabled && log.SelectionLength == 0 &&
                log.Text == vm.LogText && log.Text.Contains("New entry"),
                "Resuming must show the latest entries and release the old selection.");
            Click("LogPauseButton");
            Click("LogClearButton");
            DrainDispatcher();
            InteractionAssert(about.IsLogPaused && log.Text == LocalizationService.Get("LogViewCleared"),
                "Clear view must work while paused without resuming log updates.");
            Publish(entries);
            DrainDispatcher();
            InteractionAssert(log.Text == LocalizationService.Get("LogViewCleared"),
                "A paused, cleared view was repopulated by an incoming update.");
            Click("LogPauseButton");
            DrainDispatcher();
            log.ScrollToEnd();
            log.UpdateLayout();
            InteractionAssert(log.ExtentWidth <= log.ViewportWidth + 2 && log.Text == entries,
                "Long log entries require horizontal scrolling or lose their original text.");
            log.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, 120)
                { RoutedEvent = Mouse.PreviewMouseWheelEvent });
            DrainDispatcher();
            InteractionAssert(about.IsLogPaused && !timer.IsEnabled,
                "Scrolling back through the log must pause incoming updates.");
            InteractionAssert((string)((Button)about.FindName("LogPauseButton")).Content == LocalizationService.Get("LogResume"),
                "A paused log must offer a visible Resume action.");
            SaveWindowRender(about, Path.Combine(output, "paused-readable-log.png"));

            InteractionAssert(about.FindName("CheckUpdatesButton") is null,
                "About still offers an upstream update check.");
            about.Close();
            InteractionAssert(!timer.IsEnabled, "Closing About must stop log polling.");
            File.WriteAllText(Path.Combine(output, "usability-results.json"), JsonSerializer.Serialize(new
            {
                selectionPreserved = true, pausedViewStable = true, clearWhilePaused = true,
                resumeShowsLatest = true, wrappedLogTextPreserved = true, scrollBackPauses = true,
            }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("PASS About usability: stable paused log selection, wrap, clear/resume, scroll-back pause, and log polling stops on close.");
            return 0;
        }
        finally
        {
            about.Close();
            CloseWorkspaceTestWindow(owner);
            app.Shutdown();
        }
    }
}
