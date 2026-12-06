using System.Net;
using System.Net.Http;
using System.Windows;
using IPhoneMirror.App.Models;
using IPhoneMirror.App.Updater;

namespace IPhoneMirror.App.Runtime.Tests;

internal static partial class Program
{
    private static void TestTrayAudioSettings(App app, object vm, DeviceViewModel selected)
    {
        var sessions = KeyboardField(vm, "_sessions");
        var other = TrayTestDevice("tray-audio-other", "Other device");
        var extra = TrayTestDevice("tray-audio-extra", "Complete mode extra window");
        var originalAudio = KeyboardField(vm, "_playAudio");
        var originalVolume = KeyboardField(vm, "_playbackVolume");
        try
        {
            // The preceding floating settings test can create an idle preferences
            // record. This case specifically exercises the first projection;
            // discard only that synthetic idle record, never a live session.
            if (KeyboardCall(sessions, "Get", selected.Udid) is { } existingState)
            {
                InteractionAssert(!(bool)KeyboardField(existingState, "HasSession") &&
                    !(bool)KeyboardField(existingState, "IsStarting") && !(bool)KeyboardField(existingState, "IsStopping"),
                    "The offline tray audio fixture unexpectedly owns an active capture.");
                KeyboardCall(sessions, "Remove", selected.Udid);
            }
            InteractionAssert(KeyboardCall(sessions, "Get", selected.Udid) is null &&
                (bool)KeyboardField(vm, "PlayAudio"), "Expected a fresh selected device with audio enabled.");
            var state = KeyboardCall(vm, "GetOrCreateIndependentDeviceState", selected)!;
            InteractionAssert((bool)KeyboardField(state, "PlayAudio") &&
                Equals(KeyboardField(state, "Volume"), KeyboardField(vm, "PlaybackVolume")) &&
                Equals(KeyboardField(state, "FrameRate"), KeyboardField(vm, "SelectedFrameRate")),
                "First tray projection did not preserve the selected device controls.");

            vm.GetType().GetProperty("PlayAudio")!.SetValue(vm, false);
            vm.GetType().GetProperty("PlaybackVolume")!.SetValue(vm, 37d);
            InteractionAssert(ReferenceEquals(state, KeyboardCall(vm, "GetOrCreateIndependentDeviceState", selected)) &&
                !(bool)KeyboardField(state, "PlayAudio") && (double)KeyboardField(state, "Volume") == 37d,
                "Reopening projection reset the user's mute or volume.");
            KeyboardCall(sessions, "Remove", selected.Udid);
            state = KeyboardCall(vm, "GetOrCreateIndependentDeviceState", selected)!;
            InteractionAssert(!(bool)KeyboardField(state, "PlayAudio") && (double)KeyboardField(state, "Volume") == 37d,
                "Fresh tray projection ignored pre-session mute and volume.");

            var otherState = KeyboardCall(vm, "GetOrCreateIndependentDeviceState", other)!;
            InteractionAssert((bool)KeyboardField(otherState, "PlayAudio") &&
                (double)KeyboardField(otherState, "Volume") == 100d,
                "Another tray device inherited the selected device's mute or volume.");
            SetApplicationDisplayMode(app, ApplicationDisplayMode.Complete);
            var extraState = KeyboardCall(vm, "GetOrCreateIndependentDeviceState", extra)!;
            InteractionAssert(!(bool)KeyboardField(extraState, "PlayAudio"),
                "Complete mode extra windows must retain their muted default.");
        }
        finally
        {
            SetApplicationDisplayMode(app, ApplicationDisplayMode.Tray);
            foreach (var device in new[] { selected, other, extra }) KeyboardCall(sessions, "Remove", device.Udid);
            SetKeyboardField(vm, "_playAudio", originalAudio);
            SetKeyboardField(vm, "_playbackVolume", originalVolume);
        }
    }

    private static void TestTrayMediaStop(MainWindow main, object vm)
    {
        // Use the real independent window, but no media source or receiver.
        // The stop event is published by the controller request path even when
        // the receiver is unavailable; direct local cleanup never publishes it.
        var requests = 0;
        Action stopped = () => requests++;
        var stopEvent = vm.GetType().GetEvent("MediaCastStopRequested", KeyboardTestMembers)!;
        stopEvent.GetAddMethod(true)!.Invoke(vm, [stopped]);
        try
        {
            foreach (var closeWindow in new[] { true, false })
            {
                var before = requests;
                KeyboardCall(vm, "BeginMediaCast", 1d);
                SetKeyboardField(main, "_mediaCastActive", true);
                KeyboardCall(main, "ShowMediaCastPreviewWindow");
                var mediaWindow = (IDisposable)KeyboardField(main, "_mediaCastPreviewWindow");
                InteractionAssert(!main.IsVisible, "Media projection showed the main workspace.");
                if (closeWindow) mediaWindow.Dispose();
                else KeyboardCall(vm, "RequestMediaCastStop", false);
                AdvanceDispatcher(TimeSpan.FromMilliseconds(120));
                mediaWindow.Dispose(); // Repeated teardown must not send another stop.
                InteractionAssert(requests == before + 1, "Media stop must notify the controller exactly once.");
                InteractionAssert(!(bool)KeyboardField(main, "_mediaCastActive") &&
                    !(bool)KeyboardField(vm, "IsMediaCasting") &&
                    KeyboardField(main, "_mediaCastPreviewWindow") is null && !main.IsVisible &&
                    KeyboardField(main, "_trayIcon") is not null,
                    "Stopping media projection did not clean up playback and preserve tray residency.");
            }
        }
        finally { stopEvent.GetRemoveMethod(true)!.Invoke(vm, [stopped]); }
    }

}
