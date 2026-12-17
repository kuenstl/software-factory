## REQ-h8t7: Retention of run data

- **Status:** Implemented
- **Milestone:** 10
- **Rationale:** Every run stores a context bundle, a trajectory and an evidence bundle, and nothing deleted them (REQ-j3p3 open question). On the one laptop or server that runs the factory every night, the data folder only grew. A team must be able to say how long these files are kept (ADR-v68r).
- **Gherkin:** `Acceptance/Features/Retention.feature`
- **Tests:** `Web/RunDataRetentionTests`, `ui/src/lib/evidence.test.ts`
- **Implementation:** `Factory.Web/Hosting/RunDataRetention.cs`, `Factory.Web/Hosting/NightRunner.cs` (NightScheduler), `Factory.Core/Bundles/BundleStore.cs`, `Factory.Web/Hosting/TrajectoryStore.cs`, `Factory.Core/Evidence/EvidenceStore.cs`, `Factory.Core/FactoryMode.cs` (RetentionOptions), `Factory.Web/Api/ApiContracts.cs` (EvidenceDto), `ui/src/lib/evidence.ts`, `ui/src/routes/implementation/[id]/+page.svelte`

### User story

As the person who hosts the factory, I want the files of old runs removed after a number of days I set, so that the data folder does not fill the disk, while the runs themselves stay readable.

### Acceptance criteria

1. The setting `Factory:Retention:Days` says how many days the files of a run are kept after the run ended. It is 0 by default, which keeps everything, as before; a negative number counts as 0.
2. With a number above 0, the factory removes the files of every run that ended more than that many days ago: when it starts and then every hour, also when the scheduler is off (`Factory:SchedulerEnabled`). Planned and running runs are never touched.
3. The files of a run are its context bundle (folder, zip and checksum, also those of its critic rounds, REQ-mj26, and a replay folder, REQ-011), its trajectory (REQ-006) and its evidence bundle with its checksum and any files set aside as unrecorded (REQ-j3p3 AC2). All of them go together (REQ-j3p3 AC9).
4. The run and its result stay in the database: the lists, the metrics and the run's page keep working, and the page still shows the summary, the steps, the test output, the patch and the checks. In place of the trajectory the page says "The trajectory was removed with the run's files on 2026-12-16." The "Evidence" section says "Removed on 2026-12-16: the run is older than the factory keeps run files. Its SHA-256 was …" with the recorded hash, so a copy someone downloaded can still be compared; it offers no download and runs no check. The download and the check answer 404 (REQ-019), and the review board no longer names the run's evidence (REQ-j3p3 AC12).
5. Each removal is audited: `run.data.remove`, actor `factory`, target `run <id>`, with the number of days, the bytes removed and the evidence bundle's SHA-256. The audit log itself is never shortened (REQ-009).
6. A file that cannot be removed (in use, no permission) leaves the run as it is; the next hour tries again. One run's failure does not stop the others.

### Business rules

- The age of a run counts from when it ended, not from when it was planned.
- A run whose pull request is still open loses its files like any other: what the reviewers need (the diff, the findings, the run's report) is in the pull request and the database.

### Out of scope

- Removing runs, results, review findings or audit entries from the database.
- Removing the source mirror, workspaces or verification checkouts: the factory removes those when a run ends (REQ-004 AC7).
- A different retention time per kind of file, or per run type.
- Showing the size of the data folder, or the retention time, on the health page.
- Exporting the files before they are removed: download the evidence bundle (REQ-j3p3 AC6) or copy the data folder.

### Open questions

- Should the health page show the size of the run data and the retention time, so a team with the default sees the folder grow?
