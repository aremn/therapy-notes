using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AudioRecorderTrayApp;
using AudioRecorderTrayApp.Core;
using Xunit;

public class AnalysisApiTests
{
    private sealed class Server(params Func<HttpResponseMessage>[] answers) : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            Assert.Equal("Bearer token", request.Headers.Authorization?.ToString());
            Requests.Add(await request.Content!.ReadAsStringAsync(cancellation));
            return answers[Requests.Count - 1]();
        }
    }

    private static readonly byte[] Key = RandomNumberGenerator.GetBytes(32);

    private static Func<HttpResponseMessage> Answer(HttpStatusCode status, string body = "") =>
        () => new HttpResponseMessage(status) { Content = new StringContent(body) };

    private static Task<string?> Submit(Server server, string text = "client: hello") =>
        new AnalysisApi(new HttpClient(server), TimeSpan.Zero).SubmitAsync("http://server/", "token", text, Key, 60, "client-1");

    [Theory]
    [InlineData("""{"transcriptionId": "7"}""", "7")]
    [InlineData("""{"success": true, "data": {"id": "7"}}""", "7")]
    [InlineData("""{"result": {"recording_id": 7}}""", "7")]
    [InlineData("""{"success": true}""", null)]
    [InlineData("accepted", null)]
    public async Task Finds_the_id_in_the_answer(string body, string? expected) =>
        Assert.Equal(expected, await Submit(new Server(Answer(HttpStatusCode.OK, body))));

    [Fact]
    public async Task Text_leaves_the_computer_encrypted()
    {
        var server = new Server(Answer(HttpStatusCode.OK, "{}"));
        await Submit(server, "client: тайна");

        var sent = JsonDocument.Parse(server.Requests.Single()).RootElement;
        byte[] Bytes(string name) => Convert.FromBase64String(sent.GetProperty(name).GetString()!);
        var text = new byte[Bytes("payload_ct").Length];
        using var aes = new AesGcm(Key, 16);
        aes.Decrypt(Bytes("payload_nonce"), Bytes("payload_ct"), Bytes("payload_tag"), text);
        Assert.Equal("client: тайна", Encoding.UTF8.GetString(text));
        Assert.Equal((60, "client-1"), (sent.GetProperty("duration_seconds").GetInt32(), sent.GetProperty("client_id").GetString()));
    }

    [Fact]
    public async Task Tries_again_after_network_and_server_errors()
    {
        var server = new Server(
            () => throw new HttpRequestException("no network"),
            Answer(HttpStatusCode.BadGateway),
            Answer(HttpStatusCode.OK, """{"id": "7"}"""));
        Assert.Equal("7", await Submit(server));
    }

    [Fact]
    public async Task Gives_up_after_three_attempts()
    {
        Func<HttpResponseMessage> offline = () => throw new HttpRequestException("no network");
        var server = new Server(offline, offline, offline);
        await Assert.ThrowsAsync<HttpRequestException>(() => Submit(server));
        Assert.Equal(3, server.Requests.Count);
    }

    [Fact]
    public async Task A_refusal_is_not_repeated()
    {
        var refused = new Server(Answer(HttpStatusCode.BadRequest));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Submit(refused));
        var expired = new Server(Answer(HttpStatusCode.Unauthorized));
        await Assert.ThrowsAsync<SignInExpiredException>(() => Submit(expired));
        Assert.Equal((1, 1), (refused.Requests.Count, expired.Requests.Count));
    }

    [Fact]
    public void Lines_keep_the_numbers_the_report_refers_to() =>
        Assert.Equal(["[0] client: a", "[2] therapist: b", "[7] client: c"],
            TextUploader.NumberLines("client: a\r\n\ntherapist: b  \n[7] client: c")
                .Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries));
}
