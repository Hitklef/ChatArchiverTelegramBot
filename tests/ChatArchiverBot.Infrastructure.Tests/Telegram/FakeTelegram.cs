using System.Net;
using System.Text;

namespace ChatArchiverBot.Infrastructure.Tests.Telegram;

/// <summary>Stands in for the Bot API: answers each method from a queue and remembers what was asked.</summary>
internal sealed class FakeTelegram : HttpMessageHandler
{
    public const string Token = "123456:TEST-TOKEN-never-in-logs";
    private const string NoUpdates = """{"ok":true,"result":[]}""";
    private const string Done = """{"ok":true,"result":true}""";
    private const string Sent = """{"ok":true,"result":{"message_id":1,"date":1,"chat":{"id":1,"type":"private"}}}""";

    private const string Member = """{"ok":true,"result":{"status":"member","user":{"id":123456,"is_bot":true,"first_name":"Архіватор"}}}""";

    private readonly Queue<Func<HttpResponseMessage>> _updates = new();
    private Func<HttpResponseMessage> _membership = () => Json(HttpStatusCode.OK, Member);

    public List<(string Method, string Body)> Requests { get; } = [];

    public bool SendingFails { get; set; }

    /// <summary>What getFile and the download that follows it answer with, by the id of the file.</summary>
    public Dictionary<string, byte[]> Files { get; } = new(StringComparer.Ordinal);

    public IEnumerable<string> BodiesOf(string method) => Requests.Where(request => request.Method == method).Select(request => request.Body);

    public void NextUpdates(params string[] updates) =>
        _updates.Enqueue(() => Json(HttpStatusCode.OK, $$"""{"ok":true,"result":[{{string.Join(',', updates)}}]}"""));

    public void NextError(int code, string parameters = "{}") =>
        _updates.Enqueue(() => Json((HttpStatusCode)code, $$"""{"ok":false,"error_code":{{code}},"description":"error","parameters":{{parameters}}}"""));

    /// <summary>From now on getChatMember is answered with this error.</summary>
    public void MembershipFails(int code, string description) =>
        _membership = () => Json((HttpStatusCode)code, $$"""{"ok":false,"error_code":{{code}},"description":"{{description}}"}""");

    /// <summary>From now on getChatMember says the bot has this status in the chat.</summary>
    public void MembershipIs(string status) =>
        _membership = () => Json(HttpStatusCode.OK, Member.Replace("\"member\"", $"\"{status}\"", StringComparison.Ordinal));

    public void NextNetworkFailure() => _updates.Enqueue(() => throw new HttpRequestException("connection refused"));

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        string method = request.RequestUri!.Segments[^1];
        if (request.RequestUri.AbsolutePath.StartsWith("/file/", StringComparison.Ordinal))
        {
            Requests.Add(("download", method));
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Files[method]) };
        }

        string body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
        Requests.Add((method, body));
        return method switch
        {
            "getUpdates" => _updates.TryDequeue(out Func<HttpResponseMessage>? next) ? next() : Json(HttpStatusCode.OK, NoUpdates),
            "getChatMember" => _membership(),
            "getFile" => FileAnswer(body),
            "sendMessage" => SendingFails ? Json(HttpStatusCode.Forbidden, """{"ok":false,"error_code":403,"description":"blocked"}""") : Json(HttpStatusCode.OK, Sent),
            _ => Json(HttpStatusCode.OK, Done),
        };
    }

    /// <summary>The file is where its id says; a file Telegram does not have is refused the way Bot API refuses it.</summary>
    private HttpResponseMessage FileAnswer(string body)
    {
        using var asked = System.Text.Json.JsonDocument.Parse(body);
        string id = asked.RootElement.GetProperty("file_id").GetString()!;
        return Files.TryGetValue(id, out byte[]? content)
            ? Json(HttpStatusCode.OK, $$"""{"ok":true,"result":{"file_id":"{{id}}","file_unique_id":"{{id}}u","file_size":{{content.Length}},"file_path":"files/{{id}}"} }""")
            : Json(HttpStatusCode.BadRequest, """{"ok":false,"error_code":400,"description":"Bad Request: file is too big"}""");
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
}
