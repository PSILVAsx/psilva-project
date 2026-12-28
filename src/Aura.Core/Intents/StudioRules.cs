namespace Aura.Core.Intents;

/// <summary>OBS, só quando a frase inteira é o pedido. "Minha live está travando" é com o cérebro.</summary>
public sealed partial class IntentRouter
{
    private const string Obs_ = "(?:obs(?: studio)?|o b s)";

    private static readonly Rule[] Studio =
    [
        R("obs.connect", $@"^(?:quero |vamos |pode )?(?:(?:re)?conect|integr|lig|vincul|connect|link)\w* (?:(?:o|a|meu|com|no|na|ao|the|my|to|aura|se) )*{Obs_}$"),
        R("obs.setup", $@"^(?:pode |quero que voce |preciso que voce )?(?:configur\w*|ajust\w*|prepar\w*|arrum\w*|set ?up|configure) (?:(?:o|meu|the|my) )*{Obs_}(?: (?:pra|para|for|to) (?:mim|me|jogar|jogos?|games?|(?<rec>(?:gravar|gravacao|gravacoes|recording)(?: (?:de )?(?:videos?|jogos?))?)|(?<live>(?:fazer )?(?:lives?|transmitir|streaming))))?$", m => new() { ["purpose"] = m.Groups["rec"].Success ? "record" : m.Groups["live"].Success ? "live" : "both" }),
        R("obs.setup", $@"^(?:pode )?(?:configur\w*|ajust\w*|prepar\w*|set ?up|configure) (?:(?:o|meu|the|my) )*{Obs_} (?:pra|para|for|to) (?:(?:fazer|abrir|streamar|transmitir|stream|stream on) )?(?:(?:live|lives|no|na|o|a|on) )*(?<p>twitch|youtube)$", m => new() { ["purpose"] = "live", ["platform"] = m.Groups["p"].Value }),
        R("obs.test", $@"^(?:pode )?(?:test\w*|med\w*|test) (?:(?:o|meu|the|my) )*{Obs_}$"),
        R("obs.restore", $@"^(?:volt\w*|restaur\w*|devolv\w*|restore) (?:(?:o|a|meu|minha|do|the|my|configuracao|setup) )*{Obs_}(?: (?:como (?:era|estava)|ao normal|antigo|de antes|back))?$"),
        R("obs.record", $@"^(?:pode )?(?:grav\w*|comec\w* a gravar|record|start recording) (?:(?:a|o|minha|meu|the|my) )*(?:tela|jogo|gameplay|screen|game)(?: (?:no|com o|with|in) {Obs_})?$", _ => new() { ["action"] = "start" }),
        R("obs.record", $@"^(?:par\w*|encerr\w*|termin\w*|stop) (?:(?:a|de|the) )*(?:gravacao|gravar|recording)(?: (?:da tela|do jogo|(?:do|no|in) {Obs_}))$", _ => new() { ["action"] = "stop" }),
        R("obs.record", @"^(?:salv\w*|guard\w*|save) (?:(?:o|esse|este|um|the|that) )*(?:clipe?|replay)$", _ => new() { ["action"] = "clip" }),
    ];
}
