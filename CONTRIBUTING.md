# Contributing

Bug reports, fixes and support for new API features are welcome.

## Before you start

- For anything larger than a small fix, open an issue first so the approach can be agreed before you write code.
- Report security problems privately, as described in [SECURITY.md](SECURITY.md), not in an issue.

## Building and testing

You need the .NET SDK version named in [`global.json`](global.json) (10.0.301 or a later feature band).

```bash
dotnet build NuanceLabs.Net.slnx
dotnet test NuanceLabs.Net.slnx
```

Tests must run offline. Use the fakes in the test projects; never call the live API or commit an API key or session
token.

## Conventions

- Warnings are errors, and the .NET analyzers run at `latest-recommended`. The build must pass with no warnings.
- Every public type and member has XML documentation; the build fails without it.
- Keep `NuanceLabs.Net` free of package dependencies. Anything that needs LiveKit belongs in `NuanceLabs.Net.LiveKit`.
- Match the API's names and limits as the [Nuance Labs documentation](https://docs.nuancelabs.ai/) states them, and
  link the page in the pull request when you add or change an API feature.
- Commit messages follow [Conventional Commits](https://www.conventionalcommits.org/): `feat:`, `fix:`, `docs:`,
  `chore:`, `test:`.
- Add a line to [CHANGELOG.md](CHANGELOG.md) under Unreleased for any change users will notice.

## Pull requests

Keep each pull request to one change, with tests that fail without it. CI builds and tests on Linux, Windows and
macOS; it must pass before a merge.

By contributing, you agree that your contributions are licensed under the [MIT License](LICENSE).
