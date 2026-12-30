# Repository security automation

## Static analysis

The CodeQL workflow analyzes both C# and JavaScript/TypeScript on pull requests targeting main, pushes to main, and a weekly schedule. Findings are uploaded to GitHub code scanning when repository security features and the token permissions are available.

- C# uses CodeQL autobuild so the .NET project is compiled during extraction.
- JavaScript/TypeScript uses source analysis without executing the frontend build.
- The workflow has read-only repository contents permission plus the minimum security-events/actions permissions required to publish analysis.
- Review new alerts and triage them; do not suppress findings solely to make a check green.

## Dependency update monitoring

Dependabot checks GitHub Actions, NuGet dependencies in the API project, and npm dependencies in the root workspace weekly. Updates are proposed as pull requests for review and CI validation; they are not merged automatically.

## Merge policy

The CI Required quality gate remains the repository's build-and-test gate. CodeQL alerts and Dependabot PRs require human/security review according to deployment risk. Configure repository rules to require the quality gate, block force pushes, require pull requests, and dismiss stale approvals when the base branch changes.

The current automation integration cannot verify or change the repository's branch protection settings. A repository administrator must verify the active ruleset and required check in GitHub settings; the presence of this document or a green CI run does not establish branch protection.
