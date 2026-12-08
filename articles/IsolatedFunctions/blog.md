# Deploy to Azure from GitHub Actions without a client secret

Ever had a deployment fail because a client secret expired? Let's remove that
secret from the pipeline altogether.

With **workload identity federation**, GitHub Actions can prove its identity to
Microsoft Entra ID using OpenID Connect (OIDC). Entra then issues a short-lived
Azure access token to the job. No application password needs to be stored in
GitHub.

This approach works for any application deployed to Azure. The build and
deployment steps will vary; the authentication pattern stays the same.

## How does it work?

1. A GitHub Actions job requests an OIDC token.
2. Azure Login presents that token to Microsoft Entra ID.
3. Entra checks the token against a federated credential you configured.
4. If the trust matches, Entra issues an Azure access token.
5. The job deploys using the identity's Azure permissions.

**Federation answers who can sign in. Azure RBAC answers what they can do.**
You need both.

## Before you start

- An Azure subscription and permission to configure an identity and assign the
  required roles.
- A GitHub repository with Actions enabled and permission to manage its
  environments and secrets.
- [Azure CLI](https://learn.microsoft.com/en-us/cli/azure/install-azure-cli)
  and [GitHub CLI](https://cli.github.com/) for the commands below.
- A deployment target and a clear idea of the permissions needed to deploy it.
- If you use environment approvals or branch restrictions, check that your
  GitHub plan and repository configuration support them.

The examples below use Azure public cloud and a GitHub environment named `dev`.
Run the commands in **PowerShell**, in the same session, and replace every
placeholder before running them. They create or change Azure and GitHub
configuration, so review the target and permissions first.

```powershell
az login
if ($LASTEXITCODE -ne 0) { throw 'Azure sign-in failed.' }
az account set --subscription '<subscription-id>'
if ($LASTEXITCODE -ne 0) { throw 'Subscription selection failed.' }
az account show --query '{name:name, subscriptionId:id, tenantId:tenantId}' --output table
if ($LASTEXITCODE -ne 0) { throw 'Could not inspect the subscription.' }

gh auth login
if ($LASTEXITCODE -ne 0) { throw 'GitHub sign-in failed.' }
gh auth status
if ($LASTEXITCODE -ne 0) { throw 'GitHub authentication check failed.' }

$repo = '<owner>/<repository>'
$environment = 'dev'
$subscriptionId = az account show --query id --output tsv
if ($LASTEXITCODE -ne 0 -or -not $subscriptionId) { throw 'Subscription ID lookup failed.' }
$tenantId = az account show --query tenantId --output tsv
if ($LASTEXITCODE -ne 0 -or -not $tenantId) { throw 'Tenant ID lookup failed.' }
```

## 1. Create a deployment identity

Choose either:

- A **Microsoft Entra app registration** with a service principal; or
- A **user-assigned managed identity**.

Here's how to create an app registration and its service principal without a
client secret. If you're reusing an existing identity, skip creation and obtain
its client ID and service principal object ID instead.

```powershell
$clientId = az ad app create --display-name '<deployment-app-name>' --query appId --output tsv
if ($LASTEXITCODE -ne 0 -or -not $clientId) { throw 'App registration creation failed.' }
az ad sp create --id $clientId --output none
if ($LASTEXITCODE -ne 0) { throw "Service principal creation failed for $clientId." }
$principalId = az ad sp show --id $clientId --query id --output tsv
if ($LASTEXITCODE -ne 0 -or -not $principalId) { throw 'Service principal lookup failed.' }
```

Save these identifiers for the remaining steps. If service principal creation
or lookup fails, inspect the existing app and retry with the **same** client ID
rather than creating another app. Entra changes can take time to propagate.
For a user-assigned managed identity, follow
[Microsoft's managed identity instructions](https://learn.microsoft.com/en-us/azure/developer/github/connect-from-azure-openid-connect#prerequisites).

Keep the deployment identity separate from your application's **runtime
identity**. Your pipeline needs permission to deploy; your running application
needs only the permissions required to do its own work.

## 2. Grant Azure permissions

Assign Azure roles to the deployment identity at the narrowest practical scope:
for example, the target resource group rather than the whole subscription.

- Match the role to the actual deployment operations; don't automatically grant
  `Owner`.
- A deployment that creates role assignments may need additional, carefully
  scoped permissions. `Contributor` alone cannot create role assignments.
- If your deployment accesses shared resources, account for those scopes too.
- Role assignments can take time to propagate.

For example, after selecting a suitable role, assign it to an **existing**
target resource group:

```powershell
$resourceGroup = '<existing-resource-group>'
$role = '<appropriate-role-name-or-id>'
$scope = "/subscriptions/$subscriptionId/resourceGroups/$resourceGroup"
az group show --name $resourceGroup --output table
if ($LASTEXITCODE -ne 0) { throw 'Resource group lookup failed.' }
az role assignment create --assignee-object-id $principalId `
    --assignee-principal-type ServicePrincipal --role $role --scope $scope --output table
if ($LASTEXITCODE -ne 0) { throw 'Role assignment failed.' }
```

Choose the role for your deployment; this is not a blanket recommendation to
grant `Contributor`. Creating role assignments requires permission on the
selected scope.

## 3. Add a federated credential

In the identity's **Federated credentials** settings, add a credential for
GitHub Actions. For an app registration, find this under **Certificates &
secrets**.

Configure the trust for your repository and environment:

| Setting | Example |
|---|---|
| Issuer | `https://token.actions.githubusercontent.com` |
| Audience | `api://AzureADTokenExchange` |
| Subject | `repo:YOUR-ORG/YOUR-REPO:environment:dev` |

The subject above is the **name-based** format. Check your repository's
effective OIDC subject format before using it: immutable or customized subjects
can look different. Issuer, subject, and audience must match the token and
federated credential exactly. Don't print OIDC tokens in logs.

For `qa` and `prod`, add matching credentials for those environments too. A
credential tied to `dev` does not automatically match a `prod` job.

To inspect repository subject customization:

```powershell
gh api "repos/$repo/actions/oidc/customization/sub"
if ($LASTEXITCODE -ne 0) { throw 'Could not inspect OIDC subject settings.' }
```

Also check any inherited organization settings and GitHub's documented
immutable-subject defaults. Set `$subject` below to the **effective** subject
for this repository and environment; the table's example isn't universal.

For the app registration created above, create the credential with Azure CLI:

```powershell
$subject = '<exact-github-oidc-subject>'
$credential = @{
    name = 'github-dev'
    issuer = 'https://token.actions.githubusercontent.com'
    subject = $subject
    audiences = @('api://AzureADTokenExchange')
} | ConvertTo-Json

$credentialFile = New-TemporaryFile
try {
    [System.IO.File]::WriteAllText($credentialFile.FullName, $credential, [System.Text.UTF8Encoding]::new($false))
    az ad app federated-credential create --id $clientId --parameters $credentialFile.FullName --output none
    if ($LASTEXITCODE -ne 0) { throw 'Federated credential creation failed.' }
}
finally {
    Remove-Item -LiteralPath $credentialFile.FullName
}
az ad app federated-credential list --id $clientId --output table
if ($LASTEXITCODE -ne 0) { throw 'Federated credential lookup failed.' }
```

For each additional environment, use its exact subject and a different
credential name. Before retrying, list existing credentials to avoid duplicates.

## 4. Configure GitHub

In **Settings > Environments**, create `dev` and any other environments you
need. Add appropriate reviewers and allowed deployment branches or tags. Protect
the branches that are allowed to deploy, too.

Add these values as GitHub Actions secrets, either to the relevant environment
or to the repository:

| Secret | Value |
|---|---|
| `AZURE_CLIENT_ID` | Deployment identity's client ID |
| `AZURE_TENANT_ID` | Microsoft Entra tenant ID |
| `AZURE_SUBSCRIPTION_ID` | Target subscription ID |

These are identifiers, not a client password. Trust rules, environment
protections, and Azure RBAC still need to be configured carefully. Environment
secrets are available to a job only after its environment protection rules
are satisfied.

After creating and protecting the environment in the GitHub UI, you can set
its secrets with GitHub CLI:

```powershell
gh secret set AZURE_CLIENT_ID --repo $repo --env $environment --body $clientId
if ($LASTEXITCODE -ne 0) { throw 'Could not set AZURE_CLIENT_ID.' }
gh secret set AZURE_TENANT_ID --repo $repo --env $environment --body $tenantId
if ($LASTEXITCODE -ne 0) { throw 'Could not set AZURE_TENANT_ID.' }
gh secret set AZURE_SUBSCRIPTION_ID --repo $repo --env $environment --body $subscriptionId
if ($LASTEXITCODE -ne 0) { throw 'Could not set AZURE_SUBSCRIPTION_ID.' }
gh secret list --repo $repo --env $environment
if ($LASTEXITCODE -ne 0) { throw 'Could not list environment secrets.' }
```

Repeat for other environments with their own identity values where applicable.
Review existing secret names and environment settings first: setting a secret
with an existing name replaces its value.

## 5. Sign in from the workflow

Here's a small, manually triggered example. It authenticates and displays the
selected Azure subscription; it **does not deploy an application**.

```yaml
name: Azure OIDC example

on:
  workflow_dispatch:

jobs:
  deploy:
    runs-on: ubuntu-latest
    environment: dev
    permissions:
      id-token: write
      contents: read

    steps:
      - name: Sign in to Azure
        uses: azure/login@v2
        with:
          client-id: ${{ secrets.AZURE_CLIENT_ID }}
          tenant-id: ${{ secrets.AZURE_TENANT_ID }}
          subscription-id: ${{ secrets.AZURE_SUBSCRIPTION_ID }}

      - name: Check the selected subscription
        run: az account show --query "{name:name, id:id}" --output table
```

Replace the final step with the deployment steps for your application, and add
checkout or artifact download steps if needed. `id-token: write` allows the job
to request an OIDC token; it does **not** grant Azure permissions.

Using a reusable workflow? The caller must allow `id-token: write`, and the
called deployment job must have it too. Pass any required repository secrets
explicitly; environment secrets belong to the job's configured environment.
A called workflow cannot increase the permissions granted by its caller.

This example uses an action version tag for readability. For stronger
supply-chain protection, pin actions to a reviewed full commit SHA.

## A note on environments and trust

Separate credentials for `dev`, `qa`, and `prod` control **which GitHub jobs can
authenticate**. They don't automatically isolate Azure permissions if all three
credentials point to the same Azure identity.

That means a trusted `dev` job can use **all** Azure permissions assigned to the
shared identity, including permissions affecting production. Use separate
identities and appropriately scoped roles when you need an Azure authorization
boundary between environments.

Also:

- Treat workflow editors, deployment initiators, and environment reviewers as
  part of the trust boundary.
- A same-repository pull request isn't automatically trusted. Review the code
  and workflow before allowing it to deploy.
- Don't use `pull_request_target` to run untrusted pull request code with
  deployment privileges.

## Verify and cut over

1. Run the workflow from an allowed ref and confirm it targets the intended
   subscription.
2. Deploy to a non-production environment and check the application itself.
3. Verify that disallowed refs and missing approvals are blocked. Test each
   production environment and its approval gate before relying on it.
4. Once OIDC deployments work, check for all consumers of the old credentials.
   Remove obsolete GitHub secrets and retire the old client secret **only after**
   confirming nothing else uses it.

## If something goes wrong

- **Token request fails:** Check `id-token: write` on the job and, for reusable
  workflows, its caller.
- **Azure login fails:** Check the client ID, tenant ID, issuer, audience, and
  exact subject, including the job's environment.
- **Login works, deployment fails:** Check Azure RBAC, scope, propagation delay,
  and any policy restrictions. Authentication is not authorization.
- **A job waits or is blocked:** Review environment approvals and allowed
  branches or tags. A manually dispatched workflow uses its selected ref.

## Wrapping up

OIDC removes the need to keep a long-lived Azure client secret in GitHub.
Pair it with narrowly scoped permissions and protected environments, and you
have a deployment approach you can reuse across applications.

## References

- [Azure Login with OpenID Connect](https://learn.microsoft.com/en-us/azure/developer/github/connect-from-azure-openid-connect)
- [Configure OIDC in Azure for GitHub Actions](https://docs.github.com/en/actions/how-tos/secure-your-work/security-harden-deployments/oidc-in-azure)
- [GitHub OIDC reference](https://docs.github.com/en/actions/reference/security/oidc)
- [OIDC with reusable workflows](https://docs.github.com/en/actions/how-tos/secure-your-work/security-harden-deployments/oidc-with-reusable-workflows)
- [Azure CLI federated credentials](https://learn.microsoft.com/en-us/cli/azure/ad/app/federated-credential)
- [GitHub CLI secret set](https://cli.github.com/manual/gh_secret_set)
