using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using ModelContextProtocol.Server;

namespace DatumForge.App.Mcp;

/// <summary>The desktop owns the MCP session. The stdio subprocess only relays bytes.</summary>
internal static class LocalMcpHost
{
    // Match the same installation and user without putting profile paths into pipe names.
    private static readonly string PipeName = CreatePipeName();
    private const PipeOptions Options = PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly;

    private static string CreatePipeName()
    {
        var key = Environment.UserName + "\n" + AppContext.BaseDirectory;
        if (OperatingSystem.IsWindows()) key = key.ToUpperInvariant();
        return "datumforge-mcp-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..24];
    }

    public static string ClientConfiguration()
    {
        var command = Environment.ProcessPath ?? "dotnet";
        string[] args = Path.GetFileNameWithoutExtension(command).Equals("dotnet", StringComparison.OrdinalIgnoreCase)
            ? [Path.Combine(AppContext.BaseDirectory, "DatumForge.App.dll"), "--mcp-stdio"] : ["--mcp-stdio"];
        return JsonSerializer.Serialize(new { mcpServers = new { datumforge = new { command, args } } },
            new JsonSerializerOptions { WriteIndented = true });
    }

    private static NamedPipeServerStream OpenPipe()
    {
        if (!OperatingSystem.IsWindows())
            return new NamedPipeServerStream(PipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, Options);

        // Windows named pipes can also be reached over SMB. Explicitly deny network logons.
        // CurrentUserOnly would replace this ACL, so specify both rules here.
        using var identity = WindowsIdentity.GetCurrent();
        var user = identity.User ?? throw new UnauthorizedAccessException();
        var security = new PipeSecurity();
        security.SetOwner(user);
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null),
            PipeAccessRights.FullControl, AccessControlType.Deny));
        security.AddAccessRule(new PipeAccessRule(user, PipeAccessRights.FullControl, AccessControlType.Allow));
        return NamedPipeServerStreamAcl.Create(PipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous, 0, 0, security);
    }

    public static async Task ListenAsync(McpWorkspace workspace, Action<bool> connected, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            await using var pipe = OpenPipe();
            await pipe.WaitForConnectionAsync(stop);
            connected(true);
            try
            {
                await using var transport = new StreamServerTransport(pipe, pipe, "DatumForge");
                await using var server = McpServer.Create(transport, workspace.CreateOptions());
                await server.RunAsync(stop);
            }
            catch (IOException) { /* A client can disconnect without a shutdown message. */ }
            catch (OperationCanceledException) when (!stop.IsCancellationRequested) { /* Initialization timed out. */ }
            finally { connected(false); }
        }
    }

    public static async Task<int> RelayAsync()
    {
        try
        {
            await using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut, Options,
                TokenImpersonationLevel.Identification);
            await pipe.ConnectAsync(3000);
            using var input = Console.OpenStandardInput();
            using var output = Console.OpenStandardOutput();
            // The console input handle may block synchronously even on CopyToAsync.
            var requests = Task.Run(() => input.CopyToAsync(pipe));
            var responses = pipe.CopyToAsync(output);
            await await Task.WhenAny(requests, responses);
            return 0;
        }
        catch (Exception error) when (error is IOException or TimeoutException or UnauthorizedAccessException)
        {
            await Console.Error.WriteLineAsync("Cannot connect to DatumForge. Enable MCP in the same installation and disconnect other clients.");
            return 1;
        }
    }
}
