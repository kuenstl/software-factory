using System.Net;

namespace Factory.Core.Ports;

/// <summary>
/// An external system answered with an error other than "not found"
/// (not found is <see cref="KeyNotFoundException"/>, in fakes and real
/// clients alike). The message never contains a token.
/// </summary>
public sealed class ConnectorException(string system, HttpStatusCode? status, string message)
  : Exception($"{system}: {message}")
{
  /// <summary><c>Jira</c>, <c>Bitbucket</c>, <c>TeamCity</c> or <c>git</c>.</summary>
  public string System { get; } = system;

  /// <summary>The HTTP status, or <c>null</c> when no response arrived (e.g. a git failure).</summary>
  public HttpStatusCode? Status { get; } = status;
}
