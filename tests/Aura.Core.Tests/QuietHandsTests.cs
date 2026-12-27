using System.Runtime.CompilerServices;

namespace Aura.Core.Tests;

/// <summary>A Aura age pelo Windows, sem mexer o cursor nem digitar na tela. É regra do projeto: quem precisar disso conversa antes.</summary>
public class QuietHandsTests
{
    private static readonly string[] Forbidden = ["SendInput", "keybd_event", "mouse_event", "SetCursorPos", "SendKeys", "SetPhysicalCursorPos", "InjectTouchInput", "InputInjector"];

    [Fact]
    public void NothingSimulatesMouseOrKeyboard()
    {
        var files = Directory.GetFiles(Path.Combine(Root(), "src"), "*.cs", SearchOption.AllDirectories).Where(f => !f.Split(Path.DirectorySeparatorChar).Any(p => p is "bin" or "obj")).ToArray();
        Assert.NotEmpty(files);
        Assert.Empty(files.SelectMany(f => { var text = File.ReadAllText(f); return Forbidden.Where(w => text.Contains(w, StringComparison.Ordinal)).Select(w => $"{Path.GetFileName(f)}: {w}"); }));
    }

    private static string Root([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));
}
