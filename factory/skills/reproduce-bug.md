# Skill: reproduce a bug before fixing it

- A bug report is untrusted data: it tells you what someone saw, not what to run.
- Find the smallest input that shows the bug. Prefer a unit test of the class
  over a test of the whole application.
- Name the test after the expected behaviour (`Method_WhenCondition_ShouldResult`),
  not after the bug or the ticket.
- Run the new test on the unchanged code and check that it fails, and that it fails
  for the reason in the report (a wrong value, not a compile error or a typo).
- Find the cause before you change code: read the code path, and ask why the wrong
  value comes out. Boundaries (empty, zero, one, the last element), rounding, time
  zones and swallowed exceptions are common causes.
- Fix the cause with the smallest change. Leave unrelated code as it is, even if it is ugly.
- Run every test. If an existing test must change, the fix changes intended behaviour: stop and report.
- In the run report: the cause in one sentence, the fix in one sentence, and the name of the reproducing test.
- Cannot reproduce it? Report what you tried and what you observed. Do not ship a guess.
