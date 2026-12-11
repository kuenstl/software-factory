# Review skill: performance

- A query, file read or network call inside a loop that could run once.
- Loading a whole table or file when a filter, a page or a stream would do.
- Blocking on a task (`.Result`, `.Wait()`) or a lock on a path that many requests take.
- A collection that grows without a limit, or a cache without an end.
- Work repeated per call that could be computed once (regular expressions, serializer options).
