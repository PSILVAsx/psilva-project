using Aura.Core.Storage;

namespace Aura.Core.Tests;

public sealed class DataPlaceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"aura-lugar-{Guid.NewGuid():N}"); private string At(params string[] p) => Path.Combine([_root, .. p]);
    public DataPlaceTests() { Directory.CreateDirectory(At("velha", "modelos")); Directory.CreateDirectory(At("velha", "tela")); File.WriteAllText(At("velha", "aura.db"), "memórias"); File.WriteAllText(At("velha", "modelos", "voz.bin"), "voz"); File.WriteAllText(At("velha", "tela", "cache"), "lixo"); }
    public void Dispose() => Directory.Delete(_root, true);

    [Fact]
    public void StaysBesideTheProgramOnItsOwnDisk()
    {
        Assert.Equal(Path.Combine("D", "dados"), DataPlace.Choose(null, "D", "C", true)); Assert.Equal("C", DataPlace.Choose(null, "C2", "C", false)); Assert.Equal("E", DataPlace.Choose("E", "D", "C", true));
    }

    [Fact]
    public void MovesEverythingButTheScreenCache()
    {
        DataPlace.Move(At("velha"), At("nova", "dados")); Assert.Equal("memórias", File.ReadAllText(At("nova", "dados", "aura.db"))); Assert.Equal("voz", File.ReadAllText(At("nova", "dados", "modelos", "voz.bin")));
        Assert.False(Directory.Exists(At("nova", "dados", "tela"))); Assert.False(Directory.Exists(At("velha"))); Assert.False(Directory.Exists(At("nova", "dados.mudando")));
    }

    [Fact]
    public void NeverWritesOverExistingDataNorLosesTheSource()
    {
        Directory.CreateDirectory(At("nova")); File.WriteAllText(At("nova", "aura.db"), "outras"); Assert.Throws<IOException>(() => DataPlace.Move(At("velha"), At("nova"))); Assert.Equal("outras", File.ReadAllText(At("nova", "aura.db"))); Assert.True(File.Exists(At("velha", "aura.db")));
        Assert.Throws<IOException>(() => DataPlace.Move(At("velha"), At("velha", "dentro"))); Assert.Throws<IOException>(() => DataPlace.Move(At("velha"), _root));
        using var stop = new CancellationTokenSource(); stop.Cancel(); Assert.Throws<OperationCanceledException>(() => DataPlace.Move(At("velha"), At("outra"), stop.Token)); Assert.True(File.Exists(At("velha", "aura.db"))); Assert.False(Directory.Exists(At("outra")));
    }

    [Fact]
    public void FollowsTheProgramWhenItsFolderIsRenamed()
    {
        Assert.Equal(At("velha"), DataPlace.Still(At("velha"), At("programa"))); Assert.Null(DataPlace.Still(null, At("programa")));
        Assert.Null(DataPlace.Still(At("sumiu"), At("programa"))); Directory.CreateDirectory(At("programa", "dados")); Assert.Null(DataPlace.Still(At("sumiu"), At("programa")));
        File.WriteAllText(At("programa", "dados", "aura.db"), "memórias"); Assert.Equal(At("programa", "dados"), DataPlace.Still(At("sumiu"), At("programa")));
    }
}
