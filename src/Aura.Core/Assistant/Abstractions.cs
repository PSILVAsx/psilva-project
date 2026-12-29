namespace Aura.Core.Assistant;

public enum AssistantState { Standby, Activating, Listening, Thinking, Executing, Confirming, Speaking, Error }

public enum Cue { Startup, Wake, Execute, Done, Warning, Error }

public sealed record Utterance(string Text, string Language);

public interface IEars
{
    /// <summary>Espera o nome da AURA. É o único trabalho feito em espera.</summary>
    /// <returns>true: ouviu com certeza. false: talvez; a conversa só começa de fato se vier um pedido que ela entenda.</returns>
    Task<bool> WaitForWakeWordAsync(CancellationToken cancellation);
    /// <summary>O mesmo enquanto ela fala. Aqui "talvez" não vale: pode ser o eco da própria voz.</summary>
    Task<bool> WaitForInterruptionAsync(CancellationToken cancellation) => WaitForWakeWordAsync(cancellation);
    /// <summary>Ouve até a pessoa parar de falar. Null se ninguém falou dentro do prazo. Pode ser só o nome, repetido.</summary>
    Task<Utterance?> ListenAsync(TimeSpan silenceLimit, CancellationToken cancellation);
    /// <summary>Como ouvir, mas sem jogar fora o que foi dito entre uma frase e outra. Para anotar uma conversa inteira.</summary>
    Task<Utterance?> TakeDownAsync(TimeSpan silenceLimit, CancellationToken cancellation) => ListenAsync(silenceLimit, cancellation);
    /// <summary>O idioma em que a próxima fala deve vir. Ela ainda reconhece o outro.</summary>
    void Expect(string language) { }
}

/// <summary>As vozes que ela sabe usar. A posição é o número dito em "usa a voz dois".</summary>
public interface IVoiceChoice
{
    int Count { get; }
    int Current { get; }
    string NameOf(int index, string language);
    void Choose(int index);
    /// <summary>Falso enquanto a voz depender de algo que a pessoa ainda não ativou.</summary>
    bool Available(int index) => true;
}

/// <summary>Algo que ela precisa dizer sem ter sido chamada.</summary>
public sealed record Alert(string Speech, string Language, Display.Panel? Panel);

/// <summary>Avisos marcados pela pessoa. A conversa espera por eles junto com o nome.</summary>
public interface IAlerts
{
    /// <summary>Termina quando há algo a avisar.</summary>
    Task DueAsync(CancellationToken cancellation);
    /// <summary>O que já está na hora, uma vez só. Nulo se não há nada.</summary>
    Alert? Take();
}

public interface IVoice
{
    /// <param name="started">Avisado quando o som começa, com a duração, para a legenda acompanhar.</param>
    Task SpeakAsync(string text, string language, Action<TimeSpan> started, CancellationToken cancellation);
    void Play(Cue cue);
    /// <summary>Esta é a frase seguinte: o som dela já pode ser feito enquanto a atual é ouvida.</summary>
    void Prepare(string text, string language, CancellationToken cancellation) { }
    /// <summary>A próxima fala traz e-mail, conversa ou agenda: o texto não deve sair do computador para virar som.</summary>
    bool Private { get => false; set { } }
}
