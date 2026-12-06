using System.Windows;

namespace IPhoneView;

public partial class App : Application
{
    static App() => IPhoneMirror.SharedUI.Services.WpfLayoutCompatibility.Enable();
}
