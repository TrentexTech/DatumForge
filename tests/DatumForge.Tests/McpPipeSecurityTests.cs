using System.ComponentModel;
using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using DatumForge.App.Mcp;

namespace DatumForge.Tests;

public sealed class McpPipeSecurityTests
{
    [Fact]
    [SupportedOSPlatform("windows")]
    public void WindowsPipeOnlyAllowsTheIndividualLocalUser()
    {
        if (!OperatingSystem.IsWindows()) return;

        using var identity = WindowsIdentity.GetCurrent();
        var user = Assert.IsType<SecurityIdentifier>(identity.User);
        var acl = WindowsPipeSecurity.CreateAcl();
        Assert.Equal(user, acl.GetOwner(typeof(SecurityIdentifier)));
        var rules = acl.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<PipeAccessRule>().ToArray();
        Assert.Equal(2, rules.Length);
        var deny = Assert.Single(rules, r => r.AccessControlType == AccessControlType.Deny);
        Assert.Equal(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), deny.IdentityReference);
        Assert.Equal(PipeAccessRights.FullControl, deny.PipeAccessRights);
        var allow = Assert.Single(rules, r => r.AccessControlType == AccessControlType.Allow);
        Assert.Equal(user, allow.IdentityReference);
        WindowsPipeSecurity.VerifyOwner(acl, user);
    }

    [Fact]
    [SupportedOSPlatform("windows")]
    public void WindowsRelayRejectsGroupForeignAndMissingOwnersEvenWithUserAccess()
    {
        if (!OperatingSystem.IsWindows()) return;

        using var identity = WindowsIdentity.GetCurrent();
        var acl = WindowsPipeSecurity.CreateAcl();
        Assert.Throws<UnauthorizedAccessException>(() => WindowsPipeSecurity.VerifyOwner(acl, null));
        Assert.Throws<UnauthorizedAccessException>(() => WindowsPipeSecurity.VerifyOwner(new PipeSecurity(), identity.User));
        foreach (var owner in new[] { WellKnownSidType.BuiltinAdministratorsSid, WellKnownSidType.AnonymousSid })
        {
            acl.SetOwner(new SecurityIdentifier(owner, null));
            Assert.Throws<UnauthorizedAccessException>(() => WindowsPipeSecurity.VerifyOwner(acl, identity.User));
        }
    }

    [Fact]
    public void RelayDiagnosticsDistinguishFailuresWithoutExposingExceptionDetails()
    {
        var denied = LocalMcpHost.DescribeFailure("connecting", new UnauthorizedAccessException("private path"));
        Assert.Contains("connecting", denied);
        Assert.Contains("UnauthorizedAccessException", denied);
        Assert.Contains("0x80070005", denied);
        Assert.DoesNotContain("private path", denied);
        var timeout = LocalMcpHost.DescribeFailure("connecting", new TimeoutException());
        Assert.Contains("Enable MCP", timeout);
        var native = LocalMcpHost.DescribeFailure("verifying", new Win32Exception(5));
        Assert.Contains("Win32 5", native);
        var io = LocalMcpHost.DescribeFailure("relaying", new IOException("private data"));
        Assert.Contains("relaying", io);
        Assert.DoesNotContain("private data", io);
    }
}
