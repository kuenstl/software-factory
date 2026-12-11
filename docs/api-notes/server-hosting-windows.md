# Server hosting on Windows (REQ-018, ADR-0037)

Checked on 2026-12-09 against the XML documentation in the packages and reference assemblies,
because learn.microsoft.com was not reachable from the build environment; compiled with
warnings as errors and, where Linux allows, tried in `Web/ServerHostingTests`.

| Call | Source | Notes |
| --- | --- | --- |
| `AuthenticationBuilder.AddNegotiate()` | `Microsoft.AspNetCore.Authentication.Negotiate` 10.0.15 | "Negotiate (also known as Windows, Kerberos, or NTLM) authentication"; `EnableLdap` "should only be used on Linux". Tried: the handler answers every request itself and throws `NotSupportedException` without Kestrel's `IConnectionItemsFeature`, so TestServer tests remove the scheme. |
| `IServiceCollection.AddWindowsService(Action<WindowsServiceLifetimeOptions>)`, `WindowsServiceHelpers.IsWindowsService()` | `Microsoft.Extensions.Hosting.WindowsServices` 10.0.15 | "context aware and will only activate if it detects the process is running as a Windows Service"; it does not set the content root, so `Program.cs` sets it to `AppContext.BaseDirectory` for a service. |
| `KestrelServerOptions.ListenAnyIP(int, Action<ListenOptions>)`, `ListenOptions.UseHttps(X509Certificate2)`, `HttpProtocols.Http1` | `Microsoft.AspNetCore.Server.Kestrel.Core.xml` (App.Ref 10.0.15) | Tried with a self-signed certificate: HTTPS answers, plain HTTP on the same port does not. |
| `AuthorizationPolicyBuilder.RequireRole(params string[])` | `Microsoft.AspNetCore.Authorization.xml` | with `WindowsPrincipal.IsInRole(string)`: "belongs to the Windows user group with the specified name" (`System.Security.Principal.Windows.xml`). |
| `IDataProtectionBuilder.ProtectKeysWithDpapiNG(string, DpapiNGProtectionDescriptorFlags)` | `Microsoft.AspNetCore.DataProtection.xml` | Windows 8 / Server 2012 and later; the parameterless overload protects for "the current Windows user account". |
| `X509Store`, `X509Certificate2Collection.Find(FindByThumbprint, …)` | .NET 10 BCL | tried in `CurrentUser\My` on Linux. |

**UNVERIFIED** (to be tried on a Windows Server in a domain, see `docs/setup-windows-server.md`):
- that Negotiate does not work over HTTP/2, the reason the endpoint offers HTTP/1.1 only;
- the `SID=… OR SID=…` syntax of DPAPI-NG protection descriptors;
- `sc.exe config <service> obj= <domain>\<gmsa>$` without `password=` for a gMSA, and that it grants "Log on as a service";
- `sc.exe failure <service> reset= … actions= restart/60000/…`;
- `New-Service`, `New-NetFirewallRule`/`Remove-NetFirewallRule -DisplayName`, `icacls … /inheritance:r /grant:r *<SID>:(OI)(CI)F` as used in `deploy/windows-server/install.ps1`; both scripts parse in PowerShell 7.4.

## Sources

| System | Document (version) | Link |
| --- | --- | --- |
| .NET | XML docs of `Microsoft.AspNetCore.Authentication.Negotiate` and `Microsoft.Extensions.Hosting.WindowsServices` 10.0.15, `Microsoft.AspNetCore.App.Ref` 10.0.15 (server hosting) | NuGet packages and the SDK's reference packs (above) |
