using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;

namespace IPhoneMirror.App.Runtime.Tests;

internal static partial class Program
{
    private static int RunDriverConsistencyAudit(string sourceRoot, string assemblyPath, string output, string? onlyCulture = null)
    {
        // Keep batch UI verification independent of display-driver teardown.
        System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        Directory.CreateDirectory(output);
        Assembly.Load("Wpf.Ui");
        var assembly = Assembly.LoadFrom(Path.GetFullPath(assemblyPath));
        // Initialize compiled resources through the same entry point as the executable.
        // Preview mode bypasses driver startup and device discovery.
        var app = (Application)Activator.CreateInstance(assembly.GetType("IPhoneMirror.DriverInstaller.App")!)!;
        app.GetType().GetProperty("IsUiPreviewMode", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(app, true);
        app.GetType().GetMethod("InitializeComponent")!.Invoke(app, null);
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var findings = new HashSet<string>();
        var failures = new List<string>();
        var count = 0;
        using var bindingTrace = new AuditTraceListener();
        System.Diagnostics.PresentationTraceSources.DataBindingSource.Listeners.Add(bindingTrace);
        System.Diagnostics.PresentationTraceSources.DataBindingSource.Switch.Level = System.Diagnostics.SourceLevels.Warning;
        var themeService = assembly.GetType("IPhoneMirror.DriverInstaller.Services.DriverThemeService")!;
        var themeMode = assembly.GetType("IPhoneMirror.DriverInstaller.Services.DriverThemeMode")!;
        var localizationService = assembly.GetType("IPhoneMirror.DriverInstaller.Services.DriverLocalization")!;
        var initialize = localizationService.GetMethod("Initialize", BindingFlags.Static | BindingFlags.NonPublic)!;
        var appearance = assembly.GetType("IPhoneMirror.UI.Services.AccessibilityAppearance")!
            .GetMethod("Apply", BindingFlags.Static | BindingFlags.NonPublic)!;
        var combinations = new List<object>();
        ResourceDictionary? localization = null;
        foreach (var culture in (onlyCulture is not null ? new[] { onlyCulture } : QuickLayoutAudit ? new[] { "en-US" } : IPhoneMirror.UI.Services.SupportedUiCultures.All))
        foreach (var theme in (QuickLayoutAudit ? new[] { "Light" } : new[] { "Light", "Dark" }))
        foreach (var textScale in (QuickLayoutAudit ? new[] { 1d } : new[] { 1d, 2d }))
        {
            initialize.Invoke(null, [new[] { "--language", culture }]);
            if (localization != null) app.Resources.MergedDictionaries.Remove(localization);
            localization = new ResourceDictionary { Source = new Uri($"/{assembly.GetName().Name};component/Localization/Strings.{culture}.xaml", UriKind.Relative) };
            app.Resources.MergedDictionaries.Insert(0, localization);
            themeService.GetMethod("Apply", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [Enum.Parse(themeMode, theme), false]);
            appearance.Invoke(null, [app, (double?)textScale, (bool?)false]);
            if (app.FindResource("AppFontFamily") is not System.Windows.Media.FontFamily font ||
                !font.Source.Contains(culture == "ja-JP" ? "Yu Gothic UI" : "Microsoft YaHei UI"))
                throw new InvalidOperationException("Driver font fallback disagrees with the selected language: " + culture);
            Window Construct(string name, params object?[] arguments) => (Window)Activator.CreateInstance(
                assembly.GetType("IPhoneMirror.DriverInstaller." + name)!, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                null, arguments, null)!;
            var owner = Construct("MainWindow");
            var loaded = owner.GetType().GetMethod("OnLoaded", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)!;
            owner.Loaded -= (RoutedEventHandler)Delegate.CreateDelegate(typeof(RoutedEventHandler), owner, loaded);
            var auditDevice = CreateDriverAuditDevice(assembly);
            ((System.Collections.IList)owner.GetType().GetProperty("ConnectedDevices")!.GetValue(owner)!).Add(auditDevice);
            owner.GetType().GetProperty("SelectedDevice")!.SetValue(owner, auditDevice);
            app.MainWindow = owner;
            owner.Show();
            try
            {
                owner.Opacity = 0.63;
                themeService.GetMethod("Apply", BindingFlags.Static | BindingFlags.NonPublic)!
                    .Invoke(null, [Enum.Parse(themeMode, theme), false]);
                var themeWait = System.Diagnostics.Stopwatch.StartNew();
                do { AdvanceDispatcher(TimeSpan.FromMilliseconds(100)); }
                while (Math.Abs(owner.Opacity - 0.63) > 0.001 && themeWait.Elapsed < TimeSpan.FromSeconds(4));
                if (Math.Abs(owner.Opacity - 0.63) > 0.001)
                    throw new InvalidOperationException($"Driver theme transition overwrote window opacity: {owner.Opacity}, base={owner.GetAnimationBaseValue(UIElement.OpacityProperty)}; assembly={assembly.Location}.");
                owner.Opacity = 1;
                // Applying the theme above restores the real Windows text scale.
                // Reapply the simulated scale only after that transition finishes.
                appearance.Invoke(null, [app, (double?)textScale, (bool?)false]);
                owner.UpdateLayout();
                var actualTitle = Visuals(owner).OfType<System.Windows.Controls.TextBlock>()
                    .Single(block => block.Text == (string)app.FindResource("AppTitle"));
                if (Math.Abs(actualTitle.FontSize - (textScale == 1 ? 22 : 38)) > 0.001)
                    throw new InvalidOperationException($"Driver actual title size disagrees with its matrix label: {culture}/{textScale}: {actualTitle.FontSize}.");
                var scanName = $"{culture}-{theme}-{textScale}-driver-scan";
                ExerciseTabsAndPopups(owner, findings);
                SaveWindowRender(owner, Path.Combine(output, scanName + ".png"));
                ExerciseWorkAreaSizes(owner, scanName, findings, Path.Combine(output, scanName));
                count++;
                combinations.Add(new { culture, theme, textScale, actualTitleSize = actualTitle.FontSize, surface = scanName });

                foreach (var statusKey in new[] { "ScanChecking", "ScanFailed" })
                {
                    var status = (string)app.FindResource(statusKey);
                    owner.GetType().GetProperty("OperationStatus")!.SetValue(owner, status);
                    owner.GetType().GetProperty("IsBusy")!.SetValue(owner, statusKey == "ScanChecking");
                    AdvanceDispatcher(TimeSpan.FromMilliseconds(100));
                    owner.UpdateLayout();
                    if (FindVisualDescendant<System.Windows.Controls.TextBlock>(owner,
                            block => block.IsVisible && block.Text == status) is null)
                        throw new InvalidOperationException($"Driver status not displayed: {culture}/{statusKey}");
                    var statusName = scanName + "-" + statusKey;
                    SaveWindowRender(owner, Path.Combine(output, statusName + ".png"));
                    ExerciseWorkAreaSizes(owner, statusName, findings, Path.Combine(output, statusName));
                    count++;
                    combinations.Add(new { culture, theme, textScale, surface = statusName });
                }

                owner.GetType().GetProperty("OperationStatus")!.SetValue(owner, "");
                const string diagnostic = "Windows could not start the default browser.";
                var downloadUrl = "https://www.apple.com/itunes/download/win64";
                foreach (var name in new[] { "HelpBrowserFailed", "HelpBrowserFailedLong" })
                {
                    var reason = name == "HelpBrowserFailed" ? diagnostic : string.Join(" ", Enumerable.Repeat(diagnostic, 40));
                    var window = Construct("Windows.PromptWindow", app.FindResource("ScanDownload"),
                        string.Format((string)app.FindResource("HelpBrowserFailed"), downloadUrl, reason),
                        app.FindResource("Acknowledge"), string.Empty, false, false);
                    window.Owner = owner;
                    window.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() =>
                    {
                        try
                        {
                            window.UpdateLayout();
                            AssertSelfDrawnWindowCorners(window);
                            var key = $"{culture}-{theme}-{textScale}-{name}";
                            AssertVisibleButtonsFit(window);
                            SaveWindowRender(window, Path.Combine(output, key + ".png"));
                            ExerciseWorkAreaSizes(window, key, findings, Path.Combine(output, key));
                            AssertEscapeCloses(window);
                            count++;
                            combinations.Add(new { culture, theme, textScale, surface = name });
                        }
                        catch (Exception error) { failures.Add($"{culture}/{theme}/{name}: {error.GetBaseException().Message}"); }
                        finally { if (window.IsVisible) window.Close(); }
                    }));
                    window.ShowDialog();
                }
            }
            finally
            {
                owner.GetType().GetProperty("IsBusy")!.SetValue(owner, false);
                owner.Close();
            }
        }
        System.Diagnostics.PresentationTraceSources.DataBindingSource.Listeners.Remove(bindingTrace);
        themeService.GetMethod("Shutdown", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, null);
        File.WriteAllText(Path.Combine(output, "driver-results.json"), JsonSerializer.Serialize(new { count, combinations, failures, findings, bindingErrors = bindingTrace.Messages }, new JsonSerializerOptions { WriteIndented = true }));
        foreach (var failure in failures.Concat(findings)) Console.Error.WriteLine(failure);
        Console.WriteLine($"Driver UI audit: {count} renders, {failures.Count} failures, {findings.Count} layout findings, {bindingTrace.Messages.Count} binding diagnostics.");
        app.Shutdown();
        return failures.Count == 0 && findings.Count == 0 && bindingTrace.Messages.Count == 0 ? 0 : 1;
    }

    private static object CreateDriverAuditDevice(Assembly assembly) => Activator.CreateInstance(
        assembly.GetType("IPhoneMirror.DriverInstaller.Models.AppleDeviceRecord")!,
        [@"USB\VID_05AC&PID_12A8\UI_AUDIT_ONLY_LONG_DEVICE_IDENTIFIER_000000000000",
         "UI_AUDIT_ONLY", "Test iPhone", "iPhone18,1", "iPhone Pro Max",
         "Development and diagnostics device / 开发与诊断设备 / 開發與診斷裝置", "26.0",
         1, "usbccgp", true, false, Array.Empty<string>(), (uint?)0, true,
         "usb.inf", "Composite.Dev", "10.0.26100.1", Array.Empty<string>()])!;
}
