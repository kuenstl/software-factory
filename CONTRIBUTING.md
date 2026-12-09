# Contributing

Thanks for helping. The rules for every change, by people and by AI agents alike, are
in [AGENTS.md](AGENTS.md); please read it first. In short: name the requirement
(`REQ-###` / `QUAL-###`) your change serves, write the Gherkin scenario before the
code, keep everything runnable without customer systems, and run the build commands
listed there before you open a pull request.

## License of contributions

The project is licensed under the [MIT License](LICENSE). By submitting a pull
request you agree that your contribution is licensed under the same terms
("inbound = outbound"), and you confirm that you have the right to submit it.

Do not add third-party code, fonts, icons or other assets without their license.
Anything checked in that the project did not write is listed, with its license
text, in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md); a new runtime dependency
under a copyleft license needs an ADR first.

## Never commit

Secrets, tokens, customer data or recordings of real Jira, Bitbucket or TeamCity
responses, and the build outputs listed in rule 10 of AGENTS.md.
