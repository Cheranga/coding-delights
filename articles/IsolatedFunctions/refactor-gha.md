# GitHub Actions refactoring plan

## Goal

Make the workflows in `Cheranga/coding-delights` easier to follow, reuse
common work, and publish the Function App package only once per release run.

## Task tracker

Tasks are complete for the agreed refactor scope. Where original acceptance
criteria were not verified, the tracker labels follow-ups as deferred; see
each task and the closeout guidance for details.

**Closeout:** The owner confirmed successful dev, QA, and production
deployments and QA branch blocking. The workflow refactor is complete for the
agreed scope. Deferred follow-ups remain unverified and are not represented
as passed checks.

### Phase 1 — Establish contracts

- [x] [GHA-01 — Capture the existing workflow behavior.](#gha-01)
- [x] [GHA-02 — Confirm security and rollout prerequisites.](#gha-02) **Follow-ups deferred.**
- [x] [GHA-03 — Document trust boundaries.](#gha-03)
- [x] [GHA-04 — Decide versioning and release-note compatibility.](#gha-04)

### Phase 2 — Consolidate CI

- [x] [GHA-05 — Reuse project validation.](#gha-05)
- [x] [GHA-06 — Run lint once per entry workflow.](#gha-06)
- [x] [GHA-07 — Align build and test configuration.](#gha-07) **Follow-ups deferred.**
- [x] [GHA-08 — Preserve diagnostics and integration requirements.](#gha-08) **Follow-ups deferred.**

### Phase 3 — Build once and deploy

- [x] [GHA-09 — Publish one package per eligible run.](#gha-09)
- [x] [GHA-10 — Record package provenance.](#gha-10)
- [x] [GHA-11 — Consume the package in deployments.](#gha-11)
- [x] [GHA-12 — Keep orchestration explicit.](#gha-12) **Follow-ups deferred.**
- [x] [GHA-13 — Avoid unsafe cross-run reuse.](#gha-13)

### Phase 4 — Simplify release creation

- [x] [GHA-14 — Replace release publishing.](#gha-14)
- [x] [GHA-15 — Evaluate native release notes.](#gha-15)
- [x] [GHA-16 — Implement tested version calculation.](#gha-16)

### Phase 5 — Clarify Azure deployment

- [x] [GHA-17 — Keep supported Azure integrations.](#gha-17)
- [x] [GHA-18 — Make deployment inputs clear.](#gha-18)
- [x] [GHA-19 — Preserve Bicep contracts.](#gha-19) **Follow-ups deferred.**
- [x] [GHA-20 — Plan deployment concurrency.](#gha-20) **Follow-ups deferred.**

### Phase 6 — Verify and roll out

- [x] [GHA-21 — Validate locally.](#gha-21) **Follow-ups deferred.**
- [x] [GHA-22 — Verify NonProd scenarios.](#gha-22) **Follow-ups deferred.**
- [x] [GHA-23 — Verify a controlled Gold Release.](#gha-23) **Follow-ups deferred.**
- [x] [GHA-24 — Update documentation and protection rules.](#gha-24) **Follow-ups deferred.**

## Current behavior and findings

- **Articles CI:** `ci-articles.yml` runs Husky once, then calls
  `ci-application.yml` for the three non-Isolated Functions test projects in a
  matrix. The Isolated Functions unit and integration projects are excluded
  from Articles CI; the unit project remains in release CI.
- **NonProd Release:** `cd-pr-release.yml` runs CI for PRs targeting `main`,
  pushes to `main`, and manual dispatch. Successful eligible runs deploy to
  `dev` only. Fork PRs run CI but do not deploy.
- **Gold Release:** `cd-release.yml` runs Function App unit tests, creates a
  tag and GitHub release, then deploys sequentially to `dev`, `qa`, and `prod`.
  QA and production use GitHub environment approval rules.
- **Deployment:** `build-function-app.yml` publishes one ZIP per eligible run.
  `deploy-function-app.yml` downloads that ZIP, logs in using OIDC,
  provisions subscription-scoped Bicep resources, and deploys it. It no longer
  performs a separate source or package digest verification.
- **Build configuration:** CI builds and tests `Release`, without a second
  build during testing. The Function App unit-test project currently has no
  discoverable tests.
- **Release creation:** `mathieudutour/github-tag-action` calculates the
  selected bump in dry-run mode; `ncipollo/release-action` creates the release
  and, if needed, a tag at the packaged commit, with GitHub-generated notes.
  The selected bump is authoritative; commit markers do not override it.
- **Infrastructure:** the Bicep templates create the resource group, storage,
  Application Insights, Y1 plan, Key Vault, Function App, app settings, and
  runtime role assignments. The workflow supplies shared Service Bus settings.

## Target flow

```text
Articles CI
  ├─ Lint once
  └─ Validate the three included article test projects

NonProd Release
  ├─ Lint and validate Function App unit tests
  ├─ Publish one package for eligible runs
  └─ Deploy the package to dev

Gold Release
  ├─ Lint and validate Function App unit tests
  ├─ Publish one package
  ├─ Determine release version
  ├─ Create one tag and release for the validated commit
  └─ Deploy the same package: dev → QA approval → production approval
```

The sequence above is a proposed job graph; version calculation, packaging,
and release creation may be separate jobs if that keeps the implementation
clear. Do not publish a release or deploy if required earlier jobs fail.
Creating the GitHub release before deployment preserves the current release
lifecycle; a failed deployment can therefore leave a published release.

## Proposed workflow responsibilities

| Workflow | Responsibility |
|---|---|
| `ci-lint.yml` | Reusable Husky lint job, called once per entry workflow. |
| `ci-application.yml` | Reusable .NET restore, build, test, and TRX upload for one project. |
| `ci-articles.yml` | Entry point for article validation and the three-project matrix. |
| `build-function-app.yml` | Reusable Function App packaging and artifact upload. |
| `deploy-function-app.yml` | Reusable environment-gated OIDC login, optional Bicep provisioning, artifact download, and deployment. |
| `cd-pr-release.yml` | NonProd orchestration: validation, one package, then `dev`. |
| `cd-release.yml` | Gold orchestration: validation, version, one package, release, and sequential deployments. |
| `.github/release.yml` | Candidate configuration for GitHub-generated release-note categories. |

Use a small reusable lint workflow or a clearly named job where it reduces
duplication. Keep provisioning and deployment together initially: each
environment needs the same approval, Azure login, and package. Add another
reusable workflow only when it has a clear independent consumer.

## Phase 1 — Establish contracts

<a id="gha-01"></a>

**GHA-01 — Capture the existing workflow behavior.** Record triggers,
  required check names, permissions, environment gates, artifact expectations,
  release behavior, and the five Articles CI project paths. Inspect any branch
  protection rules that reference existing check names before changing them.

### Baseline captured on 2026-12-06

The workflow files below were inspected at local commit `56da7d1`; branch
protection and environment details are a read-only GitHub snapshot and can
change independently. No workflow or repository settings were changed.

#### Entry points and reusable workflows

| Workflow | Triggers and execution contract |
|---|---|
| `ci-articles.yml` | Pushes affecting `articles/**` or `.github/**`, on any branch, and manual dispatch. Calls `articles-validation-checks.yml`. Workflow-level concurrency group `CI Articles` does not explicitly cancel in-progress runs; pending runs can be superseded. |
| `articles-validation-checks.yml` | Reusable only. Runs a five-project matrix on `ubuntu-latest`; each job checks out, installs .NET 8, restores tools, runs Husky lint, restores, builds, and tests. Matrix fail-fast is not overridden. |
| `cd-pr-release.yml` | PR `opened`, `reopened`, and `synchronize` targeting `main`; push to `main`; or manual dispatch. Runs Function App unit CI, generates a UTC minute-based version, then deploys to `dev`. Fork PRs skip the deployment job; same-repository PRs are not independently validated for author trust by that condition. |
| `cd-release.yml` | Manual dispatch with `release_type` of `patch`, `minor`, or `major` (default `patch`). Runs unit CI, tags and creates a release, then deploys in order to `dev`, `qa`, and `prod`. |
| `ci-application.yml` | Reusable only; requires `project-path`. Each caller gets checkout, .NET 8 setup, tool restore/Husky lint, project restore, Release build, and test. |
| `deploy-function-app.yml` | Reusable only; requires environment, app/deployment/function names, project path, and Bicep path. Optional `version_number` defaults to empty and `skip_provisioning` defaults to `false`. Its actual deployment job targets the supplied GitHub environment. |

`NonProd Release` uses a concurrency group based on PR number or ref with
`cancel-in-progress: true`; separate PRs and Gold Release can still overlap
on `dev`. `Gold Release` uses the `Gold Release` concurrency group without
explicitly cancelling an in-progress run. Reusable workflows run in separate
jobs/runners and do not share local files by default.

#### Test projects and outputs

Articles CI's existing matrix is:

1. `articles/BunsenBurner/tests/ToDoApi.BunsenBurner.Tests/ToDoApi.BunsenBurner.Tests.csproj`
2. `articles/BunsenBurner/tests/ToDoApi.Tests/ToDoApi.Tests.csproj`
3. `articles/ResilientHttpClients/tests/ResilientHttpClients.Services.Tests/ResilientHttpClients.Services.Tests.csproj`
4. `articles/IsolatedFunctions/tests/OrderProcessorFuncApp.Tests/OrderProcessorFuncApp.Tests.csproj`
5. `articles/IsolatedFunctions/tests/OrderProcessorFuncApp.Integration.Tests/OrderProcessorFuncApp.Integration.Tests.csproj`

The two release workflows use only project 4. Each CI job runs
`dotnet build --configuration Release --no-restore`, followed by `dotnet test
--no-restore` without a configuration; test therefore normally uses Debug.
The TRX logger writes `test-results.trx` locally, but no workflow uploads it.
The integration test fixture uses Docker, Azurite, SQL Server, Service Bus
emulation, and a Function App image; preserve runner support for these.

The deployment workflow runs `dotnet publish -c Release -o <version>` on each
environment runner, then passes that local directory to
`Azure/functions-action@v1` for the production slot. There is currently no
GitHub Actions upload/download artifact or shared deployment package. Gold
therefore publishes independently three times.

#### Release, permissions, and Azure contract

- The NonProd version job outputs a UTC `yyyyMMddHHmm` value. The reusable
  deployment has a local-time minute-based fallback when no version is
  supplied. These values name the publish directory and are passed to Bicep.
- Gold's `anothrNick/github-tag-action@v1` receives `WITH_V: true`,
  `DEFAULT_BRANCH: main`, and the selected `DEFAULT_BUMP`; its `new_tag`
  output drives Release Drafter, release creation, and all deployment
  versions. Commit-message bump markers can override the default. The release
  is created before deployment using the Release Drafter body and
  `ncipollo/release-action@v1`.
- CI reusable workflows declare `contents: read` and `packages: read`.
  The NonProd CI caller also explicitly grants those permissions; Gold CI has
  no caller-job permission declaration and is bounded by the caller's effective
  token defaults. Both version/release jobs currently declare
  `contents: write` and `packages: read`.
- Each deployment caller explicitly grants `contents: read`, `deployments:
  write`, and `id-token: write`. The reusable deployment job narrows its
  token to `contents: read` and `id-token: write`. The three explicitly passed
  secrets are `AZURE_CLIENT_ID`, `AZURE_TENANT_ID`, and
  `AZURE_SUBSCRIPTION_ID`; `azure/login@v2` uses them for OIDC.
- Unless skipped, `azure/arm-deploy@v2` deploys `main.bicep` at subscription
  scope in `australiasoutheast`. It supplies the app name, version,
  environment, and shared Service Bus resource group `cchat-rg-shared-infra`,
  namespace `cchat-sbns-shared`, queue `temp-orders`, and authorization rule
  `ReadWrite`. Preserve these inputs, scopes, and existing resource names.

#### GitHub protection and check-name snapshot

- Classic protection on `main` requires the **`CodeQL`** status check from
  GitHub App ID `57789`, strict up-to-date checks, one PR approval, linear
  history, and resolved conversations. Admin enforcement is disabled.
- An active repository branch ruleset named `default-rule` was returned. Its
  listed rules include PR review, deletion, and non-fast-forward restrictions,
  but no required-status-check rule. The effective branch-rules endpoint
  returned an empty list; do not infer applicability from the ruleset name
  alone. Organization-level rules and future settings should be rechecked
  before rollout.
- Recent run job names include `CI / Restore, Build, and Test`,
  `Version and Release`, `Tag and Release`, `Deploy to dev / deploy`,
  `Deploy to qa / deploy`, and `Deploy to PROD / deploy`. Articles matrix
  checks use `CI Articles / Checklist (<project path>)`; GitHub truncated
  several long names in the returned run data. None of these workflow check
  names was listed in the inspected classic required-check configuration.
- At inspection, `dev` had no environment protection rule; `qa` had a
  required-reviewer rule but no deployment branch policy; `prod` had a
  required-reviewer rule and a custom branch policy allowing `main`. Verify
  actual approvals and intended QA restrictions in GHA-02 and GHA-23.

<a id="gha-02"></a>

**GHA-02 — Confirm security and rollout prerequisites.** Verify that
  `dev`, `qa`, and `prod` exist, OIDC credentials are configured, and QA and
  production approvals and intended deployment-branch restrictions are enforced.
  A previous read-only check found no QA deployment branch policy; recheck it.

**Status: incomplete — QA branch restriction configured; verification pending.** A read-only
inspection on 2026-12-06, updated on 2026-12-07, found:

- All three GitHub environments exist and each requires a reviewer; self-review
  prevention is disabled. PR run
  [`47705177407`](https://github.com/Cheranga/coding-delights/actions/runs/47705177407)
  records approval for `dev` and a successful deployment.
- `prod` and `qa` have custom deployment branch policies allowing `main`.
  The QA policy lists one branch pattern, `main`, and no tag patterns.
- The repository has Actions secrets named `AZURE_CLIENT_ID`, `AZURE_TENANT_ID`,
  and `AZURE_SUBSCRIPTION_ID`; GitHub does not expose their values for comparison.
  The Entra app `github-coding-delights-deploy` has three federated credentials
  for the expected `dev`, `qa`, and `prod` environment subjects, with GitHub's
  issuer and the Azure token-exchange audience. The repository reports the
  default name-based OIDC subject format.
- Gold Release run `47592060877` succeeded for all three deployment jobs and
  records approvals for both `qa` and `prod`. This is evidence that federation
  and approvals worked for that run, not a guarantee of current secret values
  or future permissions.

**To finish GHA-02:** verify that an allowed QA run is gated and a disallowed
ref is blocked. Reconfirm reviewer eligibility and the desired self-review
policy. Do not mark the task complete until these checks pass. The QA `main`
policy was already configured when checked; no settings were changed during
this inspection.

<a id="gha-03"></a>

**GHA-03 — Document trust boundaries.** Preserve fork PR CI without
  deployment. Same-repository PR deployments must be restricted to trusted code
  and authors. One shared Azure identity can exercise its permissions across all
  environments, even when a token was obtained through `dev`; environment gates
  are not an Azure isolation boundary.

### Trust contract decided on 2026-12-06

- **Fork PRs:** run CI without packaging for deployment, environment access,
  Azure credentials, or deployment. Do not switch to `pull_request_target`
  and execute untrusted PR code with elevated permissions.
- **Same-repository PRs:** CI may run, but deployment to `dev` requires a
  configured environment reviewer to approve after reviewing the exact commit
  being deployed, its PR changes, workflow changes, and package run.
  Same-repository membership alone does not establish that the code is trusted.
  If the commit or workflow changes after review, review the new run again.
- **Other `dev` deployments:** the same environment approval applies to pushes,
  manual runs, and Gold Release deployments. The reviewer must be authorized
  to accept the shared Azure identity's full permissions, not just dev changes.
  Rejection or a missing approval must block the deployment and downstream
  environments.
- **Shared identity:** the three OIDC subjects authenticate the same Azure
  principal. Once a `dev` job obtains a token, it can use every Azure permission
  assigned to that principal; QA and production approval rules cannot prevent
  that principal from accessing other environments. Repository writers, workflow
  maintainers, environment administrators, and eligible reviewers are part of
  the trust boundary. Repository-level secrets are not protected by an
  environment gate; avoid exposing other sensitive secrets to untrusted PR code.
- **Configured:** `dev` now requires a reviewer, and PR run `47705177407`
  records approval and successful deployment. Self-review prevention is disabled;
  self-approval is not an independent review. Verify reviewer eligibility and
  administrator-bypass settings, and that no other workflow can obtain the same
  `dev` subject without the intended gate. Review any allowed deployment-ref
  patterns against PR merge refs; a branch-only `main` rule would block PR
  deployments.

The successful run confirms approval for that deployment, not every trust
boundary. The owner subsequently confirmed that QA branch blocking works.

<a id="gha-04"></a>

**GHA-04 — Decide versioning and release-note compatibility.** Before
  replacing the current tag action, decide initial version, eligible tags,
  prereleases, commit-marker precedence, already-tagged commits, duplicate
  tags, and retry behavior. Compare GitHub-generated notes with current
  Release Drafter output and decide whether formatting or category changes are
  acceptable. Record the decisions before implementing the replacement.

### Release contract decided on 2026-12-06

- **Version source:** consider repository-wide stable tags in the exact
  `vMAJOR.MINOR.PATCH` format and select the numerically highest semantic
  version. Ignore prerelease and other tag formats. If there are no eligible
  tags, use `v0.0.0` as the baseline and apply the selected bump; for example,
  the first patch release is `v0.0.1`. This is a repository-wide version
  sequence, not a Function App-only sequence.
- **Bump:** the operator's `patch`, `minor`, or `major` selection is
  authoritative. Commit markers such as `#major`, `#minor`, `#patch`, and
  `#none` no longer override it. This is an intentional change from the
  current tag action.
- **Tag and retry safety:** tag the exact validated and packaged SHA. Never
  move or overwrite an existing tag. The user chose to remove request
  validation: the workflow no longer blocks reruns or already-tagged commits,
  so these can create another version. Inspect the original run, tag, release,
  and artifact and recover manually after any failure instead of rerunning
  the release job. An existing tag can be used to create a release
  for a different commit, and the workflow no longer checks for a mismatch.
- **Release notes:** GitHub-generated notes are accepted even when formatting
  or categorization differs. The current Release Drafter template uses
  `What's Changed`, seven label-based categories, a `- title (#number) @author`
  entry format, and a no-changes message. GitHub-generated notes list merged
  PRs and contributors and link to a full changelog; `.github/release.yml`
  supports label-based categories and a catch-all, but is not the same
  templating system. Reproduce the current category names and labels where
  practical, including a catch-all for uncategorized PRs. GHA-15 must compare
  actual output and document differences before switching.

The existing release inventory includes both a draft and published release
named `v2.0.1`; manual recovery must distinguish drafts from published releases
and not assume a name is unique. The release
decisions above are the target contract, not evidence that the current
workflow already implements it.

## Phase 2 — Consolidate CI

<a id="gha-05"></a>

**GHA-05 — Reuse project validation.** Extract the duplicated
  restore/build/test sequence into `ci-application.yml`; call it for each of
  the included Articles CI matrix entries. Exclude the Isolated Functions unit
  and integration projects from Articles CI. Remove
  `articles-validation-checks.yml` after preserving the remaining callers and
  callers. Keep the existing Function App unit-test scope in both release
  workflows; do not silently add integration tests to release gates.

**Implemented:** Articles CI calls the shared workflow for its three included
projects; the Isolated Functions unit and integration projects are excluded
from that matrix. Both release workflows still call it only for the Function
App unit project; the old Articles-only reusable workflow has been removed.
The matrix job names have changed, so recheck required status checks before
rollout. Each matrix entry supplies its own .NET SDK version to the reusable
workflow.

<a id="gha-06"></a>

**GHA-06 — Run lint once per entry workflow.** Extract or share the
  existing Husky setup and lint command, so Articles CI does not repeat it for
  every test project. Retain lint as a required prerequisite for each release.

**Implemented:** `ci-lint.yml` runs Husky once per entry workflow; project
validation depends on lint in Articles CI and in both release workflows.
Callers supply the SDK version for the lint tools.

The release callers also supply the SDK version to the Function App packaging
workflow. Update the CI and publish versions together when upgrading
that app. These inputs select an SDK only; target frameworks, the integration
test Docker image, and the Azure Functions runtime must be upgraded separately
and kept compatible.

<a id="gha-07"></a>

**GHA-07 — Align build and test configuration.** Intentionally switch to
  testing the `Release` build, for example with `dotnet test -c Release
  --no-build` after the matching restore and build. Verify that every test
  project and its dependencies are built with matching properties; this is a
  behavior change from the current default `Debug` test.

**Implemented; verification pending:** all five projects built locally in
Release and the three non-Function App suites ran against those outputs. The
Function App unit project currently has no discoverable tests; the existing
release gate therefore does not exercise any unit tests. Integration test
execution remains unverified and is deferred while refactoring continues.
Testing Release rather than Debug is intentional.

<a id="gha-08"></a>

**GHA-08 — Preserve diagnostics and integration requirements.** Upload
  TRX results using `actions/upload-artifact`, including after test failures;
  use distinct names per project and define retention. Keep the Isolated
  Functions integration project out of Articles CI; preserve the reusable
  workflow's Docker check for callers that opt into Docker tests.

**Implemented; verification pending:** TRX uploads are configured after
successful or failed test steps, with a unique project name and run attempt,
and are retained for 14 days. If no TRX was produced, the upload reports a
warning rather than masking the original test failure. The Isolated Functions
integration project is intentionally excluded from Articles CI; its existing
Testcontainers fixture provisions SQL Server, Service Bus, Azurite, and the
Function App image. On 2026-12-06, local Podman exposed a Docker-compatible API
and successfully started the emulator containers and built the Function App
images. The integration run did not complete: the Function App readiness
checks had not finished after several minutes, and the run was stopped. This
does not establish the cause or verify a successful integration test. Verify
the suite separately before relying on it; it is not an Articles CI gate.
Cancelled jobs cannot be expected to upload.

The earlier Articles CI run
[`47469233182`](https://github.com/Cheranga/coding-delights/actions/runs/47469233182)
failed in the integration project's test step; the other four matrix jobs
succeeded. This predates the refactor and does not verify its artifact upload
or establish why integration failed. It does not verify the updated workflow's
failure-path artifact upload or hosted-runner behavior.

## Phase 3 — Build once and deploy

<a id="gha-09"></a>

**GHA-09 — Publish one package per eligible run.** Add a reusable
  packaging workflow that checks out the selected commit, runs `dotnet publish`,
  and uploads the resulting deployment package with GitHub's artifact action.
  Use a unique artifact name for the run and expose it as an output. Ensure the
  Function App files are at the package root and the package contains no
  unintended files or secrets.

**Implemented and verified:** NonProd Release run
[`47705177407`](https://github.com/Cheranga/coding-delights/actions/runs/47705177407)
published one run- and attempt-specific artifact. Its hosted ZIP contains
`host.json` and the hidden `.azurefunctions` directory, excludes
`local.settings.json`, and has a 30-day retention. The local-settings check is
not a general secret scan: do not place secrets in other published
configuration files.

<a id="gha-10"></a>

**GHA-10 — Record package provenance.** Record the artifact name, workflow
  run, and release version in the deployment summary. SHA and digest outputs
  and verification are not required.

**Implemented:** The deployment summary records
the artifact name, run ID, environment, and version. CI and packaging use the
triggering commit through checkout; Gold passes `github.sha` to the release
action. The workflow does not separately verify source or ZIP digests, or the
resulting tag. Retain the run details, release outputs, and artifact while
recovering. Retry and recovery are described in Phase 4.
On 2026-12-08, the owner reported that the updated dev deployment, including
the version and artifact summary, worked correctly.

<a id="gha-11"></a>

**GHA-11 — Consume the package in deployments.** Change the deployment
  workflow to download the named artifact from the **same workflow run** and
  deploy it without another `dotnet publish`. All Gold environments must use
  the exact same uploaded package. Preserve `skip_provisioning`, explicit
  secret forwarding, environment assignment, OIDC permissions, and Azure
  Functions deployment behavior.

**Implemented and verified:** NonProd Release run
[`47705177407`](https://github.com/Cheranga/coding-delights/actions/runs/47705177407)
downloaded the named artifact from the same run, passed ZIP digest and source
SHA checks under the earlier workflow, then deployed successfully to `dev`.
Gold's `dev`, `qa`, and `prod` jobs all pass the same artifact name to this
reusable deployment workflow. Gold run
[`47747197935`](https://github.com/Cheranga/coding-delights/actions/runs/47747197935)
successfully downloaded and verified the same artifact in all three
environments under the earlier workflow. The current workflow no longer
performs those checks. `skip_provisioning`, environment selection, OIDC and
explicit secrets remain in place. If the artifact expires, a deployment retry
cannot retrieve it; review recovery rather than substituting a different run.

<a id="gha-12"></a>

**GHA-12 — Keep orchestration explicit.** Wire NonProd validation →
  package → `dev`, with fork PRs skipping both package and deploy. Wire Gold
  validation → version/package → tag/release → `dev` → `qa` → `prod`; keep
  the GHA-03 dev approval and QA/prod gates on the actual deployment jobs.
  Failure or rejection must block dependent deployments.

**Implemented except for external protections:** NonProd skips package and
deployment for fork PRs; Gold packages before tagging and deploys sequentially.
The deployment jobs reference their environments. The `dev` reviewer gate
approved the successful PR run, and the owner confirmed that QA branch
blocking works. Existing shared-identity limitations in GHA-03 still apply.

<a id="gha-13"></a>

**GHA-13 — Avoid unsafe cross-run reuse.** Build once within each run,
  not across independent NonProd and Gold runs. Cross-run reuse requires
  explicit provenance, artifact selection, retention, and trust controls and
  is out of scope. The test-project build and application publish are distinct
  operations; do not assume one can replace the other without proving it.

**Implemented and verified:** NonProd Release run
[`47705177407`](https://github.com/Cheranga/coding-delights/actions/runs/47705177407)
uploaded a run- and attempt-specific package and downloaded it from that same
run for deployment; no cross-run artifact download is configured. A partial
rerun can reuse that run's earlier successful package output while it remains
available; a full rerun creates an attempt-specific artifact.

GHA-12 failure and rejection behavior verification is deferred. GHA-07 and
GHA-08 integration verification remains deferred; fork PR testing is out of
scope for this demo.

## Phase 4 — Simplify release creation

<a id="gha-14"></a>

**GHA-14 — Simplify release publishing.** Use a maintained release action
  with job-scoped `contents: write`. Pass the validated SHA for tag creation;
  do not rely on an implicit default branch. Define failure handling when a
  tag exists but release creation failed.

**Implemented and verified for a patch release:** `ncipollo/release-action`
v1.21.0 creates a release with GitHub-generated notes and updates disabled,
passing the run's `github.sha` for tag creation. GitHub uses an
existing tag if one is present, so the release may be created against the wrong
commit and deployment may continue; the release job does not verify the tag.
The deployment summary records the run, artifact, and version, but the release
job does not record a separate provenance summary. Gold run
[`47747197935`](https://github.com/Cheranga/coding-delights/actions/runs/47747197935)
published [v2.0.2](https://github.com/Cheranga/coding-delights/releases/tag/v2.0.2).

**Manual recovery:** release-job reruns are not blocked and can create a new
version for the same commit, including after a partial failure. Do not rerun
the release job without investigation. Inspect the original run, deployment
summary, release job outputs, remote tag, release (including drafts), and artifact
before making changes. No separate recovery warning is emitted.
An API failure can have an ambiguous outcome, so check the remote even when
release creation reports failure. A tag without a release requires an explicit
operator decision; do not delete or move it or create a new version as an
automatic retry. Manually completing a release does not provide the failed
job's output or resume its deployment chain. A new full run rebuilds a
different attempt-specific package; do not substitute it for the original
artifact. Recover deployment separately using the verified original package
and environment approvals, or decide on a new release after investigation.

<a id="gha-15"></a>

**GHA-15 — Evaluate native release notes.** Compare GitHub-generated
  notes and `.github/release.yml` label categories against
  `.github/release-drafter.yml`. Only replace Release Drafter after the
  compatibility decisions from GHA-04 are accepted; document any intentional
  changes to categories or output.

**Implemented and verified:** on 2026-12-06,
GitHub-generated notes for `v2.0.1` compared against the published Release
Drafter body listed the same two PRs, but used full PR URLs and `by @author`,
without the existing feature category, and added a full-changelog link.
`.github/release.yml` now supplies the seven former category labels and a
catch-all for uncategorized PRs. GitHub controls entry formatting and may group
or order entries differently; these changes were accepted in GHA-04. The
comparison used the live repository's prior configuration. The published
v2.0.2 release subsequently used `.github/release.yml`, categorizing PR #32
under New Features. The unused Release Drafter configuration has been removed.

<a id="gha-16"></a>

**GHA-16 — Implement tested version calculation.** If the GHA-04
  contract can be met, use a maintained versioning action and
  GitHub-supported tooling. Document the consequences of concurrent releases,
  duplicate tags, and partial failures.

**Implemented and verified for a hosted patch release:**
`mathieudutour/github-tag-action` v7 selects the highest strict stable
`vMAJOR.MINOR.PATCH` tag and applies the operator's bump, using `v0.0.0` when
none exists. The tag pattern excludes prereleases and other formats; the
action validates semantic versions and fetches all tag pages. `force_bump`
makes the operator's selection authoritative. The action runs in dry-run mode;
the release action creates the release and its tag if needed.
The action also compares commit histories; if GitHub cannot compare the selected
tag and commit, it fails rather than releasing. The workflow does not block
already-tagged commits, reruns, or non-`main` dispatches. Operators must select
`main`; other branches can produce preview-style versions. GitHub's Gold
Release concurrency group serializes this workflow, but cannot lock out external
tag writers; an existing tag may be reused without a SHA check. Such cases
require manual investigation. Gold run `47747197935` generated v2.0.2; other
bump types and edge cases have not been exercised in a hosted release.

## Phase 5 — Clarify Azure deployment and configuration

<a id="gha-17"></a>

**GHA-17 — Keep supported Azure integrations.** Retain
  `azure/login` and `Azure/functions-action` for OIDC and Function App
  deployment. Keep `azure/arm-deploy` unless an Azure CLI alternative
  demonstrably improves readability and preserves deployment semantics.
  GitHub does not provide equivalent native actions for every Azure operation.

  **Done:** The existing actions were retained; Gold run `47747197935`
  successfully used them to deploy to all three environments.

<a id="gha-18"></a>

**GHA-18 — Make deployment inputs clear.** Replace repeated hard-coded
  region and shared Service Bus values with documented reusable-workflow inputs
  or appropriate repository/environment variables. Keep environment and
  resource names easy to inspect. Use a collision-resistant run/deployment
  identifier within ARM and Bicep naming limits instead of minute-only
  timestamps, while preserving the separately displayed release version.

  **Implemented and verified for dev:** The reusable deployment workflow exposes optional `location`,
  `service_bus_resource_group`, `service_bus_namespace`, `service_bus_queue`,
  and `service_bus_authorization_rule` inputs. Their defaults preserve the
  existing Australia Southeast and shared Service Bus configuration; callers
  can override them using `with`. Existing environment and resource names
  remain visible in the calling workflows.

  The top-level ARM deployment name is the caller's `deployment_name` prefix
  followed by the GitHub run ID and run attempt, so reruns use a different
  name. The complete name must fit Azure's 64-character deployment-name limit
  and use alphanumerics, underscores, parentheses, hyphens, or periods. The
  release version remains in the deployment summary. The existing Bicep
  `version` parameter is used only in nested deployment names and now receives
  the run ID and attempt rather than the release version. Module names also
  include the environment. PR #33 run
  [`47757927379`](https://github.com/Cheranga/coding-delights/actions/runs/47757927379)
  successfully provisioned and deployed `dev` using the defaults. Custom input
  overrides and rerun naming have not been verified in a hosted deployment.
  Deployment concurrency remains subject to GHA-20 verification.

<a id="gha-19"></a>

**GHA-19 — Preserve Bicep contracts.** Compile the templates and compare
  Azure what-if results before changing parameters or module wiring. Preserve
  resource names, subscription and resource-group scopes, storage RBAC, runtime
  identity, Key Vault references, and shared Service Bus access. Hosting-plan
  changes, removing connection strings, and changing Key Vault authorization
  are separate initiatives, not part of this refactor.

  **In progress:** The existing template compiled with Bicep CLI 0.41.2.
  Subscription-scope what-if previews compared the previous `v2.0.2`
  parameter and deployment names with run `47747197935`, attempt `1`, in
  each environment. Their returned resource change payloads were identical
  within each environment. Both previews reported nine modifications and an
  unsupported Key Vault access-policy operation in each environment, so
  what-if cannot establish that every operation is unchanged. PR #33 run
  `47757927379` successfully provisioned and deployed `dev` using the updated
  parameters. On 2026-12-08, the owner reported that the updated dev
  deployment worked and accepted proceeding without further what-if review.
  The owner subsequently reported that Gold deployments to dev, QA, and
  production worked correctly. The unsupported Key Vault operation remains
  unverified.
  The reported modifications involve Key Vault access policies, storage
  service properties, role assignment principals, Function App configuration,
  and app settings. Full preview JSON is retained locally in the session's
  `files` directory as `phase5-<environment>-baseline.json` and
  `phase5-<environment>-proposed.json`; treat it as potentially sensitive.
  No Azure deployment was performed during this comparison.

<a id="gha-20"></a>

**GHA-20 — Plan deployment concurrency.** Coordinate deployments to the
  same Azure environment across both release workflows without cancelling
  in-progress provisioning. GitHub's default queue retains only one pending
  job or workflow run per concurrency group, replacing an older pending item
  when a newer one arrives.

  **Implemented; hosted overlap verification pending:** Both release workflows
  use the same environment-specific concurrency group in the reusable deployment
  job. The NonProd and Gold workflows also have their own concurrency groups.
  `queue: max` was removed by request; running deployments are not automatically
  cancelled, but a newer pending deployment or run can cancel and replace an
  older pending one. A cancelled Gold deployment stops promotion to downstream
  environments, but its GitHub release may already exist; inspect the release
  and deployed versions before retrying.

  This policy does not guarantee that every queued deployment runs or that the
  newest source is deployed last. Manual cancellation can still interrupt a
  deployment. Overlapping deployments have not been verified on GitHub.

## Phase 6 — Verify and roll out

<a id="gha-21"></a>

**GHA-21 — Validate locally.** Run actionlint against affected workflows,
  Bicep compilation, the affected .NET tests, and version-script tests. Cover
  each bump type, initial and existing tags, marker behavior, duplicate tags,
  and retries. Compare native release notes with representative current output.
<a id="gha-22"></a>

**GHA-22 — Verify NonProd scenarios.** Check a trusted same-repository PR,
  push to `main`, and manual run. Fork PR testing is out of scope for this
  demo. Confirm eligible runs deploy only to `dev`, failed CI blocks packaging
  and deployment, and overlapping runs follow GHA-20's policy.

**Partially verified:** On 2026-12-08, the owner reported a successful dev
deployment and confirmed the expected version and artifact summary. The
specific trigger, failure-blocking, and overlap scenarios were not confirmed.

<a id="gha-23"></a>

**GHA-23 — Verify a controlled Gold Release.** Confirm the same run's package
  is used for all deployments. Verify one publish, one tag/release, sequential
  deployments, QA/prod approvals, and blocked downstream jobs on failure or
  rejection. SHA provenance and digest verification are not required. The
  owner accepted proceeding without further what-if review; its unsupported
  Key Vault operation remains a known limitation.

**Partially verified:** Gold run
[`47747197935`](https://github.com/Cheranga/coding-delights/actions/runs/47747197935)
published v2.0.2 and deployed successfully to `dev`, `qa`, and `prod` after
approvals. Its tag points to the run's source SHA, and all three deployments
downloaded and verified the same artifact. Failure/rejection blocking and
pre-deployment Azure what-if inspection were not verified in this run.
On 2026-12-08, the owner reported that a subsequent Gold release worked
correctly in dev, QA, and production. Failure and rejection blocking remain
unverified.
<a id="gha-24"></a>

**GHA-24 — Update documentation and protection rules.** Explain workflow
  entry points, inputs, artifact retention, versioning, retry/recovery, and
  approval steps. Update any branch-protection required check names affected
  by the refactor; remove obsolete configuration only after successful
  cutover. Keep rollback steps for workflows and avoid deleting existing tags,
  releases, or Azure resources as a routine retry.

## Closeout and operating guidance

- **Run NonProd:** Use a trusted same-repository PR targeting `main`, a push to
  `main`, or manual dispatch. The workflow builds a package and deploys to
  `dev` after its environment gate. Fork PRs run CI without packaging or
  deployment.
- **Run Gold:** Manually dispatch Gold Release on `main` with `patch`, `minor`,
  or `major`. It creates a GitHub release before deploying the same run's
  package to dev, QA, and production in sequence. Approve the environment
  gates as required. A failed deployment can leave the release published.
- **Package and inputs:** The package artifact is retained for 30 days;
  test-result artifacts are retained for 14 days. The reusable deployment
  requires the artifact name, version, environment, app and deployment names,
  Function App name, and Bicep template path. Location and shared Service Bus
  values have defaults; provisioning can be skipped explicitly.
- **Recovery and rollback:** Before retrying a failed release, inspect the
  original run, release, tag, artifact, and deployed environments. Rerunning
  the release job can create another version. Recover deliberately using the
  original artifact while it exists, or plan a new release; do not routinely
  delete or move tags, releases, or Azure resources. For a workflow rollback,
  restore a previously working workflow revision in a new change and review
  its effects before running it.
- **Accepted and deferred:** The Function App unit-test project has no
  discoverable tests; integration execution is unverified. Failure/rejection,
  overlapping deployments, remaining NonProd triggers, and release version
  edge cases were not fully exercised. The earlier what-if preview could not
  assess a Key Vault access-policy operation; the owner accepted proceeding
  without further review. Reviewer eligibility and the desired self-review
  policy have not been reconfirmed. The earlier branch-protection snapshot
  should be rechecked when protection settings or required check names change.
- **Concurrency and trust:** A newer pending run or deployment can replace an
  older pending one. Dev, QA, and production share an Azure identity, so an
  environment approval is not an Azure permissions boundary. Review code and
  workflow changes before approving a deployment.

## References

- [GitHub reusable workflow configuration](https://docs.github.com/en/actions/reference/workflows-and-actions/reusing-workflow-configurations)
- [GitHub automatically generated release notes](https://docs.github.com/en/repositories/releasing-projects-on-github/automatically-generated-release-notes)
- [GitHub CLI release creation](https://cli.github.com/manual/gh_release_create)
- [Azure Functions deployment action](https://github.com/Azure/functions-action)
