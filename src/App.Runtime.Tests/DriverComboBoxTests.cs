using System.Collections;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

namespace IPhoneMirror.App.Runtime.Tests;

internal static partial class Program
{
    private static int RunDriverComboBoxTests(string assemblyPath, string? layoutOutput = null)
    {
        RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        Assembly.Load("Wpf.Ui");
        var assembly = Assembly.LoadFrom(Path.GetFullPath(assemblyPath));
        var app = (Application)Activator.CreateInstance(
            assembly.GetType("IPhoneMirror.DriverInstaller.App")!)!;
        app.GetType().GetProperty("IsUiPreviewMode", InteractionMembers)!.SetValue(app, true);
        app.GetType().GetMethod("InitializeComponent")!.Invoke(app, null);
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        app.Resources.MergedDictionaries.Insert(0, new ResourceDictionary
        {
            Source = new Uri($"/{assembly.GetName().Name};component/Localization/Strings.zh-CN.xaml",
                UriKind.Relative),
        });
        var window = (Window)Activator.CreateInstance(
            assembly.GetType("IPhoneMirror.DriverInstaller.MainWindow")!)!;
        // Keep the regression independent of connected hardware and driver operations.
        var loaded = window.GetType().GetMethod("OnLoaded", InteractionMembers | BindingFlags.DeclaredOnly)!;
        window.Loaded -= (RoutedEventHandler)Delegate.CreateDelegate(typeof(RoutedEventHandler), window, loaded);
        window.ShowInTaskbar = false;
        var selectedDevice = window.GetType().GetProperty("SelectedDevice")!;
        var connected = (IList)window.GetType().GetProperty("ConnectedDevices")!.GetValue(window)!;
        for (var index = 0; index < 2; index++)
        {
            var device = Activator.CreateInstance(
                assembly.GetType("IPhoneMirror.DriverInstaller.Models.AppleDeviceRecord")!,
                [$@"USB\VID_05AC&PID_12A8\COMBO_TEST_{index}", $"COMBO_TEST_{index}",
                 $"Test iPhone {index}", index == 0 ? "iPhone13,1" : "iPhone18,3",
                 index == 0 ? "iPhone 12 mini" : "iPhone 17", $"Test phone {index}",
                 index == 0 ? "18.7.8" : "26.6.2", index + 1, "usbccgp", true,
                 index == 0, Array.Empty<string>(), (uint?)0, true,
                 "usb.inf", "Composite.Dev", "10.0.26100.1", Array.Empty<string>()])!;
            connected.Add(device);
        }
        selectedDevice.SetValue(window, connected[0]);
        try
        {
            window.Show();
            DrainDispatcher();
            if (layoutOutput is not null)
            {
                AssertDriverWindowLayout(window, assembly, layoutOutput);
                return 0;
            }
            var combo = Visuals(window).OfType<ComboBox>()
                .Single(control => ReferenceEquals(control.ItemsSource, connected));
            foreach (var index in new[] { 1, 0, 1 })
            {
                AssertDriverPopupInput(combo, index);
                // UI Automation commits selection after separately checking the actual
                // preview mouse route. It needs no global cursor or desktop input.
                var peer = UIElementAutomationPeer.CreatePeerForElement(combo).GetChildren()
                    .Where(child => child.GetPattern(PatternInterface.SelectionItem) is ISelectionItemProvider)
                    .ElementAt(index);
                ((ISelectionItemProvider)peer.GetPattern(PatternInterface.SelectionItem)).Select();
                combo.IsDropDownOpen = false;
                DrainDispatcher();
                InteractionAssert(ReferenceEquals(selectedDevice.GetValue(window), connected[index]),
                    $"Device selection must update the selected phone: expected={index}, combo={combo.SelectedIndex}.");
                var detail = Visuals(window).OfType<TextBlock>().Single(text =>
                    BindingOperations.GetBinding(text, TextBlock.TextProperty)?.Path.Path == "SelectedDevice.DetailText");
                InteractionAssert(detail.Text == connected[index]!.GetType().GetProperty("DetailText")!.GetValue(connected[index]) as string,
                    "The device details must follow the selected phone.");
            }

            combo.IsEnabled = false;
            RaiseDriverPreviewClick(combo);
            InteractionAssert(!combo.IsDropDownOpen, "A disabled device selector must stay closed.");
            Console.WriteLine("Driver ComboBox regressions passed: popup input, repeated device selection, details and disabled state.");
            return 0;
        }
        finally
        {
            window.Close();
            app.Shutdown();
        }
    }

    private static void AssertDriverWindowLayout(Window window, Assembly assembly, string output)
    {
        Directory.CreateDirectory(output);
        var app = Application.Current;
        var appearance = assembly.GetType("IPhoneMirror.UI.Services.AccessibilityAppearance")!
            .GetMethod("Apply", BindingFlags.Static | BindingFlags.NonPublic)!;
        var page = Visuals(window).OfType<ScrollViewer>().First();
        var localization = app.Resources.MergedDictionaries.Single(dictionary =>
            dictionary.Source?.OriginalString.Contains("/Localization/Strings.", StringComparison.Ordinal) == true);
        var initializeLanguage = assembly.GetType("IPhoneMirror.DriverInstaller.Services.DriverLocalization")!
            .GetMethod("Initialize", BindingFlags.Static | BindingFlags.NonPublic)!;
        window.MinWidth = 0;
        window.MinHeight = 0;
        var count = 0;
        foreach (var language in new[] { "zh-CN", "zh-HK", "zh-TW", "en-US", "ja-JP", "vi-VN" })
        foreach (var textScale in new[] { 1d, 2d })
        foreach (var size in language == "zh-CN"
            ? new[] { new Size(1180, 760), new Size(980, 640), new Size(800, 480) }
            : new[] { new Size(980, 640) })
        {
            localization.Source = new Uri($"/{assembly.GetName().Name};component/Localization/Strings.{language}.xaml", UriKind.Relative);
            initializeLanguage.Invoke(null, [new[] { "--language", language }]);
            window.GetType().GetField("_appleSupport", InteractionMembers)!.SetValue(window, Activator.CreateInstance(
                assembly.GetType("IPhoneMirror.DriverInstaller.Models.AppleSupportStatus")!,
                [true, true, "Apple Mobile Device Service", true, "oem3.inf", app.FindResource("AppleMuxReady"), true, false, null]));
            window.GetType().GetField("_libUsb", InteractionMembers)!.SetValue(window, Activator.CreateInstance(
                assembly.GetType("IPhoneMirror.DriverInstaller.Models.LibUsbStackStatus")!,
                [true, true, true, "1.2.6.0", string.Format((string)app.FindResource("LibUsbRunning"), "1.2.6.0")]));
            window.GetType().GetField("_scanCompleted", InteractionMembers)!.SetValue(window, false);
            foreach (var property in new[] { "SelectedDevice", "ScanResults" })
                window.GetType().GetMethod("OnPropertyChanged", InteractionMembers, [typeof(string)])!.Invoke(window, [property]);
            window.GetType().GetProperty("OperationStatus")!.SetValue(window, "");
            appearance.Invoke(null, [app, (double?)textScale, (bool?)false]);
            window.Width = size.Width;
            window.Height = size.Height;
            page.ScrollToTop();
            DrainDispatcher();
            AdvanceDispatcher(TimeSpan.FromMilliseconds(550));
            window.UpdateLayout();
            var label = $"{language}-scan-{size.Width}x{size.Height}-text{textScale}";
            AssertDriverScanLayout(window, label, output);
            if (textScale == 1 && size.Height >= 640)
                InteractionAssert(page.ScrollableHeight < 1,
                    $"The scan page must fit without scrolling at ordinary sizes: {label}, overflow={page.ScrollableHeight}.");
            count++;
        }
        Console.WriteLine($"Driver layout regressions passed: {count} scan layouts across six languages, three window sizes and 100%/200% text.");
    }

    private static void AssertDriverScanLayout(Window window, string label, string output)
    {
        double Top(FrameworkElement element) => element.TransformToAncestor(window)
            .TransformBounds(new Rect(element.RenderSize)).Top;
        var scan = (Button)window.FindName("ScanButton");
        var results = (ItemsControl)window.FindName("DriverScanResults");
        var device = Visuals(window).OfType<ComboBox>().Single(control => control.IsVisible);
        InteractionAssert(scan.IsVisible && Top(device) < Top(scan) && results.Items.Count == 0 &&
            Visuals(window).OfType<Button>().Count(button => button.IsVisible) == 4,
            $"The opening screen must show the device above Scan with no results: {label}.");
        if (!SystemParameters.HighContrast)
            InteractionAssert(window.Background is SolidColorBrush { Color: var color } && color == Colors.White,
                $"The opening screen must have a white background: {label}.");
        SaveWindowRender(window, Path.Combine(output, label + "-before-scan.png"));

        var type = window.GetType();
        var selected = type.GetProperty("SelectedDevice")!;
        var previous = selected.GetValue(window);
        selected.SetValue(window, device.Items[1]);
        type.GetField("_scanCompleted", InteractionMembers)!.SetValue(window, true);
        var notify = type.GetMethod("OnPropertyChanged", InteractionMembers, [typeof(string)])!;
        notify.Invoke(window, ["ScanResults"]);
        DrainDispatcher();
        window.UpdateLayout();

        var download = Visuals(results).OfType<Button>().Single(button => button.IsVisible);
        var icons = Visuals(results).OfType<Wpf.Ui.Controls.SymbolIcon>().Select(icon => icon.Symbol).ToArray();
        InteractionAssert(results.Items.Count == 3 && Top(results) >= Top(scan) + scan.ActualHeight &&
            Visuals(window).OfType<Button>().Count(button => button.IsVisible) == 5 &&
            icons.SequenceEqual([Wpf.Ui.Controls.SymbolRegular.Checkmark20,
                Wpf.Ui.Controls.SymbolRegular.Checkmark20, Wpf.Ui.Controls.SymbolRegular.Dismiss20]) &&
            download.DataContext.GetType().GetProperty("DownloadUrl")!.GetValue(download.DataContext) is string url &&
            url.StartsWith("https://sourceforge.net/", StringComparison.Ordinal),
            $"The scan must show two passing checks and a capture-filter download for the failing check: {label}.");
        SaveWindowRender(window, Path.Combine(output, label + ".png"));
        selected.SetValue(window, previous);
    }

    private static void AssertDriverPopupInput(ComboBox combo, int index)
    {
        RaiseDriverPreviewClick(combo);
        DrainDispatcher();
        InteractionAssert(combo.IsDropDownOpen, "Clicking the selector must open the popup.");
        var item = (ComboBoxItem)combo.ItemContainerGenerator.ContainerFromIndex(index);
        var label = Visuals(item).OfType<TextBlock>().First();
        var click = RaiseDriverPreviewClick(label);
        InteractionAssert(!click.Handled && combo.IsDropDownOpen,
            "Clicking a popup item must reach the item without closing the popup during preview.");
        var popup = (Popup)(combo.Template.FindName("PART_Popup", combo) ??
            combo.Template.FindName("Popup", combo));
        click = RaiseDriverPreviewClick((UIElement)popup.Child);
        InteractionAssert(!click.Handled && combo.IsDropDownOpen,
            "Clicking popup padding must not toggle the selector.");
        RaiseDriverPreviewClick(combo);
        InteractionAssert(!combo.IsDropDownOpen, "Clicking the selector again must close the popup.");
        RaiseDriverPreviewClick(combo);
        DrainDispatcher();
    }

    private static MouseButtonEventArgs RaiseDriverPreviewClick(UIElement source)
    {
        var click = new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
        {
            RoutedEvent = Mouse.PreviewMouseDownEvent,
        };
        source.RaiseEvent(click);
        return click;
    }
}
