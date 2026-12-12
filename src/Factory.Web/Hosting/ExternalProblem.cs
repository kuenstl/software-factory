using Factory.Core.Ports;
using Factory.Core.Secrets;

namespace Factory.Web.Hosting;

/// <summary>
/// What a call to an external system may run into that is not the factory's fault: the system cannot
/// be reached, refuses the token or answers with an error, or the token is not stored or cannot be read.
/// The messages name the system, the status and the secret, never a token. Anything else is a bug.
/// </summary>
internal static class ExternalProblem
{
  public static bool Is(Exception e) =>
    e is ConnectorException or HttpRequestException or KeyNotFoundException
      or SecretNotFoundException or SecretUnreadableException
      // HttpClient's own timeout.
      or TaskCanceledException;
}
