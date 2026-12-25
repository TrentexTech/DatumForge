using System.ComponentModel;
using System.IO.Pipes;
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
    private static readonly PipeOptions Options = OperatingSystem.IsWindows()
        ? PipeOptions.Asynchronous
        : PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly;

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

        return NamedPipeServerStreamAcl.Create(PipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
            Options, 0, 0, WindowsPipeSecurity.CreateAcl());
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
        var stage = "connecting to the local pipe";
        try
        {
            await using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut, Options,
                TokenImpersonationLevel.Identification);
            await pipe.ConnectAsync(3000);
            if (OperatingSystem.IsWindows())
            {
                stage = "verifying the Windows pipe owner and elevation";
                WindowsPipeSecurity.VerifyServer(pipe);
            }
            stage = "relaying MCP messages";
            using var input = Console.OpenStandardInput();
            using var output = Console.OpenStandardOutput();
            // The console input handle may block synchronously even on CopyToAsync.
            var requests = Task.Run(() => input.CopyToAsync(pipe));
            var responses = pipe.CopyToAsync(output);
            await await Task.WhenAny(requests, responses);
            return 0;
        }
        catch (Exception error) when (error is IOException or TimeoutException or UnauthorizedAccessException
            or Win32Exception or System.Security.SecurityException)
        {
            await Console.Error.WriteLineAsync(DescribeFailure(stage, error));
            return 1;
        }
    }

    internal static string DescribeFailure(string stage, Exception error)
    {
        // Keep stdout clean for JSON-RPC. Raw exception messages may contain paths or identities.
        var code = error is Win32Exception native ? $"Win32 {native.NativeErrorCode}" : $"0x{error.HResult:X8}";
        var hint = error switch
        {
            TimeoutException => "Enable MCP in the same installation and disconnect other clients.",
            UnauthorizedAccessException or System.Security.SecurityException or Win32Exception =>
                "Check that both processes use the same account and elevation and that local pipe access is allowed.",
            _ => "Check the desktop session and reconnect the client."
        };
        return $"DatumForge MCP failed while {stage} ({error.GetType().Name}, {code}). {hint}";
    }
}
