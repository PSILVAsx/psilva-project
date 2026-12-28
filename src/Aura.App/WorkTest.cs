using Aura.Core.Work;

namespace Aura.App;

/// <summary>Prova contra os serviços de verdade, sem conta: a recusa de uma chave falsa e a leitura de quadros públicos. Nada é criado.</summary>
internal static class WorkTest
{
    /// <summary>Tira a chave falsa e responde "quem sou eu" no lugar do serviço; o resto é a resposta real.</summary>
    private sealed class Public() : DelegatingHandler(new HttpClientHandler { AllowAutoRedirect = false })
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            request.Headers.Authorization = null;
            return request.RequestUri!.AbsolutePath == "/1/members/me" ? Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent("{\"id\":\"ninguem\"}") }) : base.SendAsync(request, cancellation);
        }
    }

    public static void Run(Action<string, Func<string>, bool> step)
    {
        var trello = new TrelloAccount(new string('0', 32), new string('0', 64)); var jira = new JiraAccount("ecosystem.atlassian.net", "teste@example.com", new string('x', 40)); static T Get<T>(Task<T> t) => t.GetAwaiter().GetResult();
        string Refused(Func<Task> call) { try { call().GetAwaiter().GetResult(); } catch (WorkException e) when (e.Trouble == WorkTrouble.Denied) { return "chave falsa recusada"; } throw new InvalidOperationException("aceitou uma chave falsa"); }
        step("Trello, chave falsa", () => { using var web = new WorkWeb(new HttpClientHandler { AllowAutoRedirect = false }); return Refused(() => Trello.CheckAsync(web, trello, default)); }, false);
        step("Jira, chave falsa", () => { using var web = new WorkWeb(new HttpClientHandler { AllowAutoRedirect = false }); return Refused(() => Jira.CheckAsync(web, jira, default)); }, false);
        step("Trello, quadro público", () =>
        {
            using var web = new WorkWeb(new Public()); using var board = Get(web.SendAsync(HttpMethod.Get, "api.trello.com", "/1/boards/nC8QJJoZ?fields=id,name", null, null, default));
            return Told(Get(new Trello(web, () => trello).ReadAsync(new("trello", board.RootElement.GetProperty("id").GetString()!, "público"), false, default)));
        }, false);
        step("Jira, projeto público", () =>
        {
            using var web = new WorkWeb(new Public()); var service = new Jira(web, () => jira); var places = Get(service.PlacesAsync(default)); if (places.Count == 0) throw new InvalidOperationException("nenhum projeto público");
            foreach (var p in places.Take(5)) if (Get(service.ReadAsync(p, false, default)) is { Items.Count: > 0 } page) return $"{places.Count} projetos; {p.Name}: {Told(page)}";
            return $"{places.Count} projetos, os primeiros vazios";
        }, false);
    }
    private static string Told(WorkPage p) => $"{p.Items.Count} itens, {p.Columns.Count} colunas ({string.Join(", ", p.Columns.Take(5).Select(c => $"{c.Name}: {c.Stage}"))}), {p.Items.Count(i => i.Changed is not null)} com data, {p.Items.Count(i => i.Link is not null)} com endereço, {p.Items.Count(i => i.Who.Count > 0)} com responsável, inteiro: {p.Complete}";
}
