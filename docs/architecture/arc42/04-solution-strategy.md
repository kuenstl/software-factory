# 4. Solution strategy

| Goal | Approach | Decision |
| --- | --- | --- |
| Tokens in one place | The orchestrator (`Factory.Web`) is the composition root and the only holder of connector clients; executors depend only on Core | ADR-0002, QUAL-001 |
| Runs without customer systems | Ports in Core, fakes in `Factory.Connectors/Fakes`, `FakeExecutor`; demo mode wires them all | ADR-0003 |
| Agents are replaceable | `IExecutor`: FakeExecutor, CopilotSdkExecutor, BuildAgentExecutor | ADR-0010, ADR-0015 |
| Behaviour by configuration, not code | Versioned `factory/` folder (prompts, run types, risk zones) | ADR-0008 |
| Rules stay testable | Pure rules in Core (refinement state machine, planner, guard, review rules); I/O at the edges | ADR-0012, ADR-0013, ADR-0014 |
| One audited write path | `OutboundWriter` performs and audits every outbound write | ADR-0012, QUAL-006 |
| Requirements stay true | Requirements, Gherkin, traceability, ADRs and arc42 checked by `DocumentationTests`; coverage gated | ADR-0005, ADR-0024 |
