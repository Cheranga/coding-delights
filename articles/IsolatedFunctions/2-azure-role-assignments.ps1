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