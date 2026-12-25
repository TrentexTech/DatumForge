using System.ComponentModel;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace DatumForge.App.Mcp;

[SupportedOSPlatform("windows")]
internal static class WindowsPipeSecurity
{
    public static PipeSecurity CreateAcl()
    {
        using var identity = WindowsIdentity.GetCurrent();
        var user = identity.User ?? throw new UnauthorizedAccessException();
        var security = new PipeSecurity();
        security.SetOwner(user);
        // Windows named pipes are reachable over SMB. Deny network logons even for this account.
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null),
            PipeAccessRights.FullControl, AccessControlType.Deny));
        security.AddAccessRule(new PipeAccessRule(user, PipeAccessRights.FullControl, AccessControlType.Allow));
        return security;
    }

    public static void VerifyServer(NamedPipeClientStream pipe)
    {
        // CurrentUserOnly compares the pipe owner with the token's default owner, which
        // can be Administrators. Require the individual user SID and check elevation separately.
        using var identity = WindowsIdentity.GetCurrent();
        VerifyOwner(pipe.GetAccessControl(), identity.User);
        if (!GetNamedPipeServerProcessId(pipe.SafePipeHandle, out var pid))
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        const uint processQueryLimitedInformation = 0x1000;
        using var process = OpenProcess(processQueryLimitedInformation, false, pid);
        if (process.IsInvalid) throw new Win32Exception(Marshal.GetLastPInvokeError());
        if (!OpenProcessToken(process, TokenAccessLevels.Query, out var token))
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        using (token)
        {
            if (IsElevated(token) != IsElevated(identity.AccessToken))
                throw new UnauthorizedAccessException();
        }
    }

    internal static void VerifyOwner(PipeSecurity security, SecurityIdentifier? user)
    {
        if (user is null || security.GetOwner(typeof(SecurityIdentifier)) != user)
            throw new UnauthorizedAccessException();
    }

    private static bool IsElevated(SafeAccessTokenHandle token)
    {
        const int tokenElevation = 20;
        if (!GetTokenInformation(token, tokenElevation, out var elevated, sizeof(uint), out _))
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        return elevated != 0;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(uint access, bool inheritHandle, uint processId);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(SafeProcessHandle process, TokenAccessLevels access, out SafeAccessTokenHandle token);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool GetTokenInformation(SafeAccessTokenHandle token, int informationClass,
        out uint elevation, uint length, out uint returnedLength);
}
