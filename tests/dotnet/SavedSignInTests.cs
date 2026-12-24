using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using AudioRecorderTrayApp.Core;
using AudioRecorderTrayApp.Services;
using Supabase;
using Supabase.Gotrue;
using Xunit;

[Collection("Private files")]
public sealed class SavedSignInTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("therapy-notes-").FullName;
    private readonly string _originalRoot = PrivateFile.Root;
    private readonly SavedSignIn _saved = new();

    public SavedSignInTests() => PrivateFile.Root = _folder;

    public void Dispose()
    {
        PrivateFile.Root = _originalRoot;
        Directory.Delete(_folder, recursive: true);
    }

    private static Session Expired(string refreshToken) => new()
    {
        AccessToken = Token(DateTime.UtcNow.AddDays(-1)), RefreshToken = refreshToken, TokenType = "bearer", ExpiresIn = 3600,
        CreatedAt = DateTime.UtcNow.AddDays(-1), User = new User { Id = "user" }
    };

    private static string Token(DateTime expires)
    {
        static string Part(string json) => Convert.ToBase64String(Encoding.UTF8.GetBytes(json)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var seconds = new DateTimeOffset(expires).ToUnixTimeSeconds();
        return $"{Part("""{"alg":"HS256","typ":"JWT"}""")}.{Part($"{{\"sub\":\"user\",\"exp\":{seconds}}}")}.c2lnbmF0dXJl";
    }

    private static async Task<Supabase.Client> Start(string url)
    {
        var client = new Supabase.Client(url, "key", new SupabaseOptions { SessionHandler = new SavedSignIn() });
        await AudioRecorderTrayApp.App.RestoreSignInAsync(client);
        return client;
    }

    private static string FreeAddress()
    {
        var port = new TcpListener(IPAddress.Loopback, 0);
        port.Start();
        var address = $"http://127.0.0.1:{((IPEndPoint)port.LocalEndpoint).Port}";
        port.Stop();
        return address;
    }

    [Fact]
    public async Task A_refreshed_sign_in_is_saved_for_the_next_start()
    {
        _saved.SaveSession(Expired("first"));
        var (url, fresh) = (FreeAddress(), Token(DateTime.UtcNow.AddHours(1)));
        using var server = new HttpListener();
        server.Prefixes.Add(url + "/");
        server.Start();
        _ = Task.Run(async () =>
        {
            while (server.IsListening)
            {
                var context = await server.GetContextAsync();
                var request = await new StreamReader(context.Request.InputStream).ReadToEndAsync();
                context.Response.StatusCode = context.Request.RawUrl!.Contains("refresh_token") && request.Contains("first") ? 200 : 400;
                context.Response.ContentType = "application/json";
                await context.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(
                    """{"access_token":"TOKEN","refresh_token":"second","token_type":"bearer","expires_in":3600,"user":{"id":"user"}}""".Replace("TOKEN", fresh)));
                context.Response.Close();
            }
        });

        var client = await Start(url);

        Assert.Equal(fresh, client.Auth.CurrentSession?.AccessToken);
        Assert.Equal("second", _saved.LoadSession()?.RefreshToken);
    }

    [Fact]
    public async Task A_start_without_a_network_keeps_the_saved_sign_in()
    {
        _saved.SaveSession(Expired("first"));
        await Start(FreeAddress());
        Assert.Equal("first", _saved.LoadSession()?.RefreshToken);
    }
}
