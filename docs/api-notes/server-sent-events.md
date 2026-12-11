# Server-Sent Events (REQ-030, ADR-0032)

Checked against the ASP.NET Core 10 reference assemblies installed with the SDK
(`Microsoft.AspNetCore.App.Ref` 10.0.x, `Microsoft.AspNetCore.Http.Results.xml`) and compiled with
warnings as errors: `TypedResults.ServerSentEvents<T>(IAsyncEnumerable<SseItem<T>>)` writes
`text/event-stream`, one event per item with `SseItem<T>.EventType` as `event:`; a `string` data is
written as is, not as JSON. `System.Net.ServerSentEvents.SseItem<T>` and `SseParser.Create(stream)`
come with .NET 10 (`System.Net.ServerSentEvents.xml`); the acceptance steps read the stream with the
parser. EF Core's `SaveChangesInterceptor` (`SavingChanges[Async]`, `SavedChanges[Async]`,
`SaveChangesFailed[Async]`, `SaveChangesCanceled[Async]`) is registered with
`DbContextOptionsBuilder.AddInterceptors`; tried in `Web/ChangeFeedInterceptorTests`.

The UI reads the stream with `fetch` and `ReadableStream.getReader()` (WHATWG Streams, in every
supported browser and Node 22), not `EventSource`, which cannot send an `Authorization` header.
