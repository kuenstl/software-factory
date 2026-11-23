using System.Text;

namespace Factory.Web.Secrets;

/// <summary>Reads one line from the console without showing it, for the <c>secrets set</c> prompt.</summary>
public sealed class HiddenConsoleReader : TextReader
{
  public override string? ReadLine()
  {
    var line = new StringBuilder();
    while (true)
    {
      var key = Console.ReadKey(intercept: true);
      switch (key.Key)
      {
        case ConsoleKey.Enter:
          return line.ToString();
        case ConsoleKey.Backspace when line.Length > 0:
          line.Length--;
          break;
        default:
          if (!char.IsControl(key.KeyChar))
          {
            line.Append(key.KeyChar);
          }

          break;
      }
    }
  }

  public override Task<string?> ReadLineAsync() => Task.FromResult(ReadLine());

  public override ValueTask<string?> ReadLineAsync(CancellationToken cancellationToken) => ValueTask.FromResult(ReadLine());
}
