namespace Aura.Core.Assistant;

public enum AssistantState { Standby, Activating, Listening, Thinking, Executing, Confirming, Speaking, Error }

public enum Cue { Startup, Wake, Execute, Done, Warning, Error }

public sealed record Utterance(string Text, string Language);

public interface IEars
{
    /// <summary>Espera o nome da AURA. É o único trabalho feito em espera.</summary>
    /// <returns>true: ouviu com certeza. false: talvez; a conversa só começa de fato se vier um pedido que ela entenda.</returns>
    Task<bool> WaitForWakeWordAsync(CancellationToken cancellation);
    /// <summary>Ouve até a pessoa parar de falar. Null se ninguém falou dentro do prazo. Pode ser só o nome, repetido.</summary>
    Task<Utterance?> ListenAsync(TimeSpan silenceLimit, CancellationToken cancellation);
}

public interface IVoice
{
    /// <param name="started">Avisado quando o som começa, com a duração, para a legenda acompanhar.</param>
    Task SpeakAsync(string text, string language, Action<TimeSpan> started, CancellationToken cancellation);
    void Play(Cue cue);
}
