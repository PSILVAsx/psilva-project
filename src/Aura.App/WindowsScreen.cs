using System.Runtime.InteropServices;
using Aura.Brain;

namespace Aura.App;

/// <summary>O próprio Windows diz se há algo em tela cheia; é o que ele usa para calar notificações durante um jogo.</summary>
internal static partial class WindowsScreen
{
    public static FullScreen Now() => SHQueryUserNotificationState(out var state) != 0 ? FullScreen.None : state switch { 3 => FullScreen.Game, 2 or 4 => FullScreen.Something, _ => FullScreen.None };
    [LibraryImport("shell32.dll")] private static partial int SHQueryUserNotificationState(out int state);
}
