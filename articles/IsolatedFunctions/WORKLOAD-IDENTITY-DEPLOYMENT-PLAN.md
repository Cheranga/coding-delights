# Workload Identity Federation Deployment Plan

## Goal and deployment flow

Replace the GitHub Actions service-principal client secret with GitHub OpenID
Connect (OIDC) and Azure workload identity federation. Use one Azure identity
for all environments, with a separate federated trust for each environment.

- **NonProd Release:** pull requests, pushes to `main`, and manual runs deploy
  to `dev` only, after CI succeeds.
- **Gold Release:** a manual release deploys sequentially to `dev`, `qa`, and
  `prod`; `qa` and `prod` require approval.

Mark each task complete by changing `[ ]` to `[x]`.

## Prerequisites

The commands below are for **PowerShell**. Run them locally from the repository
root, in the same PowerShell session, unless a task says otherwise. They change
live Azure and GitHub settings; review the subscription and scopes before
running them. A failed command must be fixed before continuing. Azure CLI,
GitHub CLI, and permission to administer the repository and Azure identity,
resources, and role assignments are required.

Sign in to GitHub. Azure sign-in and subscription selection are included in
WIF-01:

```powershell
gh auth login
gh auth status
```

Replace placeholders, including angle brackets, with your own values. The
examples assume Azure public cloud and a single subscription for the deployment
and shared Service Bus resources. If you open a new PowerShell session, restore
the variables from WIF-01 rather than creating another identity.

## 1. Prepare the Azure identity

- [x] **WIF-01 — Choose one deployment identity.** Create an Entra application
  and service principal, or a user-assigned managed identity. Record its client
  ID, tenant ID, and the target Azure subscription ID.

  **PowerShell: create an Entra application and service principal without a
  password.** Review the selected subscription before creating the identity.
  Run these commands in the same PowerShell session as the later tasks:

  ```powershell
  az login
  az account list --output table
  az account set --subscription '<subscription-id>'
  if ($LASTEXITCODE -ne 0) { throw 'Subscription selection failed.' }
  az account show --query '{subscriptionId:id, tenantId:tenantId, name:name}' --output table

  $repo = 'Cheranga/coding-delights'
  $subscriptionId = az account show --query id --output tsv
  $tenantId = az account show --query tenantId --output tsv
  $clientId = az ad app create --display-name 'github-coding-delights-deploy' --query appId --output tsv
  if ($LASTEXITCODE -ne 0 -or -not $clientId) { throw 'App registration creation failed.' }
  az ad sp create --id $clientId --output none
  if ($LASTEXITCODE -ne 0) { throw 'Service principal creation failed; do not create another app on retry.' }
  $principalId = az ad sp show --id $clientId --query id --output tsv
  if ($LASTEXITCODE -ne 0 -or -not $principalId) { throw 'Service principal lookup failed.' }
  @{ Repository = $repo; SubscriptionId = $subscriptionId; TenantId = $tenantId;
     ClientId = $clientId; PrincipalObjectId = $principalId } | Format-List
  ```

  Save the identifiers for the remaining tasks. If reusing an existing app,
  do not run `az ad app create`; restore its identifiers as shown below.

  If service principal creation or lookup fails because of propagation delay,
  retry the relevant command with the same `$clientId`. For a new session,
  restore the identifiers as follows:

  ```powershell
  $repo = 'Cheranga/coding-delights'
  $subscriptionId = '<subscription-id>'
  $tenantId = '<tenant-id>'
  $clientId = '<application-client-id>'
  $principalId = '<service-principal-object-id>'
  az account set --subscription $subscriptionId
  ```

- [x] **WIF-02 — Configure three federated credentials on that identity.**
  Use the GitHub OIDC issuer `https://token.actions.githubusercontent.com`,
  audience `api://AzureADTokenExchange`, and one subject for each GitHub
  environment. For the standard name-based subject format, use:
  - `repo:Cheranga/coding-delights:environment:dev`
  - `repo:Cheranga/coding-delights:environment:qa`
  - `repo:Cheranga/coding-delights:environment:prod`

  Confirm the repository's actual subject format first; immutable or customized
  GitHub OIDC subjects require corresponding values instead.

  1. Inspect the repository's OIDC subject template:

     ```powershell
     gh api "repos/$repo/actions/oidc/customization/sub"
     ```

     This requires repository administration access. If the repository inherits
     an organization template, check that template too; the repository response
     alone may not describe the effective inherited settings. Check the
     [GitHub OIDC reference](https://docs.github.com/en/actions/reference/security/oidc)
     for immutable-subject defaults and any customized claims before using these
     example subjects. The GitHub environment name is part
     of the subject when the job uses an environment. If the repository uses an
     immutable or customized subject, replace **each** subject below with the
     exact expected value; do not expose or log the raw OIDC token.
  2. Run the following to create the three credentials. The temporary JSON file
     contains identifiers, not a password. The loop stops if creation fails;
     on retry, inspect the list first and create only missing credentials.

  ```powershell
  $subjects = @{
      dev  = 'repo:Cheranga/coding-delights:environment:dev'
      qa   = 'repo:Cheranga/coding-delights:environment:qa'
      prod = 'repo:Cheranga/coding-delights:environment:prod'
  }
  $credentialFile = Join-Path ([System.IO.Path]::GetTempPath()) 'coding-delights-federated-credential.json'
  if (Test-Path -LiteralPath $credentialFile) { throw "File already exists: $credentialFile" }
  try {
      foreach ($envName in @('dev', 'qa', 'prod')) {
          $credential = @{
              name = "github-$envName"
              issuer = 'https://token.actions.githubusercontent.com'
              subject = $subjects[$envName]
              audiences = @('api://AzureADTokenExchange')
          } | ConvertTo-Json
          [System.IO.File]::WriteAllText($credentialFile, $credential, [System.Text.UTF8Encoding]::new($false))
          az ad app federated-credential create --id $clientId --parameters $credentialFile --output none
          if ($LASTEXITCODE -ne 0) { throw "Could not create credential for $envName." }
      }
  }
  finally {
      if (Test-Path -LiteralPath $credentialFile) { Remove-Item -LiteralPath $credentialFile }
  }
  az ad app federated-credential list --id $clientId --output table
  ```

  Check that all three credentials have the intended issuer, audience, and
  subject. The portal alternative is **Microsoft Entra ID → App registrations →
  your app → Certificates & secrets → Federated credentials → Add credential**;
  select GitHub Actions deploying Azure resources and create one environment
  credential per environment.

- [x] **WIF-03 — Grant and review deployment permissions.** The current
  subscription-scoped Bicep deployment creates resource groups and resources,
  writes storage role assignments, manages Key Vault policies and secrets, and
  reads storage keys and the shared Service Bus queue authorization rule's
  keys. Assign the required permissions at appropriate scopes, including the
  shared Service Bus resource group. Contributor does not include permission to
  write role assignments. Use the narrowest workable roles and scopes, and
  document any broader demo-only permissions for later removal.

  **Demo-only option:** the following grants `Contributor` on the entire
  subscription and `Role Based Access Control Administrator` on each target
  resource group. This is broad: the shared identity can modify unrelated
  subscription resources and grant access within those groups. It is not a
  least-privilege production design. Confirm the subscription is dedicated or
  otherwise acceptable before proceeding; involve the Azure administrator if it
  isn't. The caller needs permission to create role assignments. Precreating the
  three resource groups permits role-assignment authority to be scoped to each
  group, rather than the subscription.

  ```powershell
  $subscriptionScope = "/subscriptions/$subscriptionId"
  $resourceGroups = @('cchat-rg-funky-opf-dev', 'cchat-rg-funky-opf-qa', 'cchat-rg-funky-opf-prod')
  az group show --name 'cchat-rg-shared-infra' --output table
  if ($LASTEXITCODE -ne 0) { throw 'Shared Service Bus resource group was not found in this subscription.' }
  foreach ($resourceGroup in $resourceGroups) {
      az group create --name $resourceGroup --location 'australiasoutheast' --output none
      if ($LASTEXITCODE -ne 0) { throw "Could not create or verify $resourceGroup." }
  }
  az role assignment create --assignee-object-id $principalId --assignee-principal-type ServicePrincipal `
      --role 'Contributor' --scope $subscriptionScope --output table
  if ($LASTEXITCODE -ne 0) { throw 'Subscription Contributor assignment failed.' }
  foreach ($resourceGroup in $resourceGroups) {
      $scope = "$subscriptionScope/resourceGroups/$resourceGroup"
      az role assignment create --assignee-object-id $principalId --assignee-principal-type ServicePrincipal `
          --role 'Role Based Access Control Administrator' --scope $scope --output table
      if ($LASTEXITCODE -ne 0) { throw "Role assignment administration failed for $resourceGroup." }
  }
  az role assignment list --assignee-object-id $principalId --all --output table
  ```

  The subscription Contributor assignment also covers the existing shared
  Service Bus queue authorization rule used by the template. Verify that
  `cchat-sbns-shared`, queue `temp-orders`, and authorization rule `ReadWrite`
  exist in `cchat-rg-shared-infra`; these are inputs hard-coded in the workflow.
  Role assignments can take time to propagate. Review the resulting permissions
  and any policy restrictions before the first deployment; an authorization
  failure should be diagnosed, not automatically fixed by granting Owner.

  Check the Service Bus rule without displaying its keys:

  ```powershell
  az servicebus queue authorization-rule show --resource-group 'cchat-rg-shared-infra' `
      --namespace-name 'cchat-sbns-shared' --queue-name 'temp-orders' `
      --name 'ReadWrite' --query '{name:name, rights:rights}' --output json
  ```

- [x] **WIF-04 — Keep runtime identity separate.** Retain the Function App's
  existing system-assigned identity and its storage role assignments; these
  serve the application at runtime, not GitHub deployment authentication.

  **This is a review step; no Azure configuration change is needed.** There are
  two different identities:

  - The **deployment identity** is the Entra app from WIF-01. GitHub Actions
    uses it to deploy Azure resources.
  - The **runtime identity** is the Function App's system-assigned identity.
    The running app uses it to access storage.

  Leave the runtime identity and its Bicep role assignments unchanged. Review
  `.github/bicep-order-processor-func-app/functionapp/template.bicep` and
  `rbac/template.bicep`: the former creates the app's system-assigned identity,
  and the latter grants that identity storage roles. Do not replace its principal
  ID with `$principalId`, which is the GitHub deployment identity.

  If the `dev` app already exists, you can optionally inspect its runtime
  identity and assignments with the commands below; repeat for `qa` and `prod`
  after those apps exist. If the app does not exist yet, skip these commands;
  the Bicep deployment creates its identity.

  ```powershell
  az functionapp identity show --resource-group 'cchat-rg-funky-opf-dev' `
      --name 'cchat-fn-funky-opf-dev' --output json
  $runtimePrincipalId = az functionapp identity show --resource-group 'cchat-rg-funky-opf-dev' `
      --name 'cchat-fn-funky-opf-dev' --query principalId --output tsv
  if ($LASTEXITCODE -ne 0 -or -not $runtimePrincipalId) { throw 'Runtime identity not found; app may not exist yet.' }
  az role assignment list --assignee-object-id $runtimePrincipalId --all --output table
  ```

  Mark WIF-04 complete once you have confirmed that this migration will leave
  the runtime identity unchanged.

## 2. Configure GitHub environments and secrets

- [x] **WIF-05 — Create or verify environments.** In repository settings,
  configure environments named exactly `dev`, `qa`, and `prod`.

  List existing environments first:

  ```powershell
  gh api --paginate "repos/$repo/environments"
  ```

  For each **missing** environment, create it using the corresponding command:

  ```powershell
  gh api --method PUT "repos/$repo/environments/dev"
  gh api --method PUT "repos/$repo/environments/qa"
  gh api --method PUT "repos/$repo/environments/prod"
  gh api --paginate "repos/$repo/environments"
  ```

  Do not run the PUT commands against existing environments without reviewing
  their settings: PUT also updates environment configuration. Alternatively, use
  **Settings → Environments → New environment**. Check spelling and casing.

- [x] **WIF-06 — Protect QA and production.** Configure required reviewers and
  restrict deployment branches and tags for `qa` and `prod` to the intended
  trusted release refs. Confirm the repository's GitHub plan supports the
  desired protection rules.

  **Follow-up:** A read-only check on 2026-12-06 found required reviewers on
  both environments, but `qa` had no deployment branch policy. Configure and
  verify the intended QA branch restriction before releasing.

  For each of `qa` and `prod`, open **Settings → Environments → environment**:

  1. Enable **Required reviewers**, select eligible reviewers, and save. Enable
     prevent self-review if available and desired. GitHub requires only one of
     the configured reviewers to approve each job.
  2. Under **Deployment branches and tags**, select a restriction and allow
     `main` for the intended manual Gold Release. Restrict who can push to `main`.
     If you later run releases from tags or other branches, allow those refs
     explicitly and review their trust protections.
  3. Check GitHub plan, repository visibility, and organization policy: review
     gates may not be available in every configuration. If required gates cannot
     be enforced, do not treat this plan as protecting QA or production.

  The Gold Release is triggered by `workflow_dispatch`, so the deployment
  environment evaluates the **selected workflow ref**, not the tag generated by
  the release job. Select `main` when running the release. PR runs use pull request
  refs; do not apply a `main`-only rule to `dev` if trusted PRs must deploy there.

  **CLI alternative:** First inspect the existing configuration and choose an
  eligible reviewer with at least read access. Do not copy the PUT example
  blindly over an existing configuration: it sets the reviewer list, disables
  self-review prevention, sets the wait timer to zero, and changes the branch
  policy. Preserve any other desired settings and reviewer entries in the JSON.

  ```powershell
  $reviewerLogin = '<eligible-reviewer-github-login>'
  gh api "users/$reviewerLogin" --jq '.id'
  gh api "repos/$repo/environments/qa"
  gh api "repos/$repo/environments/prod"
  gh api "repos/$repo/environments/qa/deployment-branch-policies"
  gh api "repos/$repo/environments/prod/deployment-branch-policies"
  ```

  Set `$reviewerId` to the numeric ID returned above. The following configures
  one reviewer and a custom branch policy for `qa` and `prod`. Use a different
  reviewer or set `prevent_self_review` to `$true` only if someone other than
  the release initiator can approve. This can temporarily block deployments
  until the `main` policy is added. Do not run during an active release.

  ```powershell
  $reviewerId = <numeric-reviewer-id>
  $gate = @{
      wait_timer = 0
      prevent_self_review = $false
      reviewers = @(@{ type = 'User'; id = $reviewerId })
      deployment_branch_policy = @{ protected_branches = $false; custom_branch_policies = $true }
  } | ConvertTo-Json -Depth 5 -Compress
  foreach ($envName in @('qa', 'prod')) {
      $gate | gh api --method PUT "repos/$repo/environments/$envName" --input -
      if ($LASTEXITCODE -ne 0) { throw "Could not configure $envName; inspect the current settings before retrying." }
      gh api --method POST "repos/$repo/environments/$envName/deployment-branch-policies" `
          -f name=main -f type=branch
      if ($LASTEXITCODE -ne 0) { throw "Could not add main to $envName; inspect existing policies." }
  }
  foreach ($envName in @('qa', 'prod')) {
      gh api "repos/$repo/environments/$envName"
      gh api "repos/$repo/environments/$envName/deployment-branch-policies"
  }
  ```

  Review the returned reviewer, branch policies, and **all** existing allowed
  patterns; adding `main` does not remove other policies. Remove or update
  unwanted patterns only after reviewing their IDs and impact. Ensure `main` is
  itself protected:

  ```powershell
  gh api "repos/$repo/branches/main/protection"
  gh api "repos/$repo/rulesets"
  ```

  The branch-protection endpoint can return 404 if no classic protection is
  configured or permissions are insufficient; check rulesets and repository
  settings before drawing a conclusion.

- [x] **WIF-07 — Add identity configuration.** Add repository Actions secrets
  named `AZURE_CLIENT_ID`, `AZURE_TENANT_ID`, and `AZURE_SUBSCRIPTION_ID` using
  the values from WIF-01. These identifiers are configuration values, not a
  client secret. Keep the existing `AZURE_CREDENTIALS` secret until cutover is
  verified.

  Using the WIF-01 variables, set the three repository secrets:

  ```powershell
  gh secret set AZURE_CLIENT_ID --repo $repo --body $clientId
  gh secret set AZURE_TENANT_ID --repo $repo --body $tenantId
  gh secret set AZURE_SUBSCRIPTION_ID --repo $repo --body $subscriptionId
  gh secret list --repo $repo
  ```

  Alternatively, open **Settings → Secrets and variables → Actions → New
  repository secret** and add each value. The list shows secret names, not values.
  These IDs are not credentials by themselves; the federated trust and Azure
  permissions control access. Do not remove the old secrets yet.

- [ ] **WIF-08 — Review the shared-identity risk.** A token obtained through
  `dev` can exercise the same identity's Azure permissions for `qa` and `prod`;
  GitHub approval gates do not create an Azure authorization boundary. Permit
  deployment only from trusted PR code and authors. Use separate Azure
  identities if environment isolation is required.

  Review the repository's writers, PR authors, workflow-edit permissions, branch
  protections, and who can approve environment jobs. Treat anyone able to run or
  alter a `dev` deployment as potentially able to use this identity's full Azure
  permissions, including QA and production. Restrict deployment to trusted code
  and authors; do not rely on a fork check or QA/production approval alone to
  protect Azure. For isolation, use separate identities and scopes instead.

  Use these read-only commands to inform the review; availability depends on
  repository permissions and GitHub plan:

  ```powershell
  gh api --paginate "repos/$repo/collaborators"
  gh api "repos/$repo/branches/main/protection"
  gh api --paginate "repos/$repo/rulesets"
  gh api "repos/$repo/actions/permissions"
  gh api --paginate "repos/$repo/environments"
  ```

  Interpret results alongside organization-level policies and the actual
  workflow code; no CLI query alone establishes that PR code is trustworthy.

## 3. Update the reusable deployment workflow

- [x] **WIF-09 — Replace the login inputs.** In
  `.github/workflows/deploy-function-app.yml`, declare the three new secrets in
  `workflow_call` and change `azure/login@v2` from `creds` to `client-id`,
  `tenant-id`, and `subscription-id`.

  Open the file using a terminal editor, for example:

  ```powershell
  vim .github\workflows\deploy-function-app.yml
  ```

  Install or use a different local editor if `vim` is not available. The YAML
  edits require review; the command opens the file and does not apply them.
  Edit `.github/workflows/deploy-function-app.yml`. Replace the existing
  `workflow_call.secrets` declarations with:

  ```yaml
      secrets:
        AZURE_CLIENT_ID:
          required: true
        AZURE_TENANT_ID:
          required: true
        AZURE_SUBSCRIPTION_ID:
          required: true
  ```

  Replace the `Login to Azure` step's `with` block:

  ```yaml
          with:
            client-id: ${{ secrets.AZURE_CLIENT_ID }}
            tenant-id: ${{ secrets.AZURE_TENANT_ID }}
            subscription-id: ${{ secrets.AZURE_SUBSCRIPTION_ID }}
  ```

  Keep `uses: azure/login@v2`; remove `creds`. The existing Function App action
  uses the Azure login session.

- [x] **WIF-10 — Use a consistent subscription.** Pass
  `AZURE_SUBSCRIPTION_ID` to the ARM deployment step as well, and remove the
  old `SUBSCRIPTION_ID` and `AZURE_CREDENTIALS` declarations and references.

  Open the same file if it is not already open:

  ```powershell
  vim .github\workflows\deploy-function-app.yml
  ```

  In the same reusable workflow, change the ARM deployment input to:

  ```yaml
            subscriptionId: ${{ secrets.AZURE_SUBSCRIPTION_ID }}
  ```

  Remove references to the old `SUBSCRIPTION_ID` and `AZURE_CREDENTIALS` secrets
  from this workflow. Do not remove the old GitHub secrets until WIF-18.

- [x] **WIF-11 — Permit token issuance.** Give the reusable deployment job
  `id-token: write` and the minimum other permissions it needs, including
  `contents: read` for checkout. Keep its environment set from the existing
  `environment` input.

  Open the same file if it is not already open:

  ```powershell
  vim .github\workflows\deploy-function-app.yml
  ```

  Add permissions to the `deploy` job in the reusable workflow, leaving its
  existing `environment: name: ${{ inputs.environment }}` intact:

  ```yaml
      permissions:
        contents: read
        id-token: write
  ```

  `id-token: write` allows requesting an OIDC token; Azure RBAC determines what
  the resulting Azure identity can do.

## 4. Update the release workflows

- [x] **WIF-12 — Pass OIDC configuration and permissions.** In both
  `.github/workflows/cd-pr-release.yml` and
  `.github/workflows/cd-release.yml`, pass the three new secrets to each
  deployment call. Grant those caller jobs `id-token: write` and the minimum
  other permissions they need. The called workflow cannot elevate permissions
  beyond those granted by its caller.

  Open both files in a terminal editor:

  ```powershell
  vim .github\workflows\cd-pr-release.yml .github\workflows\cd-release.yml
  ```

  In both caller workflows, replace the `secrets` mapping on **every** deployment
  job with:

  ```yaml
      secrets:
        AZURE_CLIENT_ID: ${{ secrets.AZURE_CLIENT_ID }}
        AZURE_TENANT_ID: ${{ secrets.AZURE_TENANT_ID }}
        AZURE_SUBSCRIPTION_ID: ${{ secrets.AZURE_SUBSCRIPTION_ID }}
  ```

  Add the following job-level permissions to every deployment call. Preserve
  `deployments: write` on the existing NonProd deployment call:

  ```yaml
      permissions:
        contents: read
        id-token: write
  ```

  The CI and release jobs have their own permissions; do not remove their
  required access. Set `id-token: write` on the caller as well as the reusable
  job because the called workflow cannot increase caller permissions.

- [x] **WIF-13 — Limit NonProd Release to dev.** Replace its `dev`/`qa` matrix
  with a single `dev` deployment. Preserve the existing CI dependency and
  triggers, but skip deployment for fork PRs; their CI should still run.
  Ensure same-repository PR deployments are limited to trusted code and
  authors as agreed in WIF-08.

  ```powershell
  vim .github\workflows\cd-pr-release.yml
  ```

  In `.github/workflows/cd-pr-release.yml`, change `deploy_to_non_prod` to a
  single `dev` deployment:

  1. Remove its `strategy.matrix`, change its display name to `Deploy to dev`,
     and replace `matrix.env` with `dev` in `environment`, `deployment_name`,
     and `function_app_name`.
  2. Keep `needs: [release, ci]` and the existing triggers and release version.
  3. Add the following job-level condition so fork PRs skip deployment while
     non-PR events and same-repository PRs retain the existing deployment flow:

     ```yaml
      if: github.event_name != 'pull_request' || github.event.pull_request.head.repo.full_name == github.repository
     ```

  4. Apply WIF-12's OIDC secret mapping and permissions. Review all code and
     authors permitted to trigger same-repository PR deployments: the condition
     only distinguishes forks and **does not authenticate an author or make PR
     code trusted**. Fork CI may still depend on repository-specific package
     access; investigate failures separately without exposing deployment access.

- [x] **WIF-14 — Sequence Gold Release environments.** Replace the parallel
  `dev`/`qa` matrix with separate deployment calls: `dev` after the release,
  `qa` after successful `dev`, and `prod` after successful `qa`. Pass the same
  release version through each call. The `qa` and `prod` environments must
  enforce their respective approval gates.

  The workflow sequence is configured; verify the approval gates and actual
  deployments in WIF-17. See the QA branch-policy follow-up in WIF-06.

  ```powershell
  vim .github\workflows\cd-release.yml
  ```

  In `.github/workflows/cd-release.yml`:

  1. Replace `deploy_to_non_prod` with two reusable-workflow jobs,
     `deploy_to_dev` and `deploy_to_qa`. Copy the existing deployment inputs,
     replacing `matrix.env` with the respective literal environment and resource
     names. Remove the matrix. Set `deploy_to_dev` to need `release` and `ci`;
     set `deploy_to_qa` to need `release` and `deploy_to_dev`.
  2. Change `deploy_to_prod` to need `release` and `deploy_to_qa`. Keep
     `version_number: ${{ needs.release.outputs.VersionNumber }}` on **each**
     deployment job; each job must directly include `release` in `needs` to
     access its output.
  3. Apply WIF-12 to all three calls. Keep the environment assignment inside
     the reusable workflow, so each actual deployment job enters the appropriate
     GitHub environment and its gate.

## 5. Verify and cut over

- [ ] **WIF-15 — Validate workflows.** Check YAML and reusable-workflow
  configuration, including secret names, permissions, environment names,
  trigger conditions, and job dependencies.

  From the repository root, review the edits and search for obsolete references:

  ```powershell
  git diff --check
  git diff -- .github\workflows\deploy-function-app.yml .github\workflows\cd-pr-release.yml .github\workflows\cd-release.yml `
  rg -n 'AZURE_CREDENTIALS|secrets\.SUBSCRIPTION_ID|matrix\.env|id-token|AZURE_SUBSCRIPTION_ID' .github\workflows
  ```

  Verify that each deployment caller grants `id-token: write`, passes all three
  secrets, and has the right dependencies and literal environment. `matrix.env`
  should no longer occur in the two release workflows. Run an Actions-aware YAML
  validator such as [actionlint](https://github.com/rhysd/actionlint), if
  installed, against all three changed workflows:

  ```powershell
  actionlint .github\workflows\deploy-function-app.yml .github\workflows\cd-pr-release.yml .github\workflows\cd-release.yml
  ```

  Review and commit the workflow changes, then open a trusted same-repository PR.
  Do not merge until the PR behavior in WIF-16 has been checked.

  Example commands, after reviewing changes and ensuring the current branch is
  the trusted feature branch:

  ```powershell
  git status --short --branch
  git add -- .github\workflows\deploy-function-app.yml .github\workflows\cd-pr-release.yml .github\workflows\cd-release.yml
  git diff --cached --check
  git diff --cached
  git commit -m 'ci: migrating Azure deployments to workload identity federation' `
      -m 'Switch deployment authentication to OIDC and sequence environment deployments.' `
      -m 'Co-authored-by: Copilot <223556219+Copilot@users.noreply.github.com>'
  git push -u origin HEAD
  gh pr create --repo $repo --base main --head '<your-feature-branch>' `
      --title 'Migrate Azure deployment to workload identity federation' `
      --body 'Configure OIDC deployments and environment gates.'
  ```

  The `git push` and `gh pr create` commands publish the changes and trigger
  workflows. If the plan is also to be committed, review and add it explicitly;
  the commands above stage only the workflow files.

- [ ] **WIF-16 — Verify PR behavior.** Run a trusted PR and confirm CI and the
  OIDC deployment to `dev` succeed, with no `qa` or `prod` deployment. Confirm
  a fork PR runs CI but does not deploy. Check that failed CI blocks deployment.

  1. Open a PR targeting `main` from a trusted same-repository branch. In
     **Actions → NonProd Release**, open the run and confirm CI succeeds, the
     deployment enters `dev`, Azure login and provisioning succeed, and the
     Function App deployment succeeds. Confirm no QA or production job runs.
  2. From a fork, open or update a test PR and confirm the deployment job is
     skipped while the CI job runs. If GitHub requires first-time contributor
     approval, approve only after reviewing the code. Do not enable secrets or
     write-token access to fork PRs just to make this test pass.
  3. On a disposable trusted branch, make CI fail and confirm the dependent
     deployment is skipped; restore the test change afterward. Check the
     Actions job summaries and Azure Function App for the expected result.

  CLI commands for locating and inspecting each test run:

  ```powershell
  gh pr checks '<pr-number>' --repo $repo
  gh run list --repo $repo --workflow cd-pr-release.yml --event pull_request --limit 20
  gh run view '<run-id>' --repo $repo --verbose
  gh run view '<run-id>' --repo $repo --log-failed
  az functionapp show --resource-group 'cchat-rg-funky-opf-dev' `
      --name 'cchat-fn-funky-opf-dev' --query '{name:name, state:state, host:defaultHostName}' --output table
  ```

  Select the run ID for the specific PR and commit; a successful app `state`
  alone does not prove that the correct version was deployed. Opening a fork PR
  and intentionally failing CI require a test branch and reviewed test change;
  the commands above inspect rather than create those changes.

- [ ] **WIF-17 — Verify the gold release.** Run a release from an allowed ref.
  Confirm `dev` succeeds, `qa` waits for approval, and `prod` waits for
  successful `qa` and its own approval. Confirm the same version reaches all
  three environments and both Bicep provisioning and Function App publishing
  succeed.

  After merging the reviewed changes, open **Actions → Gold Release → Run
  workflow**, select `main`, and choose the intended release type. This creates
  an actual tag and release as well as deploying; check that this is acceptable
  before running it.

  1. Confirm `dev` succeeds before `qa` starts.
  2. Confirm `qa` is waiting, approve it with an eligible reviewer, and verify
     provisioning and deployment succeed.
  3. Confirm `prod` starts only after `qa` succeeds, waits for its own approval,
     and then deploys successfully. Confirm the same release version is used
     across all three jobs.
  4. Inspect the Azure resources and Function App health. If the run fails, use
     its failed step and Azure authorization error to identify the missing
     permission or configuration. Do not remove resources or grant broader
     permissions without reviewing the impact.

  CLI alternative to dispatch and inspect the release:

  ```powershell
  gh workflow run cd-release.yml --repo $repo --ref main -f release_type=patch
  gh run list --repo $repo --workflow cd-release.yml --event workflow_dispatch --limit 10
  gh run view '<run-id>' --repo $repo --verbose
  gh api "repos/$repo/actions/runs/<run-id>/pending_deployments"
  gh run view '<run-id>' --repo $repo --web
  ```

  Choose the run ID from the list and confirm it is the run just started. An
  eligible reviewer can approve in the opened GitHub run, or use the following
  CLI after inspecting the pending deployment and confirming
  `current_user_can_approve` is true. Replace the numeric environment ID with
  the ID returned for the **specific** pending environment. Run once for QA,
  then repeat with the production ID only after QA has succeeded.

  ```powershell
  $runId = '<confirmed-run-id>'
  gh api "repos/$repo/actions/runs/$runId/pending_deployments"
  $environmentId = <confirmed-pending-environment-id>
  $review = @{
      environment_ids = @($environmentId)
      state = 'approved'
      comment = 'Reviewed deployment and preceding environment results.'
  } | ConvertTo-Json -Compress
  $review | gh api --method POST "repos/$repo/actions/runs/$runId/pending_deployments" --input -
  ```

  The POST approves that deployment and can cause the next job to begin; it is
  not a dry run. Re-run the pending-deployments query to check each gate; do not
  approve production until QA has succeeded. After approvals:

  ```powershell
  gh run watch '<run-id>' --repo $repo --exit-status
  gh run view '<run-id>' --repo $repo --verbose
  foreach ($envName in @('dev', 'qa', 'prod')) {
      az functionapp show --resource-group "cchat-rg-funky-opf-$envName" `
          --name "cchat-fn-funky-opf-$envName" --query '{name:name, state:state, host:defaultHostName}' --output table
  }
  ```

- [ ] **WIF-18 — Retire the old authentication.** Once all environments have
  deployed successfully with OIDC, remove `AZURE_CREDENTIALS` and the old
  `SUBSCRIPTION_ID` GitHub secret if no other workflows use them. Retire the
  old client secret only after confirming no other consumers depend on it.

  After successful verification, search the entire repository and check external
  consumers before removing the old secrets:

  ```powershell
  rg -n 'AZURE_CREDENTIALS|SUBSCRIPTION_ID' .
  gh secret list --repo $repo
  ```

  Inspect matches carefully: `AZURE_SUBSCRIPTION_ID` is the **new** secret and
  must remain. Check repository, organization, and environment secret settings,
  and other repositories or systems that may use the old client secret. Once
  unused, remove only the old repository secrets:

  ```powershell
  gh secret delete AZURE_CREDENTIALS --repo $repo
  gh secret delete SUBSCRIPTION_ID --repo $repo
  ```

  In the old Entra app's **Certificates & secrets**, identify the specific old
  client secret and delete it only after confirming it has no other consumers.
  Deleting a shared secret immediately breaks all remaining consumers.

  CLI alternative for a password credential belonging to an **app registration**
  (not a managed identity): identify the old app and exact key ID independently,
  then list the metadata before deleting that one key. Never substitute the new
  `$clientId` unless it really is the old application.

  ```powershell
  $oldClientId = '<old-application-client-id>'
  az ad app credential list --id $oldClientId --output table
  $oldKeyId = '<confirmed-unused-old-password-key-id>'
  az ad app credential delete --id $oldClientId --key-id $oldKeyId
  az ad app credential list --id $oldClientId --output table
  ```

- [ ] **WIF-19 — Review demo permissions.** Record the resulting Azure role
  assignments and revisit overly broad permissions or the shared identity
  before using this pattern beyond the demo.

  Record and review the current assignments:

  ```powershell
  az role assignment list --assignee-object-id $principalId --all --output json
  ```

  Review subscription Contributor and each resource-group role-assignment
  administrator grant with the Azure administrator. For a more restrictive
  design, consider separating provisioning and application deployment identities,
  limiting resource and Service Bus scopes, and using separate identities per
  environment. Remove demo grants only after the replacement permissions have
  been verified.

## References

- [Azure Login with OpenID Connect](https://learn.microsoft.com/azure/developer/github/connect-from-azure-openid-connect)
- [GitHub OIDC in Azure](https://docs.github.com/en/actions/how-tos/secure-your-work/security-harden-deployments/oidc-in-azure)
- [GitHub reusable workflows](https://docs.github.com/en/actions/how-tos/reuse-automations/reuse-workflows)
