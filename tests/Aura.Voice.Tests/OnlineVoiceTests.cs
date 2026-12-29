using System.Net;

namespace Aura.Voice.Tests;

public class OnlineVoiceTests
{
    private static readonly SpeechAccount Account = new(new string('k', 32), "brazilsouth");

    private sealed class Clock : TimeProvider { public DateTimeOffset Now = new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero); public override DateTimeOffset GetUtcNow() => Now; }
    private sealed class Server(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> answer) : HttpMessageHandler
    {
        public List<(HttpRequestMessage Request, string Body)> Seen { get; } = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation) { Seen.Add((request, request.Content is { } c ? await c.ReadAsStringAsync(cancellation) : "")); return await answer(request, cancellation); }
    }
    private static Task<HttpResponseMessage> Sound(params short[] samples) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([.. samples.SelectMany(BitConverter.GetBytes)]) });

    private static async Task With(Server server, Func<OnlineVoice, Clock, Task> test, SpeechAccount? account, int limit = 10_000)
    {
        var folder = Directory.CreateTempSubdirectory("aura-online-").FullName; var clock = new Clock();
        try { using var http = new HttpClient(server); await test(new(http, () => account, new(Path.Combine(folder, "uso"), limit, clock), clock, _ => { }), clock); }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public Task SendsOnlyTheEscapedReplyToTheOfficialAddress()
    {
        var server = new Server((_, _) => Sound(16384, -16384));
        return With(server, async (voice, _) =>
        {
            var sound = await voice.SynthesizeAsync("Um & dois </voice>", "pt", default); Assert.Equal(new[] { .5f, -.5f }, sound!);
            var (request, body) = Assert.Single(server.Seen);
            Assert.Equal("https://brazilsouth.tts.speech.microsoft.com/cognitiveservices/v1", request.RequestUri!.ToString());
            Assert.Contains("Um &amp; dois &lt;/voice&gt;", body); Assert.Contains("en-AU-WilliamMultilingualNeural", body); Assert.Contains("<lang xml:lang='pt-BR'>", body); Assert.DoesNotContain(Account.Key, body);
        }, Account);
    }

    [Theory, InlineData(null), InlineData("brazilsouth.exemplo.com/"), InlineData("a@b"), InlineData("brazilsouth\n")]
    public Task WithoutAValidAccountNothingLeavesTheComputer(string? region)
    {
        var server = new Server((_, _) => Sound(1));
        return With(server, async (voice, _) => { Assert.False(voice.Configured); Assert.Null(await voice.SynthesizeAsync("Oi", "pt", default)); Assert.Empty(server.Seen); }, region is null ? null : Account with { Region = region });
    }

    [Fact]
    public Task OpensTheLineWithoutKeyOrText()
    {
        var server = new Server((_, _) => throw new HttpRequestException("caiu"));
        return With(server, async (voice, _) => { await voice.WarmAsync(); var (request, body) = Assert.Single(server.Seen); Assert.Equal("https://brazilsouth.tts.speech.microsoft.com/", request.RequestUri!.ToString()); Assert.Empty(request.Headers); Assert.Equal("", body); }, Account);
    }

    [Theory, InlineData(500, 3), InlineData(401, 61), InlineData(429, 61)]
    public Task AfterAFailureItRestsAndThenTriesAgain(int status, int minutes)
    {
        var fail = true; var server = new Server((_, _) => fail ? Task.FromResult(new HttpResponseMessage((HttpStatusCode)status)) : Sound(100));
        return With(server, async (voice, clock) =>
        {
            Assert.Null(await voice.SynthesizeAsync("Oi", "pt", default)); fail = false;
            Assert.Null(await voice.SynthesizeAsync("Oi", "pt", default)); Assert.Single(server.Seen);
            clock.Now += TimeSpan.FromMinutes(minutes); Assert.NotNull(await voice.SynthesizeAsync("Oi", "pt", default));
        }, Account);
    }

    [Fact]
    public Task StopsBeforeTheFreeLimitAndReturnsNextMonth()
    {
        var server = new Server((_, _) => Sound(100));
        return With(server, async (voice, clock) =>
        {
            Assert.NotNull(await voice.SynthesizeAsync("Oi", "pt", default)); Assert.Null(await voice.SynthesizeAsync("Oi", "pt", default)); Assert.Single(server.Seen);
            clock.Now += TimeSpan.FromDays(5); Assert.NotNull(await voice.SynthesizeAsync("Oi", "pt", default));
        }, Account, limit: 150);
    }

    [Fact]
    public Task InterruptingIsNotAFailure()
    {
        var server = new Server(async (_, c) => { await Task.Delay(Timeout.Infinite, c); return null!; });
        return With(server, async (voice, _) => { using var stop = new CancellationTokenSource(50); await Assert.ThrowsAnyAsync<OperationCanceledException>(() => voice.SynthesizeAsync("Oi", "pt", stop.Token)); }, Account);
    }

    [Fact]
    public Task SlownessFallsBackToTheLocalVoice()
    {
        var server = new Server(async (_, c) => { await Task.Delay(Timeout.Infinite, c); return null!; });
        return With(server, async (voice, _) => Assert.Null(await voice.SynthesizeAsync("Oi", "pt", default)), Account);
    }

    [Fact]
    public void LongPausesShrinkAndSpeechStaysWhole()
    {
        const int rate = 24000; float[] tone = [.. Enumerable.Range(0, rate).Select(i => .5f * MathF.Sin(i * .1f))];
        var y = Pauses.Tighten([.. tone, .. new float[rate], .. tone], rate);
        Assert.InRange(y.Length / (double)rate, 2.16, 2.20); Assert.Equal(tone[..1000], y[..1000]);
        Assert.Equal(tone.Length * 2 + 1200, Pauses.Tighten([.. tone, .. new float[1200], .. tone], rate).Length); Assert.Empty(Pauses.Tighten([], rate)); Assert.Equal(500, Pauses.Tighten(new float[500], rate).Length);
    }

    [Fact] public void TheKeyNeverShowsUpInText() => Assert.DoesNotContain(Account.Key, $"{Account}");
}
